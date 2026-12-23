using GestionCommerciale.Data;
using GestionCommerciale.Models;
using GestionCommerciale.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;

namespace GestionCommerciale.Pages.Stock;

/// <summary>S37 : dépôts, quantité par dépôt et transferts entre dépôts.</summary>
public class DepotsModel : PageModel
{
    private readonly ApplicationDbContext _db;
    private readonly DepotService _depots;
    public DepotsModel(ApplicationDbContext db, DepotService depots) { _db = db; _depots = depots; }

    public sealed record LigneDepot(Depot Depot, int Pieces, int Articles);
    public List<LigneDepot> Depots { get; private set; } = new();
    public List<TransfertStock> Transferts { get; private set; } = new();
    public List<(int Id, string Libelle)> Articles { get; private set; } = new();
    public bool MultiActif { get; private set; }

    [BindProperty] public int? DepotId { get; set; }
    [BindProperty] public string? Code { get; set; }
    [BindProperty] public string? Nom { get; set; }
    [BindProperty] public string? Adresse { get; set; }
    [BindProperty] public bool Actif { get; set; } = true;

    [BindProperty] public int Source { get; set; }
    [BindProperty] public int Destination { get; set; }
    [BindProperty] public List<int> ArticleIds { get; set; } = new();
    [BindProperty] public List<int?> Quantites { get; set; } = new();
    [BindProperty] public string? Commentaire { get; set; }

    public async Task OnGetAsync() => await ChargerAsync();

    public async Task<IActionResult> OnPostDepotAsync()
    {
        var erreur = await _depots.EnregistrerAsync(DepotId, Code, Nom, Adresse, Actif);
        return await FinAsync(erreur, DepotId == null ? "Dépôt créé." : "Dépôt modifié.");
    }

    public async Task<IActionResult> OnPostTransfertAsync()
    {
        var lignes = ArticleIds.Select((id, i) => new LigneTransfertSaisie(id, i < Quantites.Count ? Quantites[i] ?? 0 : 0))
            .Where(l => l.ArticleId > 0).ToList();
        var (t, erreur) = await _depots.TransfererAsync(Source, Destination, lignes, Commentaire, User.Identity?.Name);
        return await FinAsync(erreur, t == null ? "" : $"Transfert {t.Numero} enregistré.");
    }

    private async Task<IActionResult> FinAsync(string? erreur, string succes)
    {
        if (erreur == null) { TempData["Succes"] = succes; return RedirectToPage(); }
        ModelState.AddModelError(string.Empty, erreur);
        await ChargerAsync();
        return Page();
    }

    private async Task ChargerAsync()
    {
        var choix = await _depots.ChoixAsync();
        MultiActif = choix.Actif;
        var depots = await _db.Depots.AsNoTracking().OrderByDescending(d => d.EstPrincipal).ThenBy(d => d.Nom).ToListAsync();
        foreach (var d in depots)
        {
            var q = await _depots.QuantitesDepotAsync(d.Id);
            Depots.Add(new LigneDepot(d, q.Values.Where(v => v > 0).Sum(), q.Count(v => v.Value > 0)));
        }
        Transferts = await _db.TransfertsStock.AsNoTracking().Include(t => t.DepotSource).Include(t => t.DepotDestination).Include(t => t.Lignes)
            .OrderByDescending(t => t.Date).Take(20).ToListAsync();
        Articles = (await _db.Articles.AsNoTracking().Where(a => a.EstActif).OrderBy(a => a.Reference)
            .Select(a => new { a.ID, a.Reference, a.Libelle }).ToListAsync()).Select(a => (a.ID, $"{a.Reference} – {a.Libelle}")).ToList();
    }
}
