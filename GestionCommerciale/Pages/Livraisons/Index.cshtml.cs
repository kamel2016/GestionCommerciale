using GestionCommerciale.Data;
using GestionCommerciale.Models;
using GestionCommerciale.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;

namespace GestionCommerciale.Pages.Livraisons;

/// <summary>S38 : bons à livrer et tournées.</summary>
public class IndexModel : PageModel
{
    private readonly ApplicationDbContext _db;
    private readonly TourneeService _tournees;
    public IndexModel(ApplicationDbContext db, TourneeService tournees) { _db = db; _tournees = tournees; }

    public List<BonLivraison> ALivrer { get; private set; } = new();
    public List<Tournee> Tournees { get; private set; } = new();
    public List<Livreur> Livreurs { get; private set; } = new();
    public int EnCours { get; private set; }
    public int Echecs { get; private set; }
    public bool Actives { get; private set; }

    [BindProperty] public DateTime? Date { get; set; }
    [BindProperty] public int LivreurId { get; set; }
    [BindProperty] public string? Vehicule { get; set; }
    [BindProperty] public string? Commentaire { get; set; }
    [BindProperty] public List<int> Bons { get; set; } = new();

    public async Task OnGetAsync() => await ChargerAsync();

    public async Task<IActionResult> OnPostAsync()
    {
        var (t, erreur) = await _tournees.CreerAsync(Date ?? DateTime.Today, LivreurId, Vehicule, Commentaire, Bons);
        if (t != null) { TempData["Succes"] = $"Tournée {t.Numero} créée."; return RedirectToPage("Tournee", new { id = t.Id }); }
        ModelState.AddModelError(string.Empty, erreur!);
        await ChargerAsync();
        return Page();
    }

    private async Task ChargerAsync()
    {
        Actives = await _tournees.ActivesAsync();
        ALivrer = await _tournees.BonsALivrerAsync();
        Echecs = ALivrer.Count(b => b.StatutLivraison == StatutLivraison.Echec);
        Livreurs = await _db.Livreurs.AsNoTracking().Where(l => l.EstActif).OrderBy(l => l.Nom).ToListAsync();
        var depuis = DateTime.Today.AddDays(-30);
        Tournees = await _db.Tournees.AsNoTracking().Include(t => t.Livreur).Include(t => t.Bons)
            .Where(t => t.Date >= depuis || t.Statut == StatutTournee.Planifiee || t.Statut == StatutTournee.EnCours)
            .OrderByDescending(t => t.Date).ThenByDescending(t => t.Id).Take(50).ToListAsync();
        EnCours = Tournees.Count(t => t.Statut == StatutTournee.EnCours);
    }

    public static (string Classe, string Texte) Statut(StatutTournee s) => s switch
    {
        StatutTournee.Planifiee => ("statut-attente", "En préparation"),
        StatutTournee.EnCours => ("statut-info", "En cours"),
        StatutTournee.Terminee => ("statut-ok", "Terminée"),
        _ => ("statut-annule", "Annulée")
    };
}
