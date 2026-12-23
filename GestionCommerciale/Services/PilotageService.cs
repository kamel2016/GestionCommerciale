using GestionCommerciale.Data;
using GestionCommerciale.Enums;
using GestionCommerciale.Helpers;
using GestionCommerciale.Models;
using Microsoft.EntityFrameworkCore;

namespace GestionCommerciale.Services
{
    public enum AxeMarge { Article = 1, Client = 2, Categorie = 3, Commercial = 4 }

    public sealed record LigneMarge(string Libelle, string? Detail, decimal Quantite, decimal ChiffreAffaires, decimal Cout, bool CoutEstime)
    {
        public decimal Marge => ChiffreAffaires - Cout;
        public decimal? Taux => ChiffreAffaires == 0 ? null : Math.Round(Marge / ChiffreAffaires * 100m, 1);
    }

    public sealed record LigneCommission(int? CommercialId, string Nom, decimal Taux, decimal Facture, decimal Avoirs, decimal Encaisse, decimal Base, bool Estime)
    {
        public decimal Commission => CalculTotaux.Arrondir(Base * Taux / 100m);
    }

    public sealed record ProduitDormant(int ArticleId, string Reference, string Libelle, string? Categorie, int Quantite, decimal Valeur, DateTime? DerniereVente, int Jours);

    /// <summary>
    /// S39 : indicateurs de pilotage. Marge = chiffre d'affaires HT net (lignes de factures validées, remise globale
    /// déduite, moins les avoirs validés) − coût des articles vendus (coût figé à la validation ; pour les factures d'avant
    /// S39, coût moyen actuel de l'article, signalé « estimé »). Un avoir avec retour en stock rend aussi le coût.
    /// </summary>
    public class PilotageService
    {
        private readonly ApplicationDbContext _db;
        public PilotageService(ApplicationDbContext db) => _db = db;

        private sealed record Element(int ArticleId, string Reference, string Article, string Categorie, int? ClientId, string Client,
                                      int? CommercialId, decimal Quantite, decimal Ca, decimal Cout, bool Estime);

        private async Task<List<Element>> ElementsAsync(DateTime du, DateTime au)
        {
            var fin = au.Date.AddDays(1);
            var commerciauxClients = await _db.Clients.AsNoTracking().Where(c => c.CommercialId != null).ToDictionaryAsync(c => c.Id, c => c.CommercialId);
            var ventes = await _db.LignesFacture.AsNoTracking()
                .Where(l => l.Facture.Statut == StatutFacture.Validee && l.Facture.Date >= du.Date && l.Facture.Date < fin)
                .Select(l => new
                {
                    l.ArticleId, l.Article.Reference, l.Article.Libelle, Categorie = l.Article.Category != null ? l.Article.Category.Name : null,
                    l.Facture.ClientId, Client = l.Facture.Client != null ? l.Facture.Client.Nom : null, l.Facture.CommercialId,
                    l.Quantite, l.TotalHt, l.Facture.RemiseGlobalePourcent, l.CoutUnitaire, l.Article.CMUP, l.Article.PrixAchatHT
                }).ToListAsync();
            var retours = await _db.LignesAvoir.AsNoTracking()
                .Where(l => l.Avoir.Statut == StatutAvoir.Valide && l.Avoir.Date >= du.Date && l.Avoir.Date < fin)
                .Select(l => new
                {
                    l.ArticleId, l.Article.Reference, l.Article.Libelle, Categorie = l.Article.Category != null ? l.Article.Category.Name : null,
                    l.Avoir.Facture.ClientId, Client = l.Avoir.Facture.Client != null ? l.Avoir.Facture.Client.Nom : null, l.Avoir.Facture.CommercialId,
                    l.Quantite, l.TotalHt, l.Avoir.RemiseGlobalePourcent, l.RetourStock, l.LigneFacture.CoutUnitaire, l.Article.CMUP, l.Article.PrixAchatHT
                }).ToListAsync();

            decimal Cout(decimal? fige, decimal cmup, decimal prixAchat) => fige ?? (cmup > 0 ? cmup : prixAchat);
            int? Commercial(int? fige, int? client) => fige ?? (client != null ? commerciauxClients.GetValueOrDefault(client.Value) : null);

            var elements = ventes.Select(v => new Element(v.ArticleId, v.Reference, v.Libelle, v.Categorie ?? "Sans catégorie", v.ClientId, v.Client ?? "Client supprimé",
                    Commercial(v.CommercialId, v.ClientId), v.Quantite,
                    CalculTotaux.Arrondir(v.TotalHt * (1 - v.RemiseGlobalePourcent / 100m)),
                    CalculTotaux.Arrondir(v.Quantite * Cout(v.CoutUnitaire, v.CMUP, v.PrixAchatHT)), v.CoutUnitaire == null))
                .ToList();
            elements.AddRange(retours.Select(r => new Element(r.ArticleId, r.Reference, r.Libelle, r.Categorie ?? "Sans catégorie", r.ClientId, r.Client ?? "Client supprimé",
                    Commercial(r.CommercialId, r.ClientId), -r.Quantite,
                    -CalculTotaux.Arrondir(r.TotalHt * (1 - r.RemiseGlobalePourcent / 100m)),
                    r.RetourStock ? -CalculTotaux.Arrondir(r.Quantite * Cout(r.CoutUnitaire, r.CMUP, r.PrixAchatHT)) : 0m, r.CoutUnitaire == null)));
            return elements;
        }

        public async Task<List<LigneMarge>> MargesAsync(DateTime du, DateTime au, AxeMarge axe)
        {
            var elements = await ElementsAsync(du, au);
            var noms = await _db.Commerciaux.AsNoTracking().ToDictionaryAsync(c => c.Id, c => c.Nom);
            IEnumerable<IGrouping<string, Element>> groupes = axe switch
            {
                AxeMarge.Client => elements.GroupBy(e => e.Client),
                AxeMarge.Categorie => elements.GroupBy(e => e.Categorie),
                AxeMarge.Commercial => elements.GroupBy(e => e.CommercialId != null ? noms.GetValueOrDefault(e.CommercialId.Value) ?? "?" : "Sans commercial"),
                _ => elements.GroupBy(e => e.Reference + "\u0001" + e.Article)
            };
            return groupes.Select(g =>
                {
                    var parts = g.Key.Split('\u0001');
                    return new LigneMarge(parts.Length == 2 ? parts[1] : g.Key, parts.Length == 2 ? parts[0] : null,
                        g.Sum(e => e.Quantite), g.Sum(e => e.Ca), g.Sum(e => e.Cout), g.Any(e => e.Estime));
                })
                .OrderByDescending(l => l.Marge).ToList();
        }

        public async Task<List<LigneCommission>> CommissionsAsync(DateTime du, DateTime au)
        {
            var fin = au.Date.AddDays(1);
            var surEncaisse = await _db.ParametresSociete.AsNoTracking().Select(p => p.CommissionSurEncaisse).FirstOrDefaultAsync();
            var commerciaux = await _db.Commerciaux.AsNoTracking().ToListAsync();
            var clients = await _db.Clients.AsNoTracking().Where(c => c.CommercialId != null).ToDictionaryAsync(c => c.Id, c => c.CommercialId);
            int? De(int? fige, int? client) => fige ?? (client != null ? clients.GetValueOrDefault(client.Value) : null);

            var factures = await _db.Factures.AsNoTracking()
                .Where(f => f.Statut == StatutFacture.Validee && f.Date >= du.Date && f.Date < fin)
                .Select(f => new { f.CommercialId, f.ClientId, f.TotalHt }).ToListAsync();
            var avoirs = await _db.Avoirs.AsNoTracking()
                .Where(a => a.Statut == StatutAvoir.Valide && a.Date >= du.Date && a.Date < fin)
                .Select(a => new { a.Facture.CommercialId, a.Facture.ClientId, a.TotalHt }).ToListAsync();
            // Encaissé HT : règlements de la période (non annulés, non impayés, retenue comprise) ramenés au HT de leur facture.
            var reglements = await _db.Reglements.AsNoTracking()
                .Where(r => !r.Annule && !r.Impaye && r.DateReglement >= du.Date && r.DateReglement < fin && r.Facture.Statut == StatutFacture.Validee)
                .Select(r => new { r.Facture.CommercialId, r.Facture.ClientId, Montant = r.Montant + r.MontantRetenueSource, r.Facture.TotalHt, r.Facture.TotalTtc }).ToListAsync();
            var estimes = factures.Any(f => f.CommercialId == null && f.ClientId != null && clients.ContainsKey(f.ClientId.Value));

            return commerciaux.Select(c =>
                {
                    var facture = factures.Where(f => De(f.CommercialId, f.ClientId) == c.Id).Sum(f => f.TotalHt);
                    var avoir = avoirs.Where(a => De(a.CommercialId, a.ClientId) == c.Id).Sum(a => a.TotalHt);
                    var encaisse = CalculTotaux.Arrondir(reglements.Where(r => De(r.CommercialId, r.ClientId) == c.Id)
                        .Sum(r => r.TotalTtc == 0 ? 0 : r.Montant * r.TotalHt / r.TotalTtc));
                    var base_ = surEncaisse ? encaisse : facture - avoir;
                    return new LigneCommission(c.Id, c.Nom, c.TauxCommission, facture, avoir, encaisse, base_, estimes);
                })
                .Where(l => l.Facture != 0 || l.Encaisse != 0 || commerciaux.First(c => c.Id == l.CommercialId).EstActif)
                .OrderByDescending(l => l.Base).ToList();
        }

        public async Task<List<ProduitDormant>> DormantsAsync(DateTime aujourdhui)
        {
            var jours = await _db.ParametresSociete.AsNoTracking().Select(p => (int?)p.JoursProduitDormant).FirstOrDefaultAsync() ?? 90;
            var limite = aujourdhui.Date.AddDays(-jours);
            var sorties = new[] { TypeMouvementStock.SortieFacture, TypeMouvementStock.SortieLivraison };
            var dernieres = await _db.MouvementsStock.AsNoTracking().Where(m => sorties.Contains(m.Type))
                .GroupBy(m => m.ArticleId).Select(g => new { g.Key, Derniere = g.Max(m => m.Date) }).ToDictionaryAsync(x => x.Key, x => x.Derniere);
            var articles = await _db.Articles.AsNoTracking().Where(a => a.EstActif && a.Quantite > 0)
                .Select(a => new { a.ID, a.Reference, a.Libelle, Categorie = a.Category != null ? a.Category.Name : null, a.Quantite, a.CMUP, a.PrixAchatHT, a.DateCreation })
                .ToListAsync();
            return articles
                .Select(a =>
                {
                    DateTime? derniere = dernieres.TryGetValue(a.ID, out var d) ? d : null;
                    var reference = derniere ?? a.DateCreation;
                    return new ProduitDormant(a.ID, a.Reference, a.Libelle, a.Categorie, a.Quantite,
                        CalculTotaux.Arrondir(a.Quantite * (a.CMUP > 0 ? a.CMUP : a.PrixAchatHT)), derniere, (int)(aujourdhui.Date - reference.Date).TotalDays);
                })
                .Where(p => p.Jours >= jours)
                .OrderByDescending(p => p.Valeur).ToList();
        }

        public async Task<string?> EnregistrerCommercialAsync(int? id, string? nom, string? telephone, decimal? taux, string? utilisateurId, bool actif)
        {
            nom = nom?.Trim(); telephone = string.IsNullOrWhiteSpace(telephone) ? null : telephone.Trim();
            utilisateurId = string.IsNullOrWhiteSpace(utilisateurId) ? null : utilisateurId;
            if (string.IsNullOrEmpty(nom) || nom.Length > 80) return "Le nom est obligatoire (80 caractères au plus).";
            if (telephone is { Length: > 20 }) return "Le téléphone ne doit pas dépasser 20 caractères.";
            if (taux is < 0 or > 50) return "Le taux de commission doit être compris entre 0 et 50 %.";
            if (utilisateurId != null && await _db.Commerciaux.AnyAsync(c => c.UtilisateurId == utilisateurId && c.Id != id))
                return "Ce compte utilisateur est déjà relié à un autre commercial.";
            Commercial c;
            if (id == null) { c = new Commercial(); _db.Commerciaux.Add(c); }
            else c = await _db.Commerciaux.FindAsync(id.Value) ?? throw new InvalidOperationException("Commercial introuvable.");
            c.Nom = nom; c.Telephone = telephone; c.TauxCommission = Math.Round(taux ?? 0, 2); c.UtilisateurId = utilisateurId; c.EstActif = actif;
            await _db.SaveChangesAsync();
            return null;
        }
    }
}
