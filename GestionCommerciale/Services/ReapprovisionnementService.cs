using GestionCommerciale.Data;
using GestionCommerciale.Enums;
using Microsoft.EntityFrameworkCore;

namespace GestionCommerciale.Services
{
    public sealed record Suggestion(int ArticleId, string Reference, string Libelle, int Stock, int StockMin, int? StockMax,
        int EnCommande, int Quantite, decimal PrixHT, int? FournisseurId, string? Fournisseur,
        decimal VentesParJour = 0m, int? JoursDeStock = null, int DelaiFournisseur = 0, int? PiecesParCarton = null, string Raison = "Sous le stock minimum");

    /// <summary>
    /// S36 : articles à réapprovisionner et quantités proposées.
    /// Un article est proposé quand son stock + ce qui est déjà commandé (non reçu) est au plus son stock minimum.
    /// Quantité proposée = stock maximum (à défaut 2 × stock minimum) − stock − déjà commandé.
    /// S51 (réglage « Tenir compte des ventes récentes ») : ventes par jour = sorties nettes (livraisons + factures directes −
    /// annulations de livraison − retours clients) sur la période observée, divisées par sa durée. L'article est aussi proposé
    /// quand stock + déjà commandé ne couvre pas les ventes pendant le délai du fournisseur + la marge de sécurité ; la quantité
    /// vise alors délai + marge + stock voulu après réception. La plus grande des deux règles l'emporte ; arrondi au carton
    /// complet si demandé.
    /// Prix proposé : prix de gros du fournisseur habituel (fiche « articles du fournisseur »), à défaut le prix d'achat de l'article.
    /// </summary>
    public class ReapprovisionnementService
    {
        private readonly ApplicationDbContext _db;
        private readonly AchatService _achats;
        public ReapprovisionnementService(ApplicationDbContext db, AchatService achats) { _db = db; _achats = achats; }

        private static readonly StatutCommande[] EnCours = { StatutCommande.EnAttente, StatutCommande.Confirmee, StatutCommande.EnPreparation };

        private static readonly TypeMouvementStock[] Sorties = { TypeMouvementStock.SortieLivraison, TypeMouvementStock.SortieFacture };
        private static readonly TypeMouvementStock[] RetoursDeVente = { TypeMouvementStock.EntreeAnnulationLivraison, TypeMouvementStock.RetourClient };

        /// <summary>Ventes nettes par article sur les <paramref name="jours"/> derniers jours (pièces).</summary>
        public async Task<Dictionary<int, int>> VentesAsync(DateTime aujourdhui, int jours)
        {
            var debut = aujourdhui.Date.AddDays(-jours);
            var fin = aujourdhui.Date.AddDays(1);
            var mouvements = await _db.MouvementsStock.AsNoTracking()
                .Where(m => m.Date >= debut && m.Date < fin && (Sorties.Contains(m.Type) || RetoursDeVente.Contains(m.Type)))
                .GroupBy(m => new { m.ArticleId, m.Type }).Select(g => new { g.Key.ArticleId, g.Key.Type, Q = g.Sum(m => m.Quantite) }).ToListAsync();
            return mouvements.GroupBy(m => m.ArticleId)
                .ToDictionary(g => g.Key, g => Math.Max(0, g.Where(m => Sorties.Contains(m.Type)).Sum(m => m.Q) - g.Where(m => RetoursDeVente.Contains(m.Type)).Sum(m => m.Q)));
        }

        public async Task<List<Suggestion>> SuggestionsAsync(DateTime? aujourdhui = null)
        {
            var jour = (aujourdhui ?? DateTime.Today).Date;
            var p = await _db.ParametresSociete.AsNoTracking().FirstOrDefaultAsync() ?? new Models.ParametresSociete();
            var ventes = p.ReapproSelonVentes ? await VentesAsync(jour, Math.Clamp(p.ReapproJoursHistorique, 7, 365)) : new Dictionary<int, int>();
            var avecVentes = ventes.Where(v => v.Value > 0).Select(v => v.Key).ToList();
            var articles = await _db.Articles.AsNoTracking()
                .Where(a => a.EstActif && (a.StockMin > 0 || avecVentes.Contains(a.ID)))
                .Select(a => new { a.ID, a.Reference, a.Libelle, a.Quantite, a.StockMin, a.StockMax, a.PrixAchatHT, a.FournisseurId, a.PiecesParCarton,
                                   Fournisseur = a.Fournisseur != null ? a.Fournisseur.Nom : null, Delai = a.Fournisseur != null ? a.Fournisseur.DelaiLivraison : 0 })
                .ToListAsync();
            var enCommande = (await _db.LignesCommandeFournisseur.AsNoTracking()
                    .Where(l => EnCours.Contains(l.CommandeFournisseur.Statut))
                    .Select(l => new { l.ArticleId, l.Quantite, l.QuantiteRecue }).ToListAsync())
                .GroupBy(l => l.ArticleId).ToDictionary(g => g.Key, g => g.Sum(l => Math.Max(0, l.Quantite - l.QuantiteRecue)));
            var prix = (await _db.ArticleFournisseurs.AsNoTracking().Where(x => x.PrixGrosHT > 0)
                    .Select(x => new { x.ArticleId, x.FournisseurId, x.PrixGrosHT }).ToListAsync())
                .ToDictionary(x => (x.ArticleId, x.FournisseurId), x => x.PrixGrosHT);

            var resultat = new List<Suggestion>();
            var historique = Math.Clamp(p.ReapproJoursHistorique, 7, 365);
            foreach (var a in articles)
            {
                var commande = enCommande.GetValueOrDefault(a.ID);
                var disponible = a.Quantite + commande;
                var parJour = ventes.TryGetValue(a.ID, out var v) && v > 0 ? (decimal)v / historique : 0m;
                var delai = Math.Max(0, a.Delai);

                // Règle du stock minimum (S36).
                var sousMinimum = a.StockMin > 0 && disponible <= a.StockMin;
                var cibleMinimum = a.StockMin <= 0 ? 0 : a.StockMax is > 0 ? Math.Max(a.StockMax.Value, a.StockMin) : 2 * a.StockMin;
                // Règle des ventes (S51).
                var pointCommande = (int)Math.Ceiling(parJour * (delai + p.ReapproJoursSecurite));
                var bientotRupture = parJour > 0 && disponible < pointCommande;
                var cibleVentes = (int)Math.Ceiling(parJour * (delai + p.ReapproJoursSecurite + p.ReapproJoursCouverture));
                if (!sousMinimum && !bientotRupture) continue;

                var quantite = Math.Max(1, Math.Max(sousMinimum ? cibleMinimum : 0, bientotRupture ? cibleVentes : 0) - disponible);
                if (p.ReapproArrondiCarton && a.PiecesParCarton is > 1 and var c) quantite = (quantite + c - 1) / c * c;
                int? joursDeStock = parJour > 0 ? (int)Math.Floor(Math.Max(0, a.Quantite) / parJour) : null;
                var raison = bientotRupture
                    ? (a.Quantite <= 0 ? "En rupture" : $"Rupture prévue dans {joursDeStock} j, livraison en {delai} j")
                    : "Sous le stock minimum";
                var pu = a.FournisseurId is { } f && prix.TryGetValue((a.ID, f), out var px) ? px : a.PrixAchatHT;
                resultat.Add(new Suggestion(a.ID, a.Reference, a.Libelle, a.Quantite, a.StockMin, a.StockMax, commande, quantite, pu, a.FournisseurId, a.Fournisseur,
                    Math.Round(parJour, 2), joursDeStock, delai, a.PiecesParCarton, raison));
            }
            return resultat.OrderBy(s => s.Fournisseur ?? "\uffff").ThenBy(s => s.Stock - s.StockMin).ThenBy(s => s.Libelle).ToList();
        }

        /// <summary>Crée une commande fournisseur brouillon par fournisseur avec les articles choisis (quantités ajustables).</summary>
        public async Task<(List<string> Commandes, string? Erreur)> CreerCommandesAsync(IReadOnlyDictionary<int, int> choix)
        {
            if (choix.Count == 0) return (new(), "Cochez au moins un article.");
            if (choix.Values.Any(q => q <= 0)) return (new(), "Les quantités doivent être supérieures à zéro.");
            var suggestions = (await SuggestionsAsync()).ToDictionary(s => s.ArticleId);
            var ids = choix.Keys.ToList();
            var articles = await _db.Articles.AsNoTracking().Where(a => ids.Contains(a.ID))
                .Select(a => new { a.ID, a.Libelle, a.FournisseurId, a.PrixAchatHT }).ToListAsync();
            if (articles.Count != ids.Count) return (new(), "Un article choisi est introuvable.");
            var sansFournisseur = articles.FirstOrDefault(a => a.FournisseurId == null);
            if (sansFournisseur != null) return (new(), $"L'article « {sansFournisseur.Libelle} » n'a pas de fournisseur habituel : renseignez-le sur sa fiche.");

            var numeros = new List<string>();
            foreach (var groupe in articles.GroupBy(a => a.FournisseurId!.Value))
            {
                var lignes = groupe.Select(a => new AchatService.LigneCommandeSaisie(a.ID, choix[a.ID],
                    suggestions.TryGetValue(a.ID, out var s) ? s.PrixHT : a.PrixAchatHT)).ToList();
                var (commande, erreur) = await _achats.CreerCommandeAsync(groupe.Key, null, "Créée depuis « À réapprovisionner ».", lignes);
                if (commande == null)
                    return (numeros, numeros.Count == 0 ? erreur : $"{erreur} (commandes déjà créées : {string.Join(", ", numeros)})");
                numeros.Add(commande.NumeroCommande);
            }
            return (numeros, null);
        }
    }
}
