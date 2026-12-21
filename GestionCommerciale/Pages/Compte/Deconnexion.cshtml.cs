using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace GestionCommerciale.Pages.Compte
{
    public class DeconnexionModel : PageModel
    {
        private readonly SignInManager<IdentityUser> _connexion;
        public DeconnexionModel(SignInManager<IdentityUser> connexion) => _connexion = connexion;

        public IActionResult OnGet() => RedirectToPage("/Index");

        public async Task<IActionResult> OnPostAsync()
        {
            await _connexion.SignOutAsync();
            return RedirectToPage("Connexion");
        }
    }
}
