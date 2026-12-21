using System.Net;
using GestionCommerciale.Securite;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace GestionCommerciale.Pages
{
    /// <summary>
    /// Première installation : crée l'administrateur. Ouverte seulement tant qu'aucun compte n'existe, et seulement depuis l'ordinateur
    /// serveur. Attention : derrière un serveur mandataire local, toutes les requêtes paraissent locales.
    /// </summary>
    public class InstallationModel : PageModel
    {
        private readonly GestionComptes _comptes;
        public InstallationModel(GestionComptes comptes) => _comptes = comptes;

        [BindProperty] public string? Email { get; set; }
        [BindProperty] public string? MotDePasse { get; set; }
        [BindProperty] public string? Confirmation { get; set; }
        public List<string> Erreurs { get; set; } = new();

        private async Task<bool> OuverteAsync()
        {
            var ip = HttpContext.Connection.RemoteIpAddress;       // nulle seulement hors réseau (tests en mémoire)
            return (ip == null || IPAddress.IsLoopback(ip)) && await _comptes.AucunCompteAsync();
        }

        public async Task<IActionResult> OnGetAsync() => await OuverteAsync() ? Page() : NotFound();

        public async Task<IActionResult> OnPostAsync()
        {
            if (!await OuverteAsync()) return NotFound();
            if (MotDePasse != Confirmation)
                Erreurs.Add("Les deux mots de passe sont différents.");
            else
                Erreurs = await _comptes.CreerAsync(Email ?? "", MotDePasse ?? "", Roles.Admin);
            return Erreurs.Count == 0 ? RedirectToPage("/Compte/Connexion") : Page();
        }
    }
}
