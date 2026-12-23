using GestionCommerciale.Data;
using GestionCommerciale.Services;
using GestionCommerciale.Services.Interface;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;

namespace GestionCommerciale.Pages.Factures
{
    /// <summary>S35 : chèques et traites reçus (portefeuille, remise en banque, encaissement, impayés).</summary>
    public class PortefeuilleModel : PageModel
    {
        private readonly PortefeuilleService _service;
        private readonly IReglementService _reglements;
        private readonly ApplicationDbContext _db;

        public PortefeuilleModel(PortefeuilleService service, IReglementService reglements, ApplicationDbContext db)
        {
            _service = service; _reglements = reglements; _db = db;
        }

        [BindProperty(SupportsGet = true)] public VuePortefeuille Vue { get; set; } = VuePortefeuille.Portefeuille;
        /// <summary>Afficher seulement les effets arrivés à échéance (aujourd'hui ou avant).</summary>
        [BindProperty(SupportsGet = true)] public bool AEcheance { get; set; }

        [BindProperty] public List<int> Choix { get; set; } = new();
        [BindProperty] public string? Banque { get; set; }
        [BindProperty] public DateTime Date { get; set; } = DateTime.Today;

        public List<LigneEffet> Effets { get; private set; } = new();
        public (decimal Portefeuille, decimal AEcheance, decimal Remis, decimal ImpayesMois) Totaux { get; private set; }
        public List<string> Banques { get; private set; } = new();

        public async Task OnGetAsync() => await ChargerAsync();

        public async Task<IActionResult> OnPostRemettreAsync()
        {
            try
            {
                var numero = await _service.RemettreAsync(Choix.Distinct().ToList(), Banque, Date);
                TempData["Succes"] = $"Bordereau {numero} créé : {Choix.Distinct().Count()} effet(s) remis en banque.";
                TempData["Bordereau"] = numero;
                return RedirectToPage(new { vue = VuePortefeuille.Remis });
            }
            catch (InvalidOperationException ex) { return await ErreurAsync(ex.Message); }
            catch (DbUpdateConcurrencyException) { return await ErreurAsync("Ces effets ont été modifiés entre-temps. Rechargez la page."); }
        }

        public async Task<IActionResult> OnPostEncaisserAsync()
        {
            try
            {
                var n = await _service.EncaisserAsync(Choix.Distinct().ToList(), Date);
                TempData["Succes"] = $"{n} effet(s) marqué(s) encaissé(s).";
                return RedirectToPage(new { vue = Vue });
            }
            catch (InvalidOperationException ex) { return await ErreurAsync(ex.Message); }
            catch (DbUpdateConcurrencyException) { return await ErreurAsync("Ces effets ont été modifiés entre-temps. Rechargez la page."); }
        }

        /// <summary>Impayé : le règlement est annulé (la facture redevient due) et marqué impayé.</summary>
        public async Task<IActionResult> OnPostImpayeAsync(int reglementId, string? motif)
        {
            try
            {
                await _reglements.DeclarerImpayeAsync(reglementId, motif);
                var r = await _db.Reglements.AsNoTracking().Include(x => x.Facture).FirstAsync(x => x.Id == reglementId);
                // Le journal automatique note déjà « Règlement impayé » (InterceptionJournal).
                TempData["Succes"] = $"Impayé enregistré : la facture {r.Facture.Numero} est de nouveau due.";
                return RedirectToPage(new { vue = VuePortefeuille.Impayes });
            }
            catch (InvalidOperationException ex) { return await ErreurAsync(ex.Message); }
            catch (DbUpdateConcurrencyException) { return await ErreurAsync("Ce règlement a été modifié entre-temps. Rechargez la page."); }
        }

        public async Task<IActionResult> OnGetBordereauAsync(string numero)
        {
            var effets = await _service.ListerAsync(VuePortefeuille.Remis, numeroRemise: numero);
            if (effets.Count == 0) effets = await _service.ListerAsync(VuePortefeuille.Encaisses, numeroRemise: numero);
            if (effets.Count == 0) return NotFound();
            var societe = await _db.ParametresSociete.AsNoTracking().Select(p => p.RaisonSociale).FirstOrDefaultAsync() ?? "";
            return File(PortefeuilleService.BordereauPdf(numero, effets, societe), "application/pdf", $"Bordereau-{numero}.pdf");
        }

        private async Task<IActionResult> ErreurAsync(string message)
        {
            ModelState.AddModelError(string.Empty, message);
            await ChargerAsync();
            return Page();
        }

        private async Task ChargerAsync()
        {
            Effets = await _service.ListerAsync(Vue, AEcheance && Vue == VuePortefeuille.Portefeuille ? DateTime.Today : null);
            Totaux = await _service.TotauxAsync(DateTime.Today);
            Banques = await _db.Reglements.AsNoTracking().Where(r => r.BanqueRemise != null).Select(r => r.BanqueRemise!).Distinct().OrderBy(b => b).Take(20).ToListAsync();
        }
    }
}
