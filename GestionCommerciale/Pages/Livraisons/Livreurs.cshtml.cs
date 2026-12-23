using GestionCommerciale.Data;
using GestionCommerciale.Models;
using GestionCommerciale.Services;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;

namespace GestionCommerciale.Pages.Livraisons;

/// <summary>S38 : livreurs (nom, téléphone, véhicule habituel, compte utilisateur facultatif).</summary>
public class LivreursModel : PageModel
{
    private readonly ApplicationDbContext _db;
    private readonly TourneeService _tournees;
    private readonly UserManager<IdentityUser> _users;
    public LivreursModel(ApplicationDbContext db, TourneeService tournees, UserManager<IdentityUser> users) { _db = db; _tournees = tournees; _users = users; }

    public List<Livreur> Livreurs { get; private set; } = new();
    /// <summary>Comptes qui ont le rôle Livreur (Id → e-mail).</summary>
    public Dictionary<string, string> Comptes { get; private set; } = new();

    [BindProperty] public int? Id { get; set; }
    [BindProperty] public string? Nom { get; set; }
    [BindProperty] public string? Telephone { get; set; }
    [BindProperty] public string? Vehicule { get; set; }
    [BindProperty] public string? UtilisateurId { get; set; }
    [BindProperty] public bool Actif { get; set; } = true;

    public async Task OnGetAsync() => await ChargerAsync();

    public async Task<IActionResult> OnPostAsync()
    {
        if (!string.IsNullOrEmpty(UtilisateurId) && !(await _users.GetUsersInRoleAsync(Securite.Roles.Livreur)).Any(u => u.Id == UtilisateurId))
            ModelState.AddModelError(string.Empty, "Ce compte n'a pas le rôle Livreur.");
        else if (await _tournees.EnregistrerLivreurAsync(Id, Nom, Telephone, Vehicule, UtilisateurId, Actif) is string erreur)
            ModelState.AddModelError(string.Empty, erreur);
        else
        {
            TempData["Succes"] = Id == null ? "Livreur créé." : "Livreur modifié.";
            return RedirectToPage();
        }
        await ChargerAsync();
        return Page();
    }

    private async Task ChargerAsync()
    {
        Livreurs = await _db.Livreurs.AsNoTracking().OrderByDescending(l => l.EstActif).ThenBy(l => l.Nom).ToListAsync();
        Comptes = (await _users.GetUsersInRoleAsync(Securite.Roles.Livreur)).OrderBy(u => u.Email).ToDictionary(u => u.Id, u => u.Email ?? u.UserName ?? u.Id);
    }
}
