using GestionCommerciale.Data;
using GestionCommerciale.Services.Interface;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;

namespace GestionCommerciale.Pages.Devis
{
    public class EditModel : PageModel
    {
        private readonly ApplicationDbContext _db;
        private readonly IDevisService _devis;

        public EditModel(ApplicationDbContext db, IDevisService devis) { _db = db; _devis = devis; }

        [BindProperty] public DevisSaisie Saisie { get; set; } = new();
        public DevisListes Listes { get; private set; } = default!;
        public string Numero { get; private set; } = "";

        public async Task<IActionResult> OnGetAsync(int id)
        {
            var d = await _db.Devis.AsNoTracking().Include(x => x.Lignes).FirstOrDefaultAsync(x => x.Id == id);
            if (d == null) return NotFound();
            if (!d.EstModifiable)
            {
                TempData["Erreur"] = "Seul un devis en brouillon est modifiable. Créez une nouvelle version.";
                return RedirectToPage("Details", new { id });
            }
            Numero = d.NumeroComplet;
            Saisie = DevisSaisie.Depuis(d);
            Listes = await DevisListes.ChargerAsync(_db, d.ClientId);
            return Page();
        }

        public async Task<IActionResult> OnPostAsync(int id)
        {
            var existant = await _db.Devis.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id);
            if (existant == null) return NotFound();
            Numero = existant.NumeroComplet;

            var devis = ModelState.IsValid ? await Saisie.ConstruireAsync(_db, ModelState, User.IsInRole(Securite.Roles.Admin)) : null;
            if (devis != null)
            {
                devis.Id = id;
                try
                {
                    await _devis.MettreAJourAsync(devis);
                    TempData["Succes"] = $"Devis {Numero} enregistré.";
                    return RedirectToPage("Details", new { id });
                }
                catch (InvalidOperationException ex)
                {
                    ModelState.AddModelError(string.Empty, ex.Message);
                }
            }
            Listes = await DevisListes.ChargerAsync(_db, Saisie.ClientId);
            return Page();
        }
    }
}
