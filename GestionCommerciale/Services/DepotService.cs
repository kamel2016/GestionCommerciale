using GestionCommerciale.Data;
using GestionCommerciale.Helpers;
using GestionCommerciale.Models;
using GestionCommerciale.Services.Interface;
using Microsoft.EntityFrameworkCore;

namespace GestionCommerciale.Services
{
    /// <summary>Choix d'un dépôt dans un formulaire (liste vide si la gestion multi-dépôts est désactivée).</summary>
    public sealed record ChoixDepot(bool Actif, IReadOnlyList<Depot> Depots, int PrincipalId);

    public sealed record LigneTransfertSaisie(int ArticleId, int Quantite);

    /// <summary>S37 : dépôts, stock par dépôt et transferts entre dépôts.</summary>
    public class DepotService
    {
        private readonly ApplicationDbContext _db;
        private readonly StockService _stock;
        private readonly INumerotationService _numerotation;
        private readonly Securite.Journal _journal;

        public DepotService(ApplicationDbContext db, INumerotationService numerotation, Securite.Journal journal)
        {
            _db = db; _stock = new StockService(db); _numerotation = numerotation; _journal = journal;
        }

        public async Task<ChoixDepot> ChoixAsync()
        {
            var actif = await _db.ParametresSociete.Select(p => p.MultiDepotsActif).FirstOrDefaultAsync();
            var principal = await _stock.DepotPrincipalAsync();
            if (!actif) return new ChoixDepot(false, Array.Empty<Depot>(), principal.Id);
            var depots = await _db.Depots.AsNoTracking().Where(d => d.EstActif).OrderByDescending(d => d.EstPrincipal).ThenBy(d => d.Nom).ToListAsync();
            return new ChoixDepot(true, depots, principal.Id);
        }

        /// <summary>Stock par dépôt d'un article (le dépôt principal compte le stock qui n'est dans aucun autre).</summary>
        public async Task<List<(Depot Depot, int Quantite)>> StockArticleAsync(int articleId)
        {
            var article = await _db.Articles.AsNoTracking().FirstAsync(a => a.ID == articleId);
            var principal = await _stock.DepotPrincipalAsync();
            var lignes = await _db.StocksDepot.AsNoTracking().Where(s => s.ArticleId == articleId).ToDictionaryAsync(s => s.DepotId, s => s.Quantite);
            var depots = await _db.Depots.AsNoTracking().OrderByDescending(d => d.EstPrincipal).ThenBy(d => d.Nom).ToListAsync();
            var autres = lignes.Where(l => l.Key != principal.Id).Sum(l => l.Value);
            return depots.Select(d => (d, d.Id == principal.Id ? (lignes.TryGetValue(d.Id, out var q) ? q : Math.Max(0, article.Quantite - autres)) : lignes.GetValueOrDefault(d.Id)))
                .Where(x => x.Item1.EstActif || x.Item2 != 0).ToList();
        }

        /// <summary>Quantité de chaque article dans un dépôt (articles actifs).</summary>
        public async Task<Dictionary<int, int>> QuantitesDepotAsync(int depotId)
        {
            var principal = await _stock.DepotPrincipalAsync();
            var lignes = await _db.StocksDepot.AsNoTracking().Select(s => new { s.ArticleId, s.DepotId, s.Quantite }).ToListAsync();
            if (depotId != principal.Id)
                return lignes.Where(l => l.DepotId == depotId).ToDictionary(l => l.ArticleId, l => l.Quantite);
            var articles = await _db.Articles.AsNoTracking().Select(a => new { a.ID, a.Quantite }).ToListAsync();
            return articles.ToDictionary(a => a.ID, a =>
                lignes.FirstOrDefault(l => l.ArticleId == a.ID && l.DepotId == principal.Id)?.Quantite
                ?? Math.Max(0, a.Quantite - lignes.Where(l => l.ArticleId == a.ID && l.DepotId != principal.Id).Sum(l => l.Quantite)));
        }

        public async Task<string?> EnregistrerAsync(int? id, string? code, string? nom, string? adresse, bool actif)
        {
            code = code?.Trim().ToUpperInvariant(); nom = nom?.Trim(); adresse = string.IsNullOrWhiteSpace(adresse) ? null : adresse.Trim();
            if (string.IsNullOrEmpty(code) || code.Length > 10) return "Le code est obligatoire (10 caractères au plus).";
            if (string.IsNullOrEmpty(nom) || nom.Length > 60) return "Le nom est obligatoire (60 caractères au plus).";
            if (adresse is { Length: > 200 }) return "L'adresse ne doit pas dépasser 200 caractères.";
            if (await _db.Depots.AnyAsync(d => d.Code == code && d.Id != id)) return $"Le code {code} est déjà utilisé.";
            Depot depot;
            if (id == null) { depot = new Depot(); _db.Depots.Add(depot); }
            else depot = await _db.Depots.FindAsync(id.Value) ?? throw new InvalidOperationException("Dépôt introuvable.");
            if (!actif && depot.EstPrincipal) return "Le dépôt principal ne peut pas être désactivé.";
            if (!actif && id != null && await _db.StocksDepot.AnyAsync(s => s.DepotId == id && s.Quantite != 0))
                return "Ce dépôt contient encore de la marchandise : transférez-la avant de le désactiver.";
            depot.Code = code; depot.Nom = nom; depot.Adresse = adresse; depot.EstActif = actif;
            await _db.SaveChangesAsync();
            await _journal.NoterAsync("Dépôt", $"{(id == null ? "Création" : "Modification")} : {code} – {nom}{(actif ? "" : " (inactif)")}");
            return null;
        }

        public async Task<(TransfertStock? Transfert, string? Erreur)> TransfererAsync(int source, int destination, IReadOnlyList<LigneTransfertSaisie> lignes, string? commentaire, string? utilisateur)
        {
            if (source == destination) return (null, "Choisissez deux dépôts différents.");
            var saisies = lignes.Where(l => l.Quantite != 0).ToList();
            if (saisies.Count == 0) return (null, "Indiquez au moins un article et sa quantité.");
            if (saisies.Any(l => l.Quantite < 0 || l.Quantite > StockService.QuantiteMaximaleParMouvement)) return (null, "Les quantités doivent être positives.");
            if (saisies.GroupBy(l => l.ArticleId).Any(g => g.Count() > 1)) return (null, "Un article figure deux fois.");
            commentaire = string.IsNullOrWhiteSpace(commentaire) ? null : commentaire.Trim();
            if (commentaire is { Length: > 250 }) return (null, "Le commentaire ne doit pas dépasser 250 caractères.");

            await using var tx = await _db.Database.BeginTransactionAsync();
            var ids = saisies.Select(l => l.ArticleId).ToList();
            var articles = await _db.Articles.Where(a => ids.Contains(a.ID)).OrderBy(a => a.ID).ToListAsync();
            if (articles.Count != ids.Count) return (null, "Un article est introuvable.");
            var transfert = new TransfertStock { DepotSourceId = source, DepotDestinationId = destination, Commentaire = commentaire, Utilisateur = utilisateur, Date = DateTime.Now };
            try
            {
                foreach (var a in articles)
                {
                    var q = saisies.First(l => l.ArticleId == a.ID).Quantite;
                    var depart = await _stock.StockDepotAsync(a, source);
                    var arrivee = await _stock.StockDepotAsync(a, destination);
                    if (depart.Quantite < q)
                        return (null, $"Stock insuffisant pour « {a.Libelle} » dans « {depart.Depot.Nom} » (disponible : {depart.Quantite}).");
                    depart.Quantite -= q;
                    arrivee.Quantite += q;
                    transfert.Lignes.Add(new LigneTransfert { ArticleId = a.ID, Quantite = q });
                }
                transfert.Numero = await _numerotation.ProchainNumeroAsync("TR", DateTime.Today);
                _db.TransfertsStock.Add(transfert);
                await _db.SaveChangesAsync();
            }
            catch (InvalidOperationException ex) { _db.ChangeTracker.Clear(); return (null, ex.Message); }
            catch (DbUpdateException) { _db.ChangeTracker.Clear(); return (null, AchatService.MessageEchecEnregistrement); }
            await tx.CommitAsync();
            await _journal.NoterAsync("Transfert de stock", $"{transfert.Numero} : {transfert.Lignes.Count} article(s), {transfert.Lignes.Sum(l => l.Quantite)} pièce(s)");
            return (transfert, null);
        }
    }
}
