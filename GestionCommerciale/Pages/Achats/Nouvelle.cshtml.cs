using GestionCommerciale.Data;
using GestionCommerciale.Models;
using GestionCommerciale.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;

namespace GestionCommerciale.Pages.Achats
{
    /// <summary>S36 : enregistrer une facture fournisseur à partir de ses bons de réception validés.</summary>
    public class NouvelleModel : PageModel
    {
        private readonly ApplicationDbContext _db;
        private readonly FactureAchatService _service;
        public NouvelleModel(ApplicationDbContext db, FactureAchatService service) { _db = db; _service = service; }

        [BindProperty(SupportsGet = true)] public int? FournisseurId { get; set; }
        [BindProperty] public string? ReferenceFournisseur { get; set; }
        [BindProperty] public DateTime DateFacture { get; set; } = DateTime.Today;
        [BindProperty] public DateTime? DateEcheance { get; set; }
        [BindProperty] public decimal? MontantTtcFournisseur { get; set; }
        [BindProperty] public bool AppliquerTimbre { get; set; } = true;
        [BindProperty] public string? Commentaire { get; set; }
        [BindProperty] public List<int> Bons { get; set; } = new();

        public SelectList Fournisseurs { get; private set; } = null!;
        public List<BonReception> BonsDisponibles { get; private set; } = new();
        public Fournisseur? Fournisseur { get; private set; }
        public decimal Timbre { get; private set; }

        public async Task OnGetAsync()
        {
            await ChargerAsync();
            Bons = BonsDisponibles.Select(b => b.Id).ToList();   // tout coché par défaut
        }

        public async Task<IActionResult> OnPostAsync()
        {
            if (FournisseurId == null) { ModelState.AddModelError(string.Empty, "Choisissez le fournisseur."); await ChargerAsync(); return Page(); }
            var (facture, erreur) = await _service.CreerAsync(new SaisieFactureAchat(FournisseurId.Value, ReferenceFournisseur, DateFacture,
                DateEcheance, Bons, MontantTtcFournisseur, AppliquerTimbre, Commentaire));
            if (facture == null)
            {
                ModelState.AddModelError(string.Empty, erreur!);
                await ChargerAsync();
                return Page();
            }
            TempData["Succes"] = $"Facture {facture.Numero} enregistrée." + (facture.Ecart is { } e && e != 0
                ? $" Attention : écart de {Helpers.FormatMontants.Dinars(e)} DT avec le montant de la facture du fournisseur." : "");
            return RedirectToPage("Facture", new { id = facture.Id });
        }

        private async Task ChargerAsync()
        {
            Fournisseurs = new SelectList(await _db.Fournisseurs.AsNoTracking().OrderBy(f => f.Nom).Select(f => new { f.Id, f.Nom }).ToListAsync(), "Id", "Nom", FournisseurId);
            Timbre = await _db.ParametresSociete.Select(p => p.TimbreFiscal).FirstOrDefaultAsync();
            if (FournisseurId != null)
            {
                Fournisseur = await _db.Fournisseurs.AsNoTracking().FirstOrDefaultAsync(f => f.Id == FournisseurId);
                BonsDisponibles = await _service.BonsAFacturerAsync(FournisseurId.Value);
            }
        }
    }
}
