using GestionCommerciale.Data;
using GestionCommerciale.Enums;
using Microsoft.EntityFrameworkCore;

namespace GestionCommerciale.Services
{
    public sealed record Suggestion(int ArticleId, string Reference, string Libelle, int Stock, int StockMin, int? StockMax,
        int EnCommande, int Quantite, decimal PrixHT, int? FournisseurId, string? Fournisseur);

    /// <summary>
    /// S36 : articles à réapprovisionner et quantités proposées.
    /// Un article est proposé quand son stock + ce qui est déjà commandé (non reçu) est au plus son stock minimum.
    /// Quantité proposée = stock maximum (à défaut 2 × stock minimum) − stock − déjà commandé.
    /// Prix proposé : prix de gros du fournisseur habituel (fiche « articles du fournisseur »), à défaut le prix d'achat de l'article.
    /// </summary>
    public class ReapprovisionnementService
    {
        private readonly ApplicationDbContext _db;
        private readonly AchatService _achats;
        public ReapprovisionnementService(ApplicationDbContext db, AchatService achats) { _db = db; _achats = achats; }

        private static readonly StatutCommande[] EnCours = { StatutCommande.EnAttente, StatutCommande.Confirmee, StatutCommande.EnPreparation };

        public async Task<List<Suggestion>> SuggestionsAsync()
        {
            var articles = await _db.Articles.AsNoTracking()
                .Where(a => a.EstActif && a.StockMin > 0)
                .Select(a => new { a.ID, a.Reference, a.Libelle, a.Quantite, a.StockMin, a.StockMax, a.PrixAchatHT, a.FournisseurId, Fournisseur = a.Fournisseur != null ? a.Fournisseur.Nom : null })
                .ToListAsync();
            var enCommande = (await _db.LignesCommandeFournisseur.AsNoTracking()
                    .Where(l => EnCours.Contains(l.CommandeFournisseur.Statut))
                    .Select(l => new { l.ArticleId, l.Quantite, l.QuantiteRecue }).ToListAsync())
                .GroupBy(l => l.ArticleId).ToDictionary(g => g.Key, g => g.Sum(l => Math.Max(0, l.Quantite - l.QuantiteRecue)));
            var prix = (await _db.ArticleFournisseurs.AsNoTracking().Where(x => x.PrixGrosHT > 0)
                    .Select(x => new { x.ArticleId, x.FournisseurId, x.PrixGrosHT }).ToListAsync())
                .ToDictionary(x => (x.ArticleId, x.FournisseurId), x => x.PrixGrosHT);

            var resultat = new List<Suggestion>();
            foreach (var a in articles)
            {
                var commande = enCommande.GetValueOrDefault(a.ID);
                if (a.Quantite + commande > a.StockMin) continue;
                var cible = a.StockMax is > 0 ? Math.Max(a.StockMax.Value, a.StockMin) : 2 * a.StockMin;
                var quantite = Math.Max(1, cible - a.Quantite - commande);
                var pu = a.FournisseurId is { } f && prix.TryGetValue((a.ID, f), out var p) ? p : a.PrixAchatHT;
                resultat.Add(new Suggestion(a.ID, a.Reference, a.Libelle, a.Quantite, a.StockMin, a.StockMax, commande, quantite, pu, a.FournisseurId, a.Fournisseur));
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
