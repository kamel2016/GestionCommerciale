using GestionCommerciale.Securite;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace GestionCommerciale.Pages.Compte
{
    /// <summary>S33 : demande d'un lien de nouveau mot de passe. Même réponse que l'adresse ait un compte ou non.</summary>
    public class MotDePasseOublieModel : PageModel
    {
        private readonly ReinitialisationMotDePasse _reinit;
        public MotDePasseOublieModel(ReinitialisationMotDePasse reinit) => _reinit = reinit;

        [BindProperty] public string? Email { get; set; }
        public bool Envoye { get; private set; }
        public bool Disponible => _reinit.EstDisponible;

        public void OnGet() { }

        public async Task<IActionResult> OnPostAsync(CancellationToken ct)
        {
            if (!Disponible) return Page();
            await _reinit.DemanderAsync(Email, ct);
            Envoye = true;
            return Page();
        }
    }
}
