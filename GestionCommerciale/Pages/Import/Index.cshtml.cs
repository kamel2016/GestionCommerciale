using GestionCommerciale.Securite;
using GestionCommerciale.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace GestionCommerciale.Pages.Import
{
    [RequestSizeLimit(TailleMaximum + 100_000)]
    public class IndexModel : PageModel
    {
        public const int TailleMaximum = 5 * 1024 * 1024;
        private readonly ImportService _import;
        private readonly Securite.Journal _journal;

        public IndexModel(ImportService import, Securite.Journal journal)
        {
            _import = import;
            _journal = journal;
        }

        [BindProperty(SupportsGet = true)] public TypeImport Type { get; set; }
        public ResultatImport? Resultat { get; set; }
        public string? Erreur { get; set; }

        public void OnGet() { }

        public IActionResult OnGetModele()
            => File(ImportService.Modele(Type), "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", $"modele_{Type.ToString().ToLower()}.xlsx");

        public Task<IActionResult> OnPostSimulerAsync(IFormFile? fichier) => TraiterAsync(fichier, simulation: true);
        public Task<IActionResult> OnPostImporterAsync(IFormFile? fichier) => TraiterAsync(fichier, simulation: false);

        private async Task<IActionResult> TraiterAsync(IFormFile? fichier, bool simulation)
        {
            if (fichier == null || fichier.Length == 0) Erreur = "Choisissez un fichier.";
            else if (fichier.Length > TailleMaximum) Erreur = "Le fichier dépasse 5 Mo.";
            else
            {
                using var flux = new MemoryStream();
                await fichier.CopyToAsync(flux);
                flux.Position = 0;
                Resultat = await _import.ImporterAsync(Type, flux, simulation);
                if (!simulation && Resultat.Reussi)
                    await _journal.NoterAsync("Import Excel", $"{Type} : {Resultat.Crees} créé(s), {Resultat.Ignores} ignoré(s) — {Path.GetFileName(fichier.FileName)}");
            }
            return Page();
        }
    }
}
