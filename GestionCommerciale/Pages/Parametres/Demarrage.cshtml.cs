using GestionCommerciale.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace GestionCommerciale.Pages.Parametres
{
    /// <summary>S56 : assistant de démarrage (administrateur).</summary>
    public class DemarrageModel : PageModel
    {
        private readonly DemarrageService _demarrage;
        public DemarrageModel(DemarrageService demarrage) => _demarrage = demarrage;

        public EtatDemarrage Etat { get; private set; } = new(Array.Empty<EtapeDemarrage>(), false);

        public async Task OnGetAsync() => Etat = await _demarrage.EtatAsync();

        public async Task<IActionResult> OnPostTvaAsync()
        {
            if (await _demarrage.MarquerAsync(tvaVerifiee: true)) TempData["Succes"] = "Taux de TVA notés comme vérifiés.";
            else TempData["Erreur"] = "Renseignez d'abord la société (première étape).";
            return RedirectToPage();
        }

        public async Task<IActionResult> OnPostMasquerAsync(bool masque, string? retour)
        {
            if (!await _demarrage.MarquerAsync(masque: masque)) TempData["Erreur"] = "Renseignez d'abord la société (première étape).";
            else TempData["Succes"] = masque ? "L'assistant n'apparaît plus sur l'accueil. Il reste dans Administration → Démarrage." : "L'assistant est de nouveau affiché sur l'accueil.";
            return retour == "accueil" ? RedirectToPage("/Index") : RedirectToPage();
        }
    }
}
