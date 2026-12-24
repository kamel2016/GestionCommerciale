using GestionCommerciale.Data;
using GestionCommerciale.Helpers;
using GestionCommerciale.Models;
using Microsoft.EntityFrameworkCore;

namespace GestionCommerciale.Services
{
    /// <summary>Prix proposé pour un article, avec d'où il vient (affiché au vendeur).</summary>
    public sealed record PrixPropose(decimal PrixHT, string Origine);

    /// <summary>Tarif d'un client : sa remise et, pour chaque article, le prix de base (après grille) et les paliers dégressifs.
    /// Envoyé tel quel au navigateur pour préremplir les lignes ; le serveur recalcule toujours avec <see cref="TarifService.Prix"/>.</summary>
    public sealed class TarifClient
    {
        public decimal Remise { get; init; }
        public string? Grille { get; init; }
        public Dictionary<int, decimal> PrixBase { get; init; } = new();
        public Dictionary<int, List<(int QuantiteMin, decimal PrixHT)>> Paliers { get; init; } = new();
        public Dictionary<int, decimal> PrixGrille { get; init; } = new();
        public decimal RemiseGrille { get; init; }
        /// <summary>S52 : prix promotionnel en cours par article, et nom de la promotion.</summary>
        public Dictionary<int, (decimal PrixHT, string Libelle)> Promos { get; init; } = new();
    }

    /// <summary>
    /// S34 : règle unique du prix de vente proposé.
    /// 1. Prix de vente HT de l'article.
    /// 2. Grilles activées et client rattaché à une grille active : prix propre à la grille pour cet article s'il existe,
    ///    sinon prix de vente diminué de la remise de la grille.
    /// 3. Prix dégressifs activés : le palier le plus élevé atteint par la quantité s'applique s'il est plus bas que le prix obtenu.
    ///    S47 : un article sans prix dégressif propre reçoit les remises par quantité de sa catégorie (à défaut, celles de « tous
    ///    les articles »), traduites en paliers : seuil en pièces (cartons × pièces par carton), prix = prix de l'étape 2 − remise.
    /// S52 : une promotion datée en cours remplace le prix des étapes 1-2 si elle est plus basse ; elle ne se cumule pas avec les
    ///    prix dégressifs (le plus bas des deux l'emporte). Pour un article, plusieurs promotions : la plus avantageuse.
    /// La remise du client (fiche client) s'ajoute ensuite, sur le document, si elle est activée dans les paramètres.
    /// </summary>
    public class TarifService
    {
        private readonly ApplicationDbContext _db;
        public TarifService(ApplicationDbContext db) => _db = db;

        public async Task<ParametresSociete> ParametresAsync() =>
            await _db.ParametresSociete.AsNoTracking().FirstOrDefaultAsync() ?? new ParametresSociete();

        /// <summary>Tarif complet d'un client pour les articles demandés (tous les articles actifs si <paramref name="articleIds"/> est nul).</summary>
        public async Task<TarifClient> TarifAsync(int? clientId, IEnumerable<int>? articleIds = null)
        {
            var p = await ParametresAsync();
            var client = clientId == null ? null
                : await _db.Clients.AsNoTracking().Include(c => c.GrilleTarifaire).FirstOrDefaultAsync(c => c.Id == clientId);

            var articles = _db.Articles.AsNoTracking().AsQueryable();
            var ids = articleIds?.Distinct().ToList();
            articles = ids == null ? articles.Where(a => a.EstActif) : articles.Where(a => ids.Contains(a.ID));
            var prixBase = await articles.ToDictionaryAsync(a => a.ID, a => a.PrixVenteHT);
            var cles = prixBase.Keys.ToList();

            var grille = p.GrillesTarifairesActives && client?.GrilleTarifaire is { EstActive: true } g ? g : null;
            var prixGrille = grille == null ? new Dictionary<int, decimal>()
                : await _db.PrixGrilles.AsNoTracking().Where(x => x.GrilleTarifaireId == grille.Id && cles.Contains(x.ArticleId))
                    .ToDictionaryAsync(x => x.ArticleId, x => x.PrixHT);

            var paliers = new Dictionary<int, List<(int, decimal)>>();
            if (p.PrixDegressifsActifs)
            {
                var liste = await _db.PrixDegressifs.AsNoTracking().Where(x => cles.Contains(x.ArticleId)).ToListAsync();
                foreach (var gp in liste.GroupBy(x => x.ArticleId))
                    paliers[gp.Key] = gp.OrderBy(x => x.QuantiteMin).Select(x => (x.QuantiteMin, x.PrixHT)).ToList();
            }

            var tarif = new TarifClient
            {
                Remise = p.RemiseClientAutomatique ? client?.RemiseDefaut ?? 0m : 0m,
                Grille = grille?.Nom,
                RemiseGrille = grille?.RemisePourcent ?? 0m,
                PrixBase = prixBase,
                PrixGrille = prixGrille,
                Paliers = paliers
            };

            // S47 : remises par quantité (par catégorie, sinon pour tous les articles), pour les articles sans prix dégressif propre.
            if (p.PrixDegressifsActifs && await _db.RemisesQuantite.AnyAsync())
            {
                var regles = await _db.RemisesQuantite.AsNoTracking().ToListAsync();
                var infos = await articles.Where(a => !paliers.Keys.Contains(a.ID)).Select(a => new { a.ID, a.CategoryId, a.PiecesParCarton }).ToListAsync();
                foreach (var a in infos)
                {
                    var applicables = regles.Where(r => r.CategoryId == a.CategoryId && a.CategoryId != null).ToList();
                    if (applicables.Count == 0) applicables = regles.Where(r => r.CategoryId == null).ToList();
                    var prix = PrixAvantPaliers(tarif, a.ID).PrixHT;
                    var liste = applicables
                        .Select(r => (Seuil: r.EnCartons ? (a.PiecesParCarton is > 0 ? r.Seuil * a.PiecesParCarton.Value : 0) : r.Seuil, r.RemisePourcent))
                        .Where(r => r.Seuil >= 1)
                        .GroupBy(r => r.Seuil).Select(g => (QuantiteMin: g.Key, PrixHT: CalculTotaux.Arrondir(prix * (1 - g.Max(x => x.RemisePourcent) / 100m))))
                        .OrderBy(r => r.QuantiteMin).ToList();
                    if (liste.Count > 0) paliers[a.ID] = liste;
                }
            }

            // S52 : promotions datées (ajoutées après les paliers, pour que ceux-ci restent calculés sur le prix hors promotion).
            if (p.PromotionsActives)
            {
                var jour = DateTime.Today;
                var promos = await _db.Promotions.AsNoTracking().Where(x => !x.EstArretee && x.DateDebut <= jour && x.DateFin >= jour).ToListAsync();
                if (promos.Count > 0)
                {
                    var categories = await articles.Select(a => new { a.ID, a.CategoryId }).ToDictionaryAsync(a => a.ID, a => a.CategoryId);
                    foreach (var (id, prixVente) in prixBase)
                    {
                        var meilleur = promos
                            .Where(x => x.ArticleId == id || (x.ArticleId == null && (x.CategoryId == null || x.CategoryId == categories.GetValueOrDefault(id))))
                            .Select(x => (Prix: PrixPromotion(x, prixVente), x.Nom, x.DateFin))
                            .Where(x => x.Prix is > 0)
                            .OrderBy(x => x.Prix).FirstOrDefault();
                        if (meilleur.Prix is decimal pp)
                            tarif.Promos[id] = (pp, $"Promotion « {meilleur.Nom} » jusqu'au {meilleur.DateFin:dd/MM}");
                    }
                }
            }
            return tarif;
        }

        /// <summary>Prix HT d'un article avant les prix dégressifs : prix de vente, ou prix de la grille du client.</summary>
        public static PrixPropose PrixAvantPaliers(TarifClient t, int articleId)
        {
            if (!t.PrixBase.TryGetValue(articleId, out var prix)) return new PrixPropose(0m, "Article inconnu");
            if (t.Grille != null)
            {
                if (t.PrixGrille.TryGetValue(articleId, out var pg)) return Promo(t, articleId, new PrixPropose(pg, $"Grille « {t.Grille} »"));
                if (t.RemiseGrille > 0)
                    return Promo(t, articleId, new PrixPropose(CalculTotaux.Arrondir(prix * (1 - t.RemiseGrille / 100m)), $"Grille « {t.Grille} » (−{t.RemiseGrille.ToString("0.##", Fr)} %)"));
            }
            return Promo(t, articleId, new PrixPropose(prix, "Prix de vente"));
        }

        private static PrixPropose Promo(TarifClient t, int articleId, PrixPropose actuel) =>
            t.Promos.TryGetValue(articleId, out var promo) && promo.PrixHT < actuel.PrixHT ? new PrixPropose(promo.PrixHT, promo.Libelle) : actuel;

        /// <summary>Prix HT d'un article pendant une promotion : prix fixe, sinon prix de vente moins la remise.</summary>
        public static decimal? PrixPromotion(Promotion x, decimal prixVente) =>
            x.PrixHT is > 0 ? x.PrixHT : x.RemisePourcent is > 0 and <= 100 ? CalculTotaux.Arrondir(prixVente * (1 - x.RemisePourcent.Value / 100m)) : null;

        private static readonly System.Globalization.CultureInfo Fr = new("fr-FR");

        /// <summary>Prix HT proposé pour un article et une quantité, selon le tarif du client.</summary>
        public static PrixPropose Prix(TarifClient t, int articleId, int quantite)
        {
            var (prix, origine) = PrixAvantPaliers(t, articleId);
            if (t.Paliers.TryGetValue(articleId, out var paliers))
            {
                var atteint = paliers.Where(x => x.QuantiteMin <= quantite).OrderByDescending(x => x.QuantiteMin).Select(x => ((int, decimal)?)x).FirstOrDefault();
                if (atteint is var (qmin, pd) && pd < prix) { prix = pd; origine = $"Prix dégressif dès {qmin} pièces"; }
            }
            return new PrixPropose(prix, origine);
        }

        /// <summary>Contrôle d'une remise saisie : refus au-delà de 100 %, ou au-delà du plafond des vendeurs pour un non-administrateur.</summary>
        public static string? ControlerRemise(decimal remise, bool estAdmin, ParametresSociete p)
        {
            if (remise < 0 || remise > 100) return "La remise doit être comprise entre 0 et 100 %.";
            if (!estAdmin && remise > p.RemiseMaximaleVendeur)
                return $"La remise de {remise.ToString("0.##", Fr)} % dépasse la remise maximale autorisée ({p.RemiseMaximaleVendeur.ToString("0.##", Fr)} %). Demandez à un administrateur.";
            return null;
        }
    }
}
