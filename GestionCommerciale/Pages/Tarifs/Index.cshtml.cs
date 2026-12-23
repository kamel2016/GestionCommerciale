using GestionCommerciale.Data;
using GestionCommerciale.Models;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;

namespace GestionCommerciale.Pages.Tarifs
{
    /// <summary>S34 : grilles tarifaires et prix dégressifs (administrateur).</summary>
    public class IndexModel : PageModel
    {
        private readonly ApplicationDbContext _db;
        private readonly Securite.Journal _journal;
        public IndexModel(ApplicationDbContext db, Securite.Journal journal) { _db = db; _journal = journal; }

        public record LigneGrille(int Id, string Nom, decimal Remise, bool Active, int NbPrix, int NbClients);
        public record LignePalier(int Id, int ArticleId, string Reference, string Libelle, decimal PrixVente, int QuantiteMin, decimal PrixHT);

        public ParametresSociete Parametres { get; private set; } = new();
        public List<LigneGrille> Grilles { get; private set; } = new();
        public List<LignePalier> Paliers { get; private set; } = new();
        public List<SelectListItem> Articles { get; private set; } = new();
        public record LigneRemiseQuantite(int Id, string Categorie, int Seuil, bool EnCartons, decimal Remise, int NbArticles);
        public List<LigneRemiseQuantite> RemisesQuantite { get; private set; } = new();
        public List<SelectListItem> Categories { get; private set; } = new();
        [BindProperty] public int? RqCategorieId { get; set; }
        [BindProperty] public int? RqSeuil { get; set; }
        [BindProperty] public bool RqEnCartons { get; set; }
        [BindProperty] public decimal? RqRemise { get; set; }

        [BindProperty] public string? NomGrille { get; set; }
        [BindProperty] public decimal? RemiseGrille { get; set; }
        [BindProperty] public int? ArticleId { get; set; }
        [BindProperty] public int? QuantiteMin { get; set; }
        [BindProperty] public decimal? PrixHT { get; set; }

        public async Task OnGetAsync() => await ChargerAsync();

        public async Task<IActionResult> OnPostGrilleAsync()
        {
            var nom = NomGrille?.Trim() ?? "";
            if (nom.Length == 0 || nom.Length > 60) ModelState.AddModelError(nameof(NomGrille), "Donnez un nom à la grille (60 caractères au plus).");
            else if (await _db.GrillesTarifaires.AnyAsync(g => g.Nom.ToLower() == nom.ToLower())) ModelState.AddModelError(nameof(NomGrille), "Une grille porte déjà ce nom.");
            if (RemiseGrille is not (>= 0 and <= 100)) ModelState.AddModelError(nameof(RemiseGrille), "La remise doit être comprise entre 0 et 100 %.");
            if (!ModelState.IsValid) { await ChargerAsync(); return Page(); }

            var grille = new GrilleTarifaire { Nom = nom, RemisePourcent = RemiseGrille!.Value };
            _db.GrillesTarifaires.Add(grille);
            await _db.SaveChangesAsync();
            await _journal.NoterAsync("Tarifs", $"Grille « {nom} » créée (remise {RemiseGrille:0.##} %)");
            return RedirectToPage("Grille", new { id = grille.Id });
        }

        public async Task<IActionResult> OnPostPalierAsync()
        {
            var article = await _db.Articles.AsNoTracking().FirstOrDefaultAsync(a => a.ID == ArticleId);
            if (article == null) ModelState.AddModelError(nameof(ArticleId), "Choisissez un article.");
            if (QuantiteMin is not >= 2) ModelState.AddModelError(nameof(QuantiteMin), "Le palier commence à 2 pièces au moins.");
            if (PrixHT is not >= 0) ModelState.AddModelError(nameof(PrixHT), "Le prix ne peut pas être négatif.");
            if (article != null && PrixHT >= article.PrixVenteHT)
                ModelState.AddModelError(nameof(PrixHT), $"Le prix dégressif doit être inférieur au prix de vente ({article.PrixVenteHT:0.000} DT).");
            if (!ModelState.IsValid) { await ChargerAsync(); return Page(); }

            int articleId = ArticleId!.Value, quantiteMin = QuantiteMin!.Value; decimal prix = PrixHT!.Value;
            var existant = await _db.PrixDegressifs.FirstOrDefaultAsync(p => p.ArticleId == articleId && p.QuantiteMin == quantiteMin);
            if (existant != null) existant.PrixHT = prix;
            else _db.PrixDegressifs.Add(new PrixDegressif { ArticleId = articleId, QuantiteMin = quantiteMin, PrixHT = prix });
            await _db.SaveChangesAsync();
            await _journal.NoterAsync("Tarifs", $"Prix dégressif {article!.Reference} : dès {QuantiteMin} pièces, {PrixHT:0.000} DT HT");
            TempData["Succes"] = $"Prix dégressif enregistré pour {article.Reference}.";
            return RedirectToPage(null, null, "degressifs");
        }

        /// <summary>S47 : remise par quantité (catégorie ou tous les articles, seuil en pièces ou en cartons). Même seuil : la remise est remplacée.</summary>
        public async Task<IActionResult> OnPostRemiseQuantiteAsync()
        {
            int? categorie = RqCategorieId is > 0 ? RqCategorieId : null;
            string nom = "tous les articles";
            if (categorie != null)
            {
                var c = await _db.Categories.AsNoTracking().FirstOrDefaultAsync(x => x.Id == categorie);
                if (c == null) ModelState.AddModelError(nameof(RqCategorieId), "Catégorie inconnue.");
                else nom = c.Name;
            }
            if (RqSeuil is not >= 1 || RqSeuil > 100000) ModelState.AddModelError(nameof(RqSeuil), RqEnCartons ? "Le seuil commence à 1 carton." : "Le seuil commence à 2 pièces au moins.");
            else if (!RqEnCartons && RqSeuil < 2) ModelState.AddModelError(nameof(RqSeuil), "Le seuil commence à 2 pièces au moins.");
            if (RqRemise is not (> 0 and < 100)) ModelState.AddModelError(nameof(RqRemise), "La remise doit être comprise entre 0 et 100 % (exclus).");
            if (!ModelState.IsValid) { await ChargerAsync(); return Page(); }

            int seuil = RqSeuil!.Value; decimal remise = Math.Round(RqRemise!.Value, 2);
            var existante = await _db.RemisesQuantite.FirstOrDefaultAsync(r => r.CategoryId == categorie && r.Seuil == seuil && r.EnCartons == RqEnCartons);
            if (existante != null) existante.RemisePourcent = remise;
            else _db.RemisesQuantite.Add(new RemiseQuantite { CategoryId = categorie, Seuil = seuil, EnCartons = RqEnCartons, RemisePourcent = remise });
            await _db.SaveChangesAsync();
            var unite = RqEnCartons ? (seuil > 1 ? "cartons" : "carton") : "pièces";
            await _journal.NoterAsync("Tarifs", $"Remise par quantité, {nom} : dès {seuil} {unite}, −{remise:0.##} %");
            TempData["Succes"] = $"Remise enregistrée : {nom}, dès {seuil} {unite}, −{remise.ToString("0.##", new System.Globalization.CultureInfo("fr-FR"))} %.";
            return RedirectToPage(null, null, "remises-quantite");
        }

        public async Task<IActionResult> OnPostSupprimerRemiseQuantiteAsync(int id)
        {
            var r = await _db.RemisesQuantite.Include(x => x.Category).FirstOrDefaultAsync(x => x.Id == id);
            if (r != null)
            {
                _db.RemisesQuantite.Remove(r);
                await _db.SaveChangesAsync();
                await _journal.NoterAsync("Tarifs", $"Remise par quantité supprimée ({r.Category?.Name ?? "tous les articles"}, dès {r.Seuil} {(r.EnCartons ? "cartons" : "pièces")})");
                TempData["Succes"] = "Remise supprimée.";
            }
            return RedirectToPage(null, null, "remises-quantite");
        }

        public async Task<IActionResult> OnPostSupprimerPalierAsync(int id)
        {
            var p = await _db.PrixDegressifs.Include(x => x.Article).FirstOrDefaultAsync(x => x.Id == id);
            if (p != null)
            {
                _db.PrixDegressifs.Remove(p);
                await _db.SaveChangesAsync();
                await _journal.NoterAsync("Tarifs", $"Prix dégressif {p.Article?.Reference} dès {p.QuantiteMin} pièces supprimé");
                TempData["Succes"] = "Palier supprimé.";
            }
            return RedirectToPage(null, null, "degressifs");
        }

        private async Task ChargerAsync()
        {
            Parametres = await _db.ParametresSociete.AsNoTracking().FirstOrDefaultAsync() ?? new ParametresSociete();
            Grilles = await _db.GrillesTarifaires.AsNoTracking().OrderBy(g => g.Nom)
                .Select(g => new LigneGrille(g.Id, g.Nom, g.RemisePourcent, g.EstActive, g.Prix.Count, g.Clients.Count)).ToListAsync();
            Paliers = await _db.PrixDegressifs.AsNoTracking()
                .OrderBy(p => p.Article!.Reference).ThenBy(p => p.QuantiteMin)
                .Select(p => new LignePalier(p.Id, p.ArticleId, p.Article!.Reference, p.Article.Libelle, p.Article.PrixVenteHT, p.QuantiteMin, p.PrixHT)).ToListAsync();
            var regles = await _db.RemisesQuantite.AsNoTracking().Include(r => r.Category).ToListAsync();
            var parCategorie = await _db.Articles.AsNoTracking().Where(a => a.EstActif).GroupBy(a => a.CategoryId).Select(g => new { g.Key, N = g.Count() }).ToDictionaryAsync(x => x.Key ?? 0, x => x.N);
            var avecRegle = regles.Where(r => r.CategoryId != null).Select(r => r.CategoryId!.Value).ToHashSet();
            var horsRegle = parCategorie.Where(x => !avecRegle.Contains(x.Key)).Sum(x => x.Value);
            RemisesQuantite = regles.OrderBy(r => r.CategoryId == null ? "" : r.Category!.Name).ThenBy(r => r.EnCartons).ThenBy(r => r.Seuil)
                .Select(r => new LigneRemiseQuantite(r.Id, r.Category?.Name ?? "Tous les articles", r.Seuil, r.EnCartons, r.RemisePourcent,
                    r.CategoryId == null ? horsRegle : parCategorie.GetValueOrDefault(r.CategoryId.Value))).ToList();
            Categories = await _db.Categories.AsNoTracking().Where(c => c.IsActive).OrderBy(c => c.Name)
                .Select(c => new SelectListItem { Value = c.Id.ToString(), Text = c.Name }).ToListAsync();
            Articles = await _db.Articles.AsNoTracking().Where(a => a.EstActif).OrderBy(a => a.Reference)
                .Select(a => new SelectListItem { Value = a.ID.ToString(), Text = a.Reference + " – " + a.Libelle }).ToListAsync();
        }
    }
}
