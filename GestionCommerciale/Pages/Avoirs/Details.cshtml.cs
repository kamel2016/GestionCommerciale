using GestionCommerciale.Data;
using GestionCommerciale.Models;
using GestionCommerciale.Services.Interface;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;

namespace GestionCommerciale.Pages.Avoirs
{
    [GestionCommerciale.Securite.ReserveAdmin("Valider", "Annuler")]
    public class DetailsModel : PageModel
    {
        private readonly ApplicationDbContext _db;
        private readonly IAvoirService _service;

        public DetailsModel(ApplicationDbContext db, IAvoirService service)
        {
            _db = db;
            _service = service;
        }

        public Avoir Avoir { get; set; } = null!;

        [TempData] public string? Message { get; set; }
        [TempData] public string? Erreur { get; set; }

        public async Task<IActionResult> OnGetAsync(int id)
        {
            var a = await _db.Avoirs.AsNoTracking().Include(x => x.Facture).Include(x => x.Client).Include(x => x.Lignes)
                .FirstOrDefaultAsync(x => x.Id == id);
            if (a == null) return NotFound();
            Avoir = a;
            return Page();
        }

        public async Task<IActionResult> OnPostValiderAsync(int id)
        {
            var (ok, erreur) = await _service.ValiderAsync(id);
            if (ok) Message = "Avoir validé.";
            else Erreur = erreur;
            return RedirectToPage(new { id });
        }

        public async Task<IActionResult> OnPostAnnulerAsync(int id)
        {
            try
            {
                await _service.AnnulerBrouillonAsync(id);
                Message = "Brouillon d'avoir annulé.";
            }
            catch (InvalidOperationException ex)
            {
                Erreur = ex.Message;
            }
            return RedirectToPage(new { id });
        }
    }
}
