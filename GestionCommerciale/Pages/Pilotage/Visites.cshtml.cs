using GestionCommerciale.Data;
using GestionCommerciale.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;

namespace GestionCommerciale.Pages.Pilotage;

/// <summary>S63 : suivi des visites des commerciaux (bureau) : chiffres du mois, visites prévues, comptes rendus, clients à revoir.</summary>
public class VisitesModel(ApplicationDbContext db, VisiteService visites, Securite.Journal journal) : PageModel
{
    [BindProperty(SupportsGet = true)] public int? Commercial { get; set; }
    public DateTime Debut { get; private set; }
    public List<StatsCommercial> Stats { get; private set; } = [];
    public List<VisiteVue> Prevues { get; private set; } = [];
    public List<VisiteVue> Faites { get; private set; } = [];
    public List<ClientAVisiter> AVisiter { get; private set; } = [];
    public List<(int Id, string Nom)> Commerciaux { get; private set; } = [];
    public int Jours { get; private set; }

    public async Task OnGetAsync()
    {
        var j = DateTime.Today;
        Debut = new DateTime(j.Year, j.Month, 1);
        Commerciaux = (await db.Commerciaux.AsNoTracking().Where(c => c.EstActif).OrderBy(c => c.Nom).Select(c => new { c.Id, c.Nom }).ToListAsync())
            .Select(c => (c.Id, c.Nom)).ToList();
        Stats = await visites.StatsAsync(Debut, j, j);
        Prevues = await visites.PrevuesAsync(Commercial, j.AddDays(14));
        Faites = await visites.FaitesAsync(Commercial, null, j.AddDays(-30), 60);
        Jours = await visites.JoursSansVisiteAsync();
        AVisiter = await visites.AVisiterAsync(Commercial, j, Jours);
    }

    public async Task<IActionResult> OnPostPlanifierAsync(int clientId, DateTime? date)
    {
        var commercialId = await db.Clients.Where(c => c.Id == clientId).Select(c => c.CommercialId).FirstOrDefaultAsync();
        var e = commercialId == null ? "Ce client n'a pas de commercial attribué."
              : date == null ? "Choisissez la date de la visite."
              : await visites.PlanifierAsync(commercialId.Value, clientId, date.Value, User.Identity?.Name, DateTime.Today);
        if (e != null) TempData["Erreur"] = e;
        else
        {
            await journal.NoterAsync("Visite prévue", $"Client {clientId} le {date:dd/MM/yyyy}");
            TempData["Succes"] = $"Visite prévue le {date:dd/MM/yyyy}.";
        }
        return RedirectToPage(new { Commercial });
    }

    public async Task<IActionResult> OnPostAnnulerAsync(int id)
    {
        var e = await visites.AnnulerAsync(id, null);
        if (e != null) TempData["Erreur"] = e; else TempData["Succes"] = "Visite annulée.";
        return RedirectToPage(new { Commercial });
    }
}
