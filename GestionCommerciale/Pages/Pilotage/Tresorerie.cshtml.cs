using GestionCommerciale.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace GestionCommerciale.Pages.Pilotage;

/// <summary>S48 : trésorerie prévisionnelle par semaine. Le solde de départ est saisi (l'application ne connaît pas la banque).</summary>
public class TresorerieModel(TresorerieService service) : PageModel
{
    [BindProperty(SupportsGet = true)] public decimal? Solde { get; set; }
    [BindProperty(SupportsGet = true)] public int Semaines { get; set; } = 12;
    [BindProperty(SupportsGet = true)] public bool Retards { get; set; }
    [BindProperty(SupportsGet = true)] public DateTime? Semaine { get; set; }

    public PrevisionTresorerie Prevision { get; private set; } = new();

    public async Task OnGetAsync()
    {
        Semaines = Semaines is 4 or 8 or 12 or 26 ? Semaines : 12;
        Prevision = await service.PrevoirAsync(DateTime.Today, Solde ?? 0m, Semaines, Retards);
    }

    /// <summary>Flux d'une semaine (détail affiché sous le tableau).</summary>
    public IEnumerable<FluxPrevu> FluxDe(DateTime debut, bool premiere) => Prevision.Flux.Where(f =>
        f.EnRetard ? premiere && Prevision.RetardsComptes : (f.Date >= debut && f.Date < debut.AddDays(7)) || (premiere && f.Date < debut));
}
