using GestionCommerciale.Data;
using GestionCommerciale.Models;
using GestionCommerciale.Models.Enums;
using GestionCommerciale.Services.Interface;
using GestionCommerciale.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;

namespace GestionCommerciale.Pages.Factures
{
    [GestionCommerciale.Securite.ReserveAdmin("Annuler", "Impaye")]
    public class ReglementsModel : PageModel
    {
        private readonly ApplicationDbContext _db;
        private readonly IReglementService _service;

        public ReglementsModel(ApplicationDbContext db, IReglementService service)
        {
            _db = db;
            _service = service;
        }

        public Facture Facture { get; set; } = null!;
        public List<Reglement> Reglements { get; set; } = new();

        /// <summary>Vrai quand le dernier envoi a dépassé le seuil d'alerte espèces : la page affiche la case de confirmation.</summary>
        public bool ConfirmationEspecesRequise { get; set; }

        [BindProperty]
        public Reglement Nouveau { get; set; } = new();

        public async Task<IActionResult> OnGetAsync(int id)
        {
            if (!await ChargerAsync(id)) return NotFound();

            Nouveau.FactureId = id;
            Nouveau.DateReglement = DateTime.Today;
            // Suggestion MODIFIABLE : la retenue encore attendue d'après la facture, le reste étant à encaisser. Le montant du certificat prime.
            var reste = Facture.ResteAPayer;
            var retenue = Facture.RetenueSourceApplicable
                ? Math.Min(Math.Max(0m, Facture.MontantRetenueSource - Facture.RetenueRecue), reste)
                : 0m;
            Nouveau.MontantRetenueSource = retenue;
            Nouveau.Montant = reste - retenue;
            return Page();
        }

        public async Task<IActionResult> OnPostAjouterAsync(int id)
        {
            Nouveau.FactureId = id;
            ModelState.Remove("Nouveau.Facture");

            if (!await ChargerAsync(id)) return NotFound();

            if (!ModelState.IsValid) return Page();

            try
            {
                await _service.AjouterAsync(Nouveau);
                TempData["Success"] = "Règlement enregistré.";
                return RedirectToPage(new { id });
            }
            catch (ConfirmationEspecesRequiseException ex)
            {
                ConfirmationEspecesRequise = true;
                ModelState.AddModelError(string.Empty, ex.Message);
                return Page();
            }
            catch (InvalidOperationException ex)
            {
                ModelState.AddModelError(string.Empty, ex.Message);
                return Page();
            }
        }

        public async Task<IActionResult> OnPostImpayeAsync(int id, int reglementId, string? motif)
        {
            try
            {
                await _service.DeclarerImpayeAsync(reglementId, motif);
                TempData["Success"] = "Règlement déclaré impayé : la créance est rouverte.";
            }
            catch (InvalidOperationException ex)
            {
                TempData["Erreur"] = ex.Message;
            }
            return RedirectToPage(new { id });
        }

        public async Task<IActionResult> OnPostAnnulerAsync(int id, int reglementId, string? motif)
        {
            try
            {
                await _service.AnnulerAsync(reglementId, motif);
                TempData["Success"] = "Règlement annulé : la facture a été recalculée.";
            }
            catch (InvalidOperationException ex)
            {
                TempData["Erreur"] = ex.Message;
            }
            return RedirectToPage(new { id });
        }

        private async Task<bool> ChargerAsync(int id)
        {
            var f = await _db.Factures
                .Include(x => x.Client)
                .AsNoTracking()
                .FirstOrDefaultAsync(x => x.Id == id);

            if (f == null) return false;

            Facture = f;
            Reglements = await _service.GetByFactureAsync(id);
            return true;
        }
    }
}