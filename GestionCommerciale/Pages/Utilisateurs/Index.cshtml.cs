using GestionCommerciale.Securite;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;

namespace GestionCommerciale.Pages.Utilisateurs
{
    public class IndexModel : PageModel
    {
        private readonly UserManager<IdentityUser> _users;
        private readonly GestionComptes _comptes;

        public IndexModel(UserManager<IdentityUser> users, GestionComptes comptes)
        {
            _users = users;
            _comptes = comptes;
        }

        public record Ligne(string Id, string Email, string Role, bool Desactive);

        public List<Ligne> Utilisateurs { get; set; } = new();
        [TempData] public string? Message { get; set; }
        [TempData] public string? Erreur { get; set; }

        public async Task OnGetAsync()
        {
            foreach (var u in await _users.Users.OrderBy(u => u.Email).ToListAsync())
                Utilisateurs.Add(new Ligne(u.Id, u.Email ?? "", (await _users.GetRolesAsync(u)).FirstOrDefault() ?? "", GestionComptes.EstDesactive(u)));
        }

        public async Task<IActionResult> OnPostCreerAsync(string? email, string? motDePasse, string? role)
            => Resultat(await _comptes.CreerAsync(email ?? "", motDePasse ?? "", role ?? ""), "Compte créé.");

        public async Task<IActionResult> OnPostRoleAsync(string id, string role)
            => Resultat(await _comptes.ChangerRoleAsync(id, role), "Rôle modifié.");

        public async Task<IActionResult> OnPostDesactiverAsync(string id)
            => Resultat(await _comptes.DesactiverAsync(id), "Compte désactivé.");

        public async Task<IActionResult> OnPostReactiverAsync(string id)
            => Resultat(await _comptes.ReactiverAsync(id), "Compte réactivé.");

        public async Task<IActionResult> OnPostMotDePasseAsync(string id, string? motDePasse)
            => Resultat(await _comptes.ChangerMotDePasseAsync(id, motDePasse ?? ""), "Mot de passe changé.");

        private IActionResult Resultat(List<string> erreurs, string succes)
        {
            if (erreurs.Count == 0) Message = succes;
            else Erreur = string.Join(" ", erreurs);
            return RedirectToPage();
        }
    }
}
