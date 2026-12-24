using GestionCommerciale.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace GestionCommerciale.Pages.Pilotage
{
    /// <summary>S54 : objectifs mensuels des commerciaux et suivi.</summary>
    public class ObjectifsModel : PageModel
    {
        private readonly ObjectifService _service;
        private readonly Securite.Journal _journal;
        public ObjectifsModel(ObjectifService service, Securite.Journal journal) { _service = service; _journal = journal; }

        /// <summary>Mois affiché, au format aaaa-mm.</summary>
        [BindProperty(SupportsGet = true)] public string? Mois { get; set; }
        [BindProperty] public Dictionary<int, decimal?> Montants { get; set; } = new();

        public DateTime Debut { get; private set; }
        public List<SuiviObjectif> Suivi { get; private set; } = new();
        public bool MoisEnCours => Debut.Year == DateTime.Today.Year && Debut.Month == DateTime.Today.Month;

        public async Task OnGetAsync() => await ChargerAsync();

        public async Task<IActionResult> OnPostAsync()
        {
            Lire();
            var erreur = await _service.EnregistrerAsync(Debut.Year, Debut.Month, Montants);
            if (erreur != null) { ModelState.AddModelError(string.Empty, erreur); await ChargerAsync(); return Page(); }
            await _journal.NoterAsync("Objectifs", $"Objectifs de {Debut:MM/yyyy} enregistrés");
            TempData["Succes"] = $"Objectifs de {Debut.ToString("MMMM yyyy", Fr)} enregistrés.";
            return RedirectToPage(new { Mois = Debut.ToString("yyyy-MM") });
        }

        public async Task<IActionResult> OnPostCopierAsync()
        {
            Lire();
            var n = await _service.CopierMoisPrecedentAsync(Debut.Year, Debut.Month);
            TempData["Succes"] = n == 0 ? "Aucun objectif à reprendre du mois précédent." : $"{n} objectif(s) repris du mois précédent.";
            if (n > 0) await _journal.NoterAsync("Objectifs", $"{n} objectif(s) de {Debut:MM/yyyy} repris du mois précédent");
            return RedirectToPage(new { Mois = Debut.ToString("yyyy-MM") });
        }

        private static readonly System.Globalization.CultureInfo Fr = new("fr-FR");

        private void Lire()
        {
            Debut = DateTime.TryParseExact(Mois, "yyyy-MM", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out var d)
                && d.Year is >= 2000 and <= 2100 ? d : new DateTime(DateTime.Today.Year, DateTime.Today.Month, 1);
        }

        private async Task ChargerAsync()
        {
            Lire();
            Suivi = await _service.SuiviAsync(Debut.Year, Debut.Month, DateTime.Today);
        }
    }
}
