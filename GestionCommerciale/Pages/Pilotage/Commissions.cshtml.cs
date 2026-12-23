using GestionCommerciale.Data;
using GestionCommerciale.Models;
using GestionCommerciale.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;

namespace GestionCommerciale.Pages.Pilotage;

/// <summary>S39 : commerciaux et commissions de la période.</summary>
public class CommissionsModel : PageModel
{
    private readonly ApplicationDbContext _db;
    private readonly PilotageService _pilotage;
    private readonly Securite.Journal _journal;
    public CommissionsModel(ApplicationDbContext db, PilotageService pilotage, Securite.Journal journal) { _db = db; _pilotage = pilotage; _journal = journal; }

    [BindProperty(SupportsGet = true)] public DateTime? Du { get; set; }
    [BindProperty(SupportsGet = true)] public DateTime? Au { get; set; }
    public List<LigneCommission> Lignes { get; private set; } = new();
    public List<Commercial> Commerciaux { get; private set; } = new();
    public Dictionary<int, int> NbClients { get; private set; } = new();
    public bool SurEncaisse { get; private set; }

    [BindProperty] public int? Id { get; set; }
    [BindProperty] public string? Nom { get; set; }
    [BindProperty] public string? Telephone { get; set; }
    [BindProperty] public decimal? Taux { get; set; }
    [BindProperty] public string? UtilisateurId { get; set; }
    [BindProperty] public bool Actif { get; set; } = true;

    public async Task OnGetAsync() => await ChargerAsync();

    public async Task<IActionResult> OnPostAsync()
    {
        var erreur = await _pilotage.EnregistrerCommercialAsync(Id, Nom, Telephone, Taux, UtilisateurId, Actif);
        if (erreur == null)
        {
            await _journal.NoterAsync("Commercial", $"{(Id == null ? "Création" : "Modification")} : {Nom?.Trim()} ({Taux ?? 0} %)");
            TempData["Succes"] = Id == null ? "Commercial créé." : "Commercial modifié.";
            return RedirectToPage();
        }
        ModelState.AddModelError(string.Empty, erreur);
        await ChargerAsync();
        return Page();
    }

    private async Task ChargerAsync()
    {
        Du ??= new DateTime(DateTime.Today.Year, DateTime.Today.Month, 1);
        Au ??= DateTime.Today;
        if (Du > Au) (Du, Au) = (Au, Du);
        SurEncaisse = await _db.ParametresSociete.AsNoTracking().Select(p => p.CommissionSurEncaisse).FirstOrDefaultAsync();
        Lignes = await _pilotage.CommissionsAsync(Du.Value, Au.Value);
        Commerciaux = await _db.Commerciaux.AsNoTracking().OrderByDescending(c => c.EstActif).ThenBy(c => c.Nom).ToListAsync();
        NbClients = await _db.Clients.AsNoTracking().Where(c => c.CommercialId != null).GroupBy(c => c.CommercialId!.Value)
            .Select(g => new { g.Key, N = g.Count() }).ToDictionaryAsync(x => x.Key, x => x.N);
    }
}
