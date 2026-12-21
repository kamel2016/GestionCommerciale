using GestionCommerciale.Data;
using GestionCommerciale.Enums;
using GestionCommerciale.Models;
using GestionCommerciale.Services.Interface;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;

namespace GestionCommerciale.Pages.Factures
{
    /// <summary>
    /// Modification d'un brouillon : l'échéance (tous les brouillons) et, pour une facture DIRECTE seulement, les lignes (articles et quantités).
    /// Les lignes d'une facture issue de bons de livraison sont affichées mais ne se modifient pas.
    /// </summary>
    public class EditModel : PageModel
    {
        private readonly ApplicationDbContext _db;
        private readonly IFactureService _factureService;

        public EditModel(ApplicationDbContext db, IFactureService factureService)
        {
            _db = db;
            _factureService = factureService;
        }

        public class LigneSaisie
        {
            public int? ArticleId { get; set; }
            public int? Quantite { get; set; }
        }

        [BindProperty(SupportsGet = true)] public int Id { get; set; }
        [BindProperty] public DateTime? Echeance { get; set; }
        [BindProperty] public List<LigneSaisie> Lignes { get; set; } = new();

        public Facture Facture { get; set; } = null!;
        public bool LignesModifiables { get; set; }
        public List<SelectListItem> Articles { get; set; } = new();
        public string? Erreur { get; set; }

        public async Task<IActionResult> OnGetAsync(int id)
        {
            Id = id;
            var f = await ChargerAsync();
            if (f == null) return NotFound();
            if (f.Statut != StatutFacture.Brouillon) return RedirectToPage("Details", new { id });

            Echeance = f.DateEcheance ?? DateTime.Today;
            Lignes = f.Lignes.OrderBy(l => l.Id).Select(l => new LigneSaisie { ArticleId = l.ArticleId, Quantite = (int)l.Quantite }).ToList();
            await PreparerAsync(f);
            return Page();
        }

        public async Task<IActionResult> OnPostAsync(int id)
        {
            Id = id;
            var f = await ChargerAsync();
            if (f == null) return NotFound();
            if (f.Statut != StatutFacture.Brouillon) return RedirectToPage("Details", new { id });

            await PreparerAsync(f);
            if (Echeance == null || Echeance.Value.Date < DateTime.Today)
            {
                Erreur = Echeance == null ? "Veuillez saisir une date d'échéance." : "L'échéance ne peut pas être antérieure à aujourd'hui.";
                return Page();
            }

            try
            {
                if (LignesModifiables)
                {
                    var saisies = (Lignes ?? new()).Where(l => l.ArticleId != null).Select(l => (l.ArticleId!.Value, l.Quantite ?? 0)).ToList();
                    await _factureService.ModifierDirecteAsync(id, saisies);
                }
                await _factureService.ModifierEcheanceAsync(id, Echeance.Value);
                TempData["Message"] = "Facture modifiée.";
                return RedirectToPage("Details", new { id });
            }
            catch (InvalidOperationException ex)
            {
                Erreur = ex.Message;
                _db.ChangeTracker.Clear();
                if (Lignes == null || Lignes.Count == 0) Lignes = new() { new LigneSaisie { Quantite = 1 } };
                return Page();
            }
        }

        private Task<Facture?> ChargerAsync() => _db.Factures.AsNoTracking()
            .Include(f => f.Client)
            .Include(f => f.Lignes).ThenInclude(l => l.Article)
            .Include(f => f.BonsLivraison).ThenInclude(l => l.BonLivraison)
            .FirstOrDefaultAsync(f => f.Id == Id);

        private async Task PreparerAsync(Facture f)
        {
            Facture = f;
            LignesModifiables = f.BonLivraisonId == null && !f.BonsLivraison.Any() && f.RegleCalcul >= 2;
            if (LignesModifiables)
                Articles = await _db.Articles.AsNoTracking()
                    .Where(a => a.EstActif || f.Lignes.Select(l => l.ArticleId).Contains(a.ID))
                    .OrderBy(a => a.Libelle)
                    .Select(a => new SelectListItem { Value = a.ID.ToString(), Text = a.Reference + " - " + a.Libelle + " (stock : " + a.Quantite + ")" })
                    .ToListAsync();
        }
    }
}
