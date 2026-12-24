using GestionCommerciale.Data;
using GestionCommerciale.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace GestionCommerciale.Pages.Terrain;

/// <summary>S63 : visites du commercial sur téléphone (du jour, à planifier, derniers comptes rendus).</summary>
public class VisitesModel(ApplicationDbContext db, VisiteService visites, LangueInterface lg) : PageModel
{
    public bool SansFiche { get; private set; }
    public string? NomCommercial { get; private set; }
    public List<VisiteVue> DuJour { get; private set; } = [];
    public List<VisiteVue> AVenir { get; private set; } = [];
    public List<ClientAVisiter> AVisiter { get; private set; } = [];
    public List<VisiteVue> Recentes { get; private set; } = [];
    public int Jours { get; private set; }

    public async Task OnGetAsync()
    {
        var (commercial, _) = await Perimetre.CommercialAsync(db, User);
        if (commercial == null) { SansFiche = true; return; }
        NomCommercial = commercial.Nom;
        var j = DateTime.Today;
        var prevues = await visites.PrevuesAsync(commercial.Id, j.AddDays(7));
        DuJour = prevues.Where(v => v.DatePrevue <= j).ToList();
        AVenir = prevues.Where(v => v.DatePrevue > j).ToList();
        Jours = await visites.JoursSansVisiteAsync();
        AVisiter = await visites.AVisiterAsync(commercial.Id, j, Jours);
        Recentes = await visites.FaitesAsync(commercial.Id, null, j.AddDays(-7), 15);
    }

    public async Task<IActionResult> OnPostPlanifierAsync(int clientId, DateTime? date)
    {
        var (commercial, _) = await Perimetre.CommercialAsync(db, User);
        var client = await Perimetre.ClientAsync(db, User, clientId);
        if (commercial == null || client == null || client.CommercialId != commercial.Id) return NotFound();
        var e = date == null ? "Choisissez la date de la visite." : await visites.PlanifierAsync(commercial.Id, clientId, date.Value, User.Identity?.Name, DateTime.Today);
        if (e != null) TempData["Erreur"] = lg.T(e);
        else TempData["Succes"] = lg.T("Visite prévue chez {0} le {1}.", client.Nom, date!.Value.ToString("dd/MM/yyyy"));
        return RedirectToPage();
    }

    public async Task<IActionResult> OnPostAnnulerAsync(int id)
    {
        var (commercial, _) = await Perimetre.CommercialAsync(db, User);
        if (commercial == null) return NotFound();
        var e = await visites.AnnulerAsync(id, commercial.Id);
        if (e != null) TempData["Erreur"] = lg.T(e); else TempData["Succes"] = lg.T("Visite annulée.");
        return RedirectToPage();
    }
}
