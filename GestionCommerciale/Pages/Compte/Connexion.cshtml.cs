using GestionCommerciale.Securite;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace GestionCommerciale.Pages.Compte
{
    public class ConnexionModel : PageModel
    {
        private readonly SignInManager<IdentityUser> _connexion;
        private readonly GestionComptes _comptes;
        private readonly GestionCommerciale.Securite.Journal _journal;

        public ConnexionModel(SignInManager<IdentityUser> connexion, GestionComptes comptes, GestionCommerciale.Securite.Journal journal)
        {
            _journal = journal;
            _connexion = connexion;
            _comptes = comptes;
        }

        [BindProperty] public string? Email { get; set; }
        [BindProperty] public string? MotDePasse { get; set; }
        public string? Erreur { get; set; }

        public async Task<IActionResult> OnGetAsync()
            => await _comptes.AucunCompteAsync() ? RedirectToPage("/Installation") : Page();

        public async Task<IActionResult> OnPostAsync(string? returnUrl = null)
        {
            var r = await _connexion.PasswordSignInAsync(Email?.Trim() ?? "", MotDePasse ?? "", isPersistent: false, lockoutOnFailure: true);
            var saisi = Email?.Trim() ?? "";
            await _journal.NoterAsync(r.Succeeded ? "Connexion" : "Échec de connexion", r.IsLockedOut ? "compte bloqué ou désactivé" : "", saisi);
            if (r.Succeeded)
            {
                if (Url?.IsLocalUrl(returnUrl) == true) return LocalRedirect(returnUrl!);
                // S38 / S40 : livreur, commercial terrain et client arrivent directement sur leur espace.
                var compte = await _connexion.UserManager.FindByEmailAsync(saisi);
                var roles = compte != null ? await _connexion.UserManager.GetRolesAsync(compte) : new List<string>();
                return LocalRedirect(roles.Contains(Securite.Roles.Livreur) ? "/Chauffeur"
                    : roles.Contains(Securite.Roles.Commercial) ? "/Terrain"
                    : roles.Contains(Securite.Roles.Client) ? "/Portail" : "/");
            }
            Erreur = r.IsLockedOut
                ? "Ce compte est bloqué (trop d'essais ou compte désactivé). Réessayez dans 15 minutes ou voyez l'administrateur."
                : "Adresse ou mot de passe incorrect.";
            return Page();
        }
    }
}
