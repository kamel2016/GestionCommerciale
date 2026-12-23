using GestionCommerciale.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace GestionCommerciale.Pages.Pilotage;

/// <summary>S39 : marges par article, client, catégorie ou commercial sur une période.</summary>
public class MargesModel : PageModel
{
    private readonly PilotageService _pilotage;
    public MargesModel(PilotageService pilotage) => _pilotage = pilotage;

    [BindProperty(SupportsGet = true)] public DateTime? Du { get; set; }
    [BindProperty(SupportsGet = true)] public DateTime? Au { get; set; }
    [BindProperty(SupportsGet = true)] public AxeMarge Axe { get; set; } = AxeMarge.Article;
    public List<LigneMarge> Lignes { get; private set; } = new();
    public string? Erreur { get; private set; }

    private bool Periode()
    {
        Du ??= new DateTime(DateTime.Today.Year, DateTime.Today.Month, 1);
        Au ??= DateTime.Today;
        if (Du > Au) { Erreur = "La date de début est après la date de fin."; return false; }
        return true;
    }

    public async Task OnGetAsync()
    {
        if (Periode()) Lignes = await _pilotage.MargesAsync(Du!.Value, Au!.Value, Axe);
    }

    public async Task<IActionResult> OnGetExcelAsync()
    {
        if (!Periode()) return BadRequest();
        Lignes = await _pilotage.MargesAsync(Du!.Value, Au!.Value, Axe);
        var lignes = Lignes.Select(l => new object?[] { l.Libelle, l.Detail, l.Quantite, l.ChiffreAffaires, l.Cout, l.Marge, l.Taux, l.CoutEstime ? "estimé" : "" }).ToList();
        var tableau = new TableauRapport("Marges", new[] { Libelle(Axe), "Référence", "Quantité", "CA HT net", "Coût", "Marge", "Taux %", "Coût" }, lignes,
            new object?[] { "TOTAL", null, null, Lignes.Sum(l => l.ChiffreAffaires), Lignes.Sum(l => l.Cout), Lignes.Sum(l => l.Marge), null, null });
        return File(RapportService.Excel(new Rapport("Marges", "", new() { tableau })),
            "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", $"Marges-{Du:yyyy-MM-dd}-{Au:yyyy-MM-dd}.xlsx");
    }

    public static string Libelle(AxeMarge axe) => axe switch
    {
        AxeMarge.Client => "Client", AxeMarge.Categorie => "Catégorie", AxeMarge.Commercial => "Commercial", _ => "Article"
    };
}
