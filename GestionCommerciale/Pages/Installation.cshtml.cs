using System.Net;
using System.Security.Cryptography;
using System.Text;
using GestionCommerciale.Infrastructure;
using GestionCommerciale.Securite;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace GestionCommerciale.Pages
{
    /// <summary>
    /// Première installation : crée l'administrateur. Ouverte seulement tant qu'aucun compte n'existe, et seulement :
    /// - depuis l'ordinateur serveur (connexion locale directe), ou
    /// - S19 : chez un hébergeur, avec le jeton secret de la variable d'environnement INSTALLATION_JETON (16 caractères au moins),
    ///   donné dans l'adresse : /Installation?jeton=…
    /// Avec le réglage Hebergement__Mandataire=true, aucune requête n'est tenue pour locale (toutes passent par le mandataire) :
    /// un faux en-tête X-Forwarded-For « 127.0.0.1 » n'ouvre donc pas la page.
    /// Attention : derrière un serveur mandataire local qui n'envoie pas cet en-tête, toutes les requêtes paraissent locales.
    /// </summary>
    public class InstallationModel : PageModel
    {
        public const int LongueurMinimaleJeton = 16;

        private readonly GestionComptes _comptes;
        private readonly IConfiguration _configuration;

        public InstallationModel(GestionComptes comptes, IConfiguration configuration)
        {
            _comptes = comptes;
            _configuration = configuration;
        }

        /// <summary>Jeton d'installation (adresse de la page, puis champ caché du formulaire).</summary>
        [BindProperty(SupportsGet = true)] public string? Jeton { get; set; }

        [BindProperty] public string? Email { get; set; }
        [BindProperty] public string? MotDePasse { get; set; }
        [BindProperty] public string? Confirmation { get; set; }
        public List<string> Erreurs { get; set; } = new();

        private async Task<bool> OuverteAsync() => (ConnexionLocale() || JetonValide()) && await _comptes.AucunCompteAsync();

        private bool ConnexionLocale()
        {
            if (_configuration.GetValue<bool>(Hebergement.CleMandataire)) return false;
            var ip = HttpContext.Connection.RemoteIpAddress;       // nulle seulement hors réseau (tests en mémoire)
            return ip == null || IPAddress.IsLoopback(ip);
        }

        private bool JetonValide()
        {
            var attendu = _configuration["INSTALLATION_JETON"];
            if (string.IsNullOrWhiteSpace(attendu) || attendu.Length < LongueurMinimaleJeton || string.IsNullOrEmpty(Jeton)) return false;
            return CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(Jeton), Encoding.UTF8.GetBytes(attendu));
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
