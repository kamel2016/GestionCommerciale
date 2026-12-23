using GestionCommerciale.Data;
using GestionCommerciale.Models;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;

namespace GestionCommerciale.Pages.Tarifs
{
    /// <summary>S34 : une grille tarifaire, ses prix spécifiques et ses clients.</summary>
    public class GrilleModel : PageModel
    {
        private readonly ApplicationDbContext _db;
        private readonly Securite.Journal _journal;
        public GrilleModel(ApplicationDbContext db, Securite.Journal journal) { _db = db; _journal = journal; }

        public record LignePrix(int Id, int ArticleId, string Reference, string Libelle, decimal PrixVente, decimal PrixHT);

        public GrilleTarifaire Grille { get; private set; } = new();
        public List<LignePrix> Prix { get; private set; } = new();
        public List<(int Id, string Code, string Nom)> Clients { get; private set; } = new();
        public List<SelectListItem> Articles { get; private set; } = new();

        [BindProperty] public string? Nom { get; set; }
        [BindProperty] public decimal? Remise { get; set; }
        [BindProperty] public bool Active { get; set; }
        [BindProperty] public int? ArticleId { get; set; }
        [BindProperty] public decimal? PrixHT { get; set; }

        public async Task<IActionResult> OnGetAsync(int id)
        {
            if (!await ChargerAsync(id)) return NotFound();
            Nom = Grille.Nom; Remise = Grille.RemisePourcent; Active = Grille.EstActive;
            return Page();
        }

        public async Task<IActionResult> OnPostEnregistrerAsync(int id)
        {
            var g = await _db.GrillesTarifaires.FirstOrDefaultAsync(x => x.Id == id);
            if (g == null) return NotFound();
            var nom = Nom?.Trim() ?? "";
            if (nom.Length == 0 || nom.Length > 60) ModelState.AddModelError(nameof(Nom), "Donnez un nom à la grille (60 caractères au plus).");
            else if (await _db.GrillesTarifaires.AnyAsync(x => x.Id != id && x.Nom.ToLower() == nom.ToLower())) ModelState.AddModelError(nameof(Nom), "Une grille porte déjà ce nom.");
            if (Remise is not (>= 0 and <= 100)) ModelState.AddModelError(nameof(Remise), "La remise doit être comprise entre 0 et 100 %.");
            if (!ModelState.IsValid) { await ChargerAsync(id); return Page(); }

            g.Nom = nom; g.RemisePourcent = Remise!.Value; g.EstActive = Active;
            await _db.SaveChangesAsync();
            await _journal.NoterAsync("Tarifs", $"Grille « {nom} » modifiée : remise {Remise:0.##} %, {(Active ? "active" : "désactivée")}");
            TempData["Succes"] = "Grille enregistrée.";
            return RedirectToPage(new { id });
        }

        public async Task<IActionResult> OnPostPrixAsync(int id)
        {
            var g = await _db.GrillesTarifaires.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id);
            if (g == null) return NotFound();
            var article = await _db.Articles.AsNoTracking().FirstOrDefaultAsync(a => a.ID == ArticleId);
            if (article == null) ModelState.AddModelError(nameof(ArticleId), "Choisissez un article.");
            if (PrixHT is not >= 0) ModelState.AddModelError(nameof(PrixHT), "Le prix ne peut pas être négatif.");
            if (!ModelState.IsValid) { await ChargerAsync(id); Nom = g.Nom; Remise = g.RemisePourcent; Active = g.EstActive; return Page(); }

            int articleId = ArticleId!.Value; decimal prix = PrixHT!.Value;
            var existant = await _db.PrixGrilles.FirstOrDefaultAsync(p => p.GrilleTarifaireId == id && p.ArticleId == articleId);
            if (existant != null) existant.PrixHT = prix;
            else _db.PrixGrilles.Add(new PrixGrille { GrilleTarifaireId = id, ArticleId = articleId, PrixHT = prix });
            await _db.SaveChangesAsync();
            await _journal.NoterAsync("Tarifs", $"Grille « {g.Nom} » : {article!.Reference} à {PrixHT:0.000} DT HT");
            TempData["Succes"] = $"Prix de {article.Reference} enregistré.";
            return RedirectToPage(new { id });
        }

        public async Task<IActionResult> OnPostSupprimerPrixAsync(int id, int prixId)
        {
            var p = await _db.PrixGrilles.Include(x => x.Article).Include(x => x.GrilleTarifaire).FirstOrDefaultAsync(x => x.Id == prixId && x.GrilleTarifaireId == id);
            if (p != null)
            {
                _db.PrixGrilles.Remove(p);
                await _db.SaveChangesAsync();
                await _journal.NoterAsync("Tarifs", $"Grille « {p.GrilleTarifaire?.Nom} » : prix de {p.Article?.Reference} retiré");
                TempData["Succes"] = "Prix retiré : l'article suit la remise de la grille.";
            }
            return RedirectToPage(new { id });
        }

        public async Task<IActionResult> OnPostSupprimerAsync(int id)
        {
            var g = await _db.GrillesTarifaires.Include(x => x.Clients).FirstOrDefaultAsync(x => x.Id == id);
            if (g == null) return RedirectToPage("Index");
            if (g.Clients.Count > 0)
            {
                TempData["Erreur"] = $"{g.Clients.Count} client(s) utilisent cette grille : changez leur grille, ou désactivez-la.";
                return RedirectToPage(new { id });
            }
            _db.GrillesTarifaires.Remove(g);   // ses prix spécifiques partent avec elle
            await _db.SaveChangesAsync();
            await _journal.NoterAsync("Tarifs", $"Grille « {g.Nom} » supprimée");
            TempData["Succes"] = $"Grille « {g.Nom} » supprimée.";
            return RedirectToPage("Index");
        }

        private async Task<bool> ChargerAsync(int id)
        {
            var g = await _db.GrillesTarifaires.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id);
            if (g == null) return false;
            Grille = g;
            Prix = await _db.PrixGrilles.AsNoTracking().Where(p => p.GrilleTarifaireId == id).OrderBy(p => p.Article!.Reference)
                .Select(p => new LignePrix(p.Id, p.ArticleId, p.Article!.Reference, p.Article.Libelle, p.Article.PrixVenteHT, p.PrixHT)).ToListAsync();
            Clients = (await _db.Clients.AsNoTracking().Where(c => c.GrilleTarifaireId == id).OrderBy(c => c.Nom)
                .Select(c => new { c.Id, c.Code, c.Nom }).ToListAsync()).Select(c => (c.Id, c.Code, c.Nom)).ToList();
            Articles = await _db.Articles.AsNoTracking().Where(a => a.EstActif).OrderBy(a => a.Reference)
                .Select(a => new SelectListItem { Value = a.ID.ToString(), Text = a.Reference + " – " + a.Libelle + " (" + a.PrixVenteHT + " DT)" }).ToListAsync();
            return true;
        }
    }
}
