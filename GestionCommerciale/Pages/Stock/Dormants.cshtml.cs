using GestionCommerciale.Data;
using GestionCommerciale.Services;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;

namespace GestionCommerciale.Pages.Stock;

/// <summary>S39 : articles en stock sans vente depuis le nombre de jours réglé (argent immobilisé).</summary>
public class DormantsModel : PageModel
{
    private readonly ApplicationDbContext _db;
    private readonly PilotageService _pilotage;
    public DormantsModel(ApplicationDbContext db, PilotageService pilotage) { _db = db; _pilotage = pilotage; }

    public List<ProduitDormant> Produits { get; private set; } = new();
    public int Jours { get; private set; }

    public async Task OnGetAsync()
    {
        Jours = await _db.ParametresSociete.AsNoTracking().Select(p => (int?)p.JoursProduitDormant).FirstOrDefaultAsync() ?? 90;
        Produits = await _pilotage.DormantsAsync(DateTime.Today);
    }
}
