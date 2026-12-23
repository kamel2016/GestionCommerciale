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
            Articles = await _db.Articles.AsNoTracking().Where(a => a.EstActif).OrderBy(a => a.Reference)
                .Select(a => new SelectListItem { Value = a.ID.ToString(), Text = a.Reference + " – " + a.Libelle }).ToListAsync();
        }
    }
}
