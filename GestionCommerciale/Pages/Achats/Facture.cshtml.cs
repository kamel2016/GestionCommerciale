using GestionCommerciale.Data;
using GestionCommerciale.Models;
using GestionCommerciale.Models.Enums;
using GestionCommerciale.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;

namespace GestionCommerciale.Pages.Achats
{
    /// <summary>S36 : une facture fournisseur, ses bons de réception et ses paiements.</summary>
    public class FactureModel : PageModel
    {
        private readonly ApplicationDbContext _db;
        private readonly FactureAchatService _service;
        public FactureModel(ApplicationDbContext db, FactureAchatService service) { _db = db; _service = service; }

        public FactureAchat Facture { get; private set; } = null!;

        [BindProperty] public DateTime DatePaiement { get; set; } = DateTime.Today;
        [BindProperty] public decimal? Montant { get; set; }
        [BindProperty] public ModeReglement Mode { get; set; } = ModeReglement.Virement;
        [BindProperty] public string? Reference { get; set; }
        [BindProperty] public string? Banque { get; set; }
        [BindProperty] public DateTime? DateEcheance { get; set; }
        [BindProperty] public string? Note { get; set; }

        public async Task<IActionResult> OnGetAsync(int id)
        {
            if (!await ChargerAsync(id)) return NotFound();
            Montant = Facture.ResteAPayer;
            return Page();
        }

        public async Task<IActionResult> OnPostPayerAsync(int id)
        {
            var erreur = Montant == null ? "Indiquez le montant." : await _service.PayerAsync(new PaiementFournisseur
            {
                FactureAchatId = id, DatePaiement = DatePaiement, Montant = Montant.Value, Mode = Mode,
                Reference = Reference, Banque = Banque, DateEcheance = DateEcheance, Note = Note
            });
            return await ResultatAsync(id, erreur, "Paiement enregistré.");
        }

        public async Task<IActionResult> OnPostAnnulerPaiementAsync(int id, int paiementId, string? motif)
            => await ResultatAsync(id, await _service.AnnulerPaiementAsync(paiementId, motif), "Paiement annulé.");

        public async Task<IActionResult> OnPostAnnulerAsync(int id, string? motif)
            => await ResultatAsync(id, await _service.AnnulerAsync(id, motif), "Facture annulée : ses bons de réception sont de nouveau à facturer.");

        private async Task<IActionResult> ResultatAsync(int id, string? erreur, string succes)
        {
            if (erreur == null) { TempData["Succes"] = succes; return RedirectToPage(new { id }); }
            ModelState.AddModelError(string.Empty, erreur);
            if (!await ChargerAsync(id)) return NotFound();
            return Page();
        }

        private async Task<bool> ChargerAsync(int id)
        {
            var f = await _db.FacturesAchat.AsNoTracking()
                .Include(x => x.Fournisseur).Include(x => x.BonsReception).Include(x => x.Paiements)
                .FirstOrDefaultAsync(x => x.Id == id);
            if (f == null) return false;
            Facture = f;
            return true;
        }
    }
}
