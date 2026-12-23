using GestionCommerciale.Data;
using GestionCommerciale.Enums;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;

namespace GestionCommerciale.Pages.Livraisons;

/// <summary>
/// S44 : contrôle de la préparation d'un bon de livraison avec une douchette ou l'appareil photo. Chaque article prélevé
/// est scanné ; l'écran montre ce qui manque et ce qui est en trop. Le contrôle ne change ni le stock ni le bon : une
/// préparation conforme est seulement notée au journal.
/// </summary>
public class ControleModel : PageModel
{
    public sealed record LigneControle(int ArticleId, string Reference, string Libelle, string? Emplacement, string? CodeBarre, string? CodeBarreCarton, int? PiecesParCarton, int Quantite);

    private readonly ApplicationDbContext _db;
    private readonly Securite.Journal _journal;
    public ControleModel(ApplicationDbContext db, Securite.Journal journal) { _db = db; _journal = journal; }

    public int Id { get; private set; }
    public string Numero { get; private set; } = "";
    public string Client { get; private set; } = "";
    public List<LigneControle> Lignes { get; private set; } = new();

    private async Task<bool> ChargerAsync(int id)
    {
        var bl = await _db.BonsLivraison.AsNoTracking().Include(b => b.Client).Include(b => b.Lignes).ThenInclude(l => l.Article)
            .FirstOrDefaultAsync(b => b.ID == id && b.Statut != StatutBonLivraison.Annule);
        if (bl == null) return false;
        Id = bl.ID; Numero = bl.Numero; Client = bl.Client?.Nom ?? "";
        Lignes = bl.Lignes.Where(l => l.Article != null).GroupBy(l => l.ArticleId)
            .Select(g => { var a = g.First().Article!; return new LigneControle(a.ID, a.Reference, a.Libelle, a.Emplacement, a.CodeBarre, a.CodeBarreCarton, a.PiecesParCarton, g.Sum(l => l.Quantite)); })
            .OrderBy(l => l.Emplacement ?? "~").ThenBy(l => l.Libelle).ToList();
        return true;
    }

    public async Task<IActionResult> OnGetAsync(int id) => await ChargerAsync(id) ? Page() : NotFound();

    /// <summary>Préparation conforme : notée au journal (qui, quand, quel bon).</summary>
    public async Task<IActionResult> OnPostAsync(int id)
    {
        if (!await ChargerAsync(id)) return NotFound();
        await _journal.NoterAsync("Préparation contrôlée", $"{Numero} ({Client}) : {Lignes.Count} article(s), {Lignes.Sum(l => l.Quantite)} pièce(s), conformes");
        TempData["Succes"] = $"Préparation de {Numero} notée comme contrôlée.";
        return RedirectToPage(new { id });
    }
}
