using System.Globalization;
using GestionCommerciale.Data;
using GestionCommerciale.Services.Interface;
using Microsoft.EntityFrameworkCore;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace GestionCommerciale.Services
{
    public record LigneFeuille(int ArticleId, string Reference, string Libelle, string? CodeBarre, string Categorie, int StockTheorique, decimal PrixAchatHT, string? CodeBarreCarton = null);

    /// <summary>Quantité comptée pour un article ; <see cref="StockAffiche"/> = stock théorique montré au moment du comptage.</summary>
    public record Comptage(int ArticleId, int StockAffiche, int Compte);

    public record EcartInventaire(int ArticleId, string Reference, string Libelle, int Theorique, int Compte, decimal PrixAchatHT)
    {
        public int Ecart => Compte - Theorique;
        public decimal Valeur => Ecart * PrixAchatHT;
    }

    public class ResultatInventaire
    {
        public string? Numero { get; init; }
        public int NbComptes { get; init; }
        public List<EcartInventaire> Ecarts { get; init; } = new();
        /// <summary>Articles dont le stock a bougé depuis l'affichage de la feuille : rien n'est validé, il faut recompter ou confirmer.</summary>
        public List<(string Reference, int Affiche, int Actuel)> StocksChanges { get; init; } = new();
        public string? Erreur { get; init; }
        public bool Succes => Erreur == null && StocksChanges.Count == 0;
    }

    public record InventairePasse(string Numero, DateTime Date, int NbArticles, int Entrees, int Sorties);

    /// <summary>
    /// S30 : inventaire physique. On compte tout ou partie des articles actifs (par catégorie) ; à la validation, chaque écart
    /// (compté - théorique) devient un ajustement positif ou négatif, numéroté INV-AAAA-NNNNN, dans une seule transaction.
    /// Aucune table nouvelle : l'inventaire validé se retrouve par ses mouvements (SourceType « Inventaire », Référence = numéro).
    /// Un article non compté (case vide) n'est pas touché. Si un stock a changé depuis l'affichage (livraison, réception),
    /// rien n'est validé : l'utilisateur voit lesquels et confirme sur les stocks à jour.
    /// La valorisation des écarts utilise le prix d'achat HT de la fiche (le CMUP n'est pas calculé dans l'application).
    /// </summary>
    public class InventaireService
    {
        public const string TypeDocument = "INV";
        public const string Source = "Inventaire";
        private readonly ApplicationDbContext _db;
        private readonly IStockService _stock;
        private readonly INumerotationService _numerotation;
        private readonly Securite.Journal _journal;

        public InventaireService(ApplicationDbContext db, IStockService stock, INumerotationService numerotation, Securite.Journal journal)
        {
            _db = db; _stock = stock; _numerotation = numerotation; _journal = journal;
        }

        /// <param name="depotId">S37 : dépôt compté (null : tout le stock, comme avant les dépôts).</param>
        public async Task<List<LigneFeuille>> FeuilleAsync(int? categorieId = null, int? depotId = null)
        {
            var q = _db.Articles.AsNoTracking().Where(a => a.EstActif);
            if (categorieId != null) q = q.Where(a => a.CategoryId == categorieId);
            var lignes = await q.OrderBy(a => a.Category != null ? a.Category.Name : "~").ThenBy(a => a.Reference)
                .Select(a => new LigneFeuille(a.ID, a.Reference, a.Libelle, a.CodeBarre, a.Category != null ? a.Category.Name : "Sans catégorie", a.Quantite, a.PrixAchatHT, a.CodeBarreCarton))
                .ToListAsync();
            if (depotId == null) return lignes;
            var parDepot = await new DepotService(_db, _numerotation, _journal).QuantitesDepotAsync(depotId.Value);
            return lignes.Select(l => l with { StockTheorique = parDepot.GetValueOrDefault(l.ArticleId) }).ToList();
        }

        public async Task<ResultatInventaire> ValiderAsync(IReadOnlyCollection<Comptage> comptages, string? motif, DateTime date, int? depotId = null)
        {
            if (comptages.Count == 0) return new ResultatInventaire { Erreur = "Aucune quantité comptée : saisissez au moins une ligne." };
            if (comptages.Any(c => c.Compte < 0 || c.Compte > StockService.QuantiteMaximaleParMouvement))
                return new ResultatInventaire { Erreur = "Une quantité comptée est négative ou trop grande." };
            if (comptages.GroupBy(c => c.ArticleId).Any(g => g.Count() > 1))
                return new ResultatInventaire { Erreur = "Un article a été compté deux fois." };
            motif = string.IsNullOrWhiteSpace(motif) ? null : motif.Trim();
            if (motif is { Length: > 150 }) return new ResultatInventaire { Erreur = "Le commentaire ne doit pas dépasser 150 caractères." };

            var ids = comptages.Select(c => c.ArticleId).ToList();
            await using var tx = await _db.Database.BeginTransactionAsync();
            var articles = await _db.Articles.Where(a => ids.Contains(a.ID)).ToDictionaryAsync(a => a.ID);
            if (articles.Count != ids.Count) return new ResultatInventaire { Erreur = "Un des articles comptés n'existe plus." };

            // S37 : avec un dépôt, le théorique est le stock de ce dépôt.
            var theorique = new Dictionary<int, int>();
            var stockService = new StockService(_db);
            foreach (var a in articles.Values)
                theorique[a.ID] = depotId == null ? a.Quantite : (await stockService.StockDepotAsync(a, depotId)).Quantite;

            var changes = comptages.Where(c => theorique[c.ArticleId] != c.StockAffiche)
                .Select(c => (articles[c.ArticleId].Reference, c.StockAffiche, theorique[c.ArticleId])).ToList();
            if (changes.Count > 0) return new ResultatInventaire { StocksChanges = changes };

            var ecarts = comptages.Select(c => { var a = articles[c.ArticleId]; return new EcartInventaire(a.ID, a.Reference, a.Libelle, theorique[a.ID], c.Compte, a.PrixAchatHT); })
                .Where(e => e.Ecart != 0).OrderBy(e => e.Reference).ToList();

            string? numero = null;
            if (ecarts.Count > 0)
            {
                numero = await _numerotation.ProchainNumeroAsync(TypeDocument, date);
                foreach (var e in ecarts)
                {
                    var commentaire = $"Inventaire {numero} : compté {e.Compte}, théorique {e.Theorique}" + (motif == null ? "" : $" – {motif}");
                    await _stock.EnregistrerMouvementAsync(e.ArticleId,
                        e.Ecart > 0 ? TypeMouvementStock.AjustementPositif : TypeMouvementStock.AjustementNegatif,
                        Math.Abs(e.Ecart), commentaire, numero, Source, depotId: depotId);
                }
                await _db.SaveChangesAsync();
            }
            await tx.CommitAsync();

            var fr = CultureInfo.GetCultureInfo("fr-FR");
            await _journal.NoterAsync("Inventaire", numero == null
                ? $"{comptages.Count} article(s) compté(s), aucun écart"
                : $"{numero} : {comptages.Count} article(s) compté(s), {ecarts.Count} écart(s), valeur {ecarts.Sum(e => e.Valeur).ToString("N3", fr)} DT HT");
            return new ResultatInventaire { Numero = numero, NbComptes = comptages.Count, Ecarts = ecarts };
        }

        public async Task<List<InventairePasse>> HistoriqueAsync()
        {
            var mvts = await _db.MouvementsStock.AsNoTracking().Where(m => m.SourceType == Source && m.Reference != null)
                .Select(m => new { m.Reference, m.Date, m.Type, m.Quantite }).ToListAsync();
            return mvts.GroupBy(m => m.Reference!).Select(g => new InventairePasse(g.Key, g.Min(m => m.Date), g.Count(),
                    g.Where(m => m.Type == TypeMouvementStock.AjustementPositif).Sum(m => m.Quantite),
                    g.Where(m => m.Type == TypeMouvementStock.AjustementNegatif).Sum(m => m.Quantite)))
                .OrderByDescending(i => i.Date).ToList();
        }

        public async Task<List<EcartInventaire>> DetailAsync(string numero)
        {
            var mvts = await _db.MouvementsStock.AsNoTracking().Where(m => m.SourceType == Source && m.Reference == numero)
                .Select(m => new { m.ArticleId, m.Article.Reference, m.Article.Libelle, m.QuantiteAvant, m.QuantiteApres, m.Article.PrixAchatHT })
                .ToListAsync();
            return mvts.Select(m => new EcartInventaire(m.ArticleId, m.Reference, m.Libelle, m.QuantiteAvant, m.QuantiteApres, m.PrixAchatHT))
                .OrderBy(e => e.Reference).ToList();
        }

        /// <summary>Feuille de comptage à imprimer : colonne « Compté » vide ; stock théorique masqué si demandé (comptage « à l'aveugle »).</summary>
        public static byte[] FeuillePdf(IReadOnlyList<LigneFeuille> lignes, string societe, string titre, bool afficherTheorique)
        {
            return Document.Create(container => container.Page(page =>
            {
                page.Size(PageSizes.A4);
                page.Margin(30);
                page.DefaultTextStyle(t => t.FontSize(9));
                page.Header().PaddingBottom(8).Row(r =>
                {
                    r.RelativeItem().Column(c =>
                    {
                        c.Item().Text(societe).Bold().FontSize(12);
                        c.Item().Text(titre).FontSize(11);
                    });
                    r.RelativeItem().AlignRight().Column(c =>
                    {
                        c.Item().Text($"Imprimée le {DateTime.Now:dd/MM/yyyy HH:mm}");
                        c.Item().PaddingTop(6).Text("Compté par : ______________________");
                    });
                });
                page.Content().Table(t =>
                {
                    t.ColumnsDefinition(c =>
                    {
                        c.RelativeColumn(1.4f); c.RelativeColumn(3.2f); c.RelativeColumn(1.6f);
                        if (afficherTheorique) c.RelativeColumn(1);
                        c.RelativeColumn(1.2f);
                    });
                    static IContainer E(IContainer c) => c.Background(Colors.Grey.Lighten3).Padding(4).DefaultTextStyle(x => x.Bold());
                    static IContainer C(IContainer c) => c.BorderBottom(0.5f).BorderColor(Colors.Grey.Lighten1).PaddingVertical(7).PaddingHorizontal(4);
                    t.Header(h =>
                    {
                        h.Cell().Element(E).Text("Référence");
                        h.Cell().Element(E).Text("Désignation");
                        h.Cell().Element(E).Text("Code-barres");
                        if (afficherTheorique) h.Cell().Element(E).AlignRight().Text("Théorique");
                        h.Cell().Element(E).AlignRight().Text("Compté");
                    });
                    string? categorie = null;
                    foreach (var l in lignes)
                    {
                        if (l.Categorie != categorie)
                        {
                            categorie = l.Categorie;
                            t.Cell().ColumnSpan(afficherTheorique ? 5u : 4u).PaddingTop(8).PaddingBottom(2).Text(categorie).Bold();
                        }
                        t.Cell().Element(C).Text(l.Reference);
                        t.Cell().Element(C).Text(l.Libelle);
                        t.Cell().Element(C).Text(l.CodeBarre ?? "");
                        if (afficherTheorique) t.Cell().Element(C).AlignRight().Text(l.StockTheorique.ToString());
                        t.Cell().Element(C).AlignRight().Text("________");
                    }
                });
                page.Footer().AlignCenter().Text(x => { x.Span("Page "); x.CurrentPageNumber(); x.Span(" / "); x.TotalPages(); });
            })).GeneratePdf();
        }
    }
}
