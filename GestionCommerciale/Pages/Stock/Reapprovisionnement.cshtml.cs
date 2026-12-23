using GestionCommerciale.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace GestionCommerciale.Pages.Stock;

/// <summary>S36 : articles sous leur stock minimum, quantités proposées et création des commandes fournisseurs.</summary>
public class ReapprovisionnementModel : PageModel
{
    private readonly ReapprovisionnementService _service;
    private readonly Securite.Journal _journal;

    public ReapprovisionnementModel(ReapprovisionnementService service, Securite.Journal journal)
    {
        _service = service;
        _journal = journal;
    }

    public List<Suggestion> Suggestions { get; private set; } = new();

    [BindProperty] public List<int> Choix { get; set; } = new();
    [BindProperty] public Dictionary<int, int?> Quantites { get; set; } = new();

    public async Task OnGetAsync() => Suggestions = await _service.SuggestionsAsync();

    public async Task<IActionResult> OnPostAsync()
    {
        var choix = Choix.Distinct().ToDictionary(id => id, id => Quantites.GetValueOrDefault(id) ?? 0);
        var (commandes, erreur) = await _service.CreerCommandesAsync(choix);
        if (commandes.Count > 0)
        {
            await _journal.NoterAsync("Réapprovisionnement", $"Commandes fournisseurs créées : {string.Join(", ", commandes)}");
            TempData["Succes"] = $"{commandes.Count} commande(s) fournisseur créée(s) en brouillon : {string.Join(", ", commandes)}. Vérifiez-les puis confirmez-les.";
        }
        if (erreur != null)
        {
            ModelState.AddModelError(string.Empty, erreur);
            Suggestions = await _service.SuggestionsAsync();
            return Page();
        }
        return RedirectToPage("/Commande_Fournisseur/Index");
    }
}
