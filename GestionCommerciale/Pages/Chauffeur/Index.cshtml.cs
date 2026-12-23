using GestionCommerciale.Data;
using GestionCommerciale.Models;
using GestionCommerciale.Models.Enums;
using GestionCommerciale.Services;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;

namespace GestionCommerciale.Pages.Chauffeur;

/// <summary>
/// S38 : page du livreur, pensée pour le téléphone. Un compte Livreur ne voit que SES tournées en préparation ou en cours ;
/// l'administrateur et le stock voient toutes les tournées en cours.
/// </summary>
public class IndexModel : PageModel
{
    private readonly ApplicationDbContext _db;
    private readonly TourneeService _tournees;
    private readonly UserManager<IdentityUser> _users;
    public IndexModel(ApplicationDbContext db, TourneeService tournees, UserManager<IdentityUser> users) { _db = db; _tournees = tournees; _users = users; }

    public List<Tournee> Tournees { get; private set; } = new();
    public bool CompteLivreur { get; private set; }
    public bool SansFiche { get; private set; }

    private bool EstLivreurSeulement => User.IsInRole(Securite.Roles.Livreur) && !User.IsInRole(Securite.Roles.Admin) && !User.IsInRole(Securite.Roles.Stock);

    public async Task OnGetAsync()
    {
        CompteLivreur = EstLivreurSeulement;
        var q = _db.Tournees.AsNoTracking().Include(t => t.Livreur)
            .Include(t => t.Bons).ThenInclude(b => b.Client)
            .Include(t => t.Bons).ThenInclude(b => b.Lignes).ThenInclude(l => l.Article)
            .Where(t => t.Statut == StatutTournee.Planifiee || t.Statut == StatutTournee.EnCours);
        if (CompteLivreur)
        {
            var id = _users.GetUserId(User);
            SansFiche = !await _db.Livreurs.AnyAsync(l => l.UtilisateurId == id);
            q = q.Where(t => t.Livreur.UtilisateurId == id);
        }
        else q = q.Where(t => t.Statut == StatutTournee.EnCours || t.Date <= DateTime.Today);
        Tournees = await q.AsSplitQuery().OrderBy(t => t.Date).ThenBy(t => t.Id).ToListAsync();
    }

    public async Task<IActionResult> OnPostResultatAsync(int bon, bool livree, string? receptionnaire, string? motif, decimal? montant, ModeReglement? mode)
    {
        var erreur = await _tournees.NoterLivraisonAsync(new SaisieLivraison(bon, livree, receptionnaire, motif, montant, mode),
            EstLivreurSeulement ? _users.GetUserId(User) ?? "" : null);
        if (erreur == null) TempData["Succes"] = livree ? "Livraison notée." : "Non-livraison notée.";
        else TempData["Erreur"] = erreur;
        return RedirectToPage();
    }
}
