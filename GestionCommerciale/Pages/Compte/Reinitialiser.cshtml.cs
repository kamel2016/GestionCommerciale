using GestionCommerciale.Securite;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace GestionCommerciale.Pages.Compte
{
    /// <summary>S33 : choix du nouveau mot de passe depuis le lien reçu par e-mail.</summary>
    public class ReinitialiserModel : PageModel
    {
        private readonly ReinitialisationMotDePasse _reinit;
        public ReinitialiserModel(ReinitialisationMotDePasse reinit) => _reinit = reinit;

        [BindProperty(SupportsGet = true)] public string? Email { get; set; }
        [BindProperty(SupportsGet = true)] public string? Jeton { get; set; }
        [BindProperty] public string? MotDePasse { get; set; }
        [BindProperty] public string? Confirmation { get; set; }
        public string? Erreur { get; private set; }
        public bool Fait { get; private set; }

        public void OnGet() { }

        public async Task<IActionResult> OnPostAsync()
        {
            if (MotDePasse != Confirmation) { Erreur = "Les deux mots de passe saisis sont différents."; return Page(); }
            Erreur = await _reinit.ReinitialiserAsync(Email, Jeton, MotDePasse);
            Fait = Erreur == null;
            return Page();
        }
    }
}
