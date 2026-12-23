using GestionCommerciale.Data;
using GestionCommerciale.Services.Interface;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace GestionCommerciale.Pages.Devis
{
    public class CreateModel : PageModel
    {
        private readonly ApplicationDbContext _db;
        private readonly IDevisService _devis;

        public CreateModel(ApplicationDbContext db, IDevisService devis) { _db = db; _devis = devis; }

        [BindProperty] public DevisSaisie Saisie { get; set; } = new();
        public DevisListes Listes { get; private set; } = default!;

        public async Task OnGetAsync(int? clientId)
        {
            Saisie.ClientId = clientId;
            Listes = await DevisListes.ChargerAsync(_db, clientId);
        }

        public async Task<IActionResult> OnPostAsync()
        {
            var devis = ModelState.IsValid ? await Saisie.ConstruireAsync(_db, ModelState, User.IsInRole(Securite.Roles.Admin)) : null;
            if (devis == null)
            {
                Listes = await DevisListes.ChargerAsync(_db, Saisie.ClientId);
                return Page();
            }
            try
            {
                await _devis.CreerAsync(devis, User.Identity?.Name ?? "");
            }
            catch (InvalidOperationException ex)
            {
                ModelState.AddModelError(string.Empty, ex.Message);
                Listes = await DevisListes.ChargerAsync(_db, Saisie.ClientId);
                return Page();
            }
            TempData["Succes"] = $"Devis {devis.NumeroComplet} enregistré en brouillon.";
            return RedirectToPage("Details", new { id = devis.Id });
        }
    }
}
