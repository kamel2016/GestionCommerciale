using GestionCommerciale.Data;
using GestionCommerciale.Models;
using GestionCommerciale.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;

namespace GestionCommerciale.Pages.Livraisons;

/// <summary>S45 : preuve de livraison d'un bon (signature, photo, remarque, position) et bon de livraison signé en PDF.</summary>
public class PreuveModel(ApplicationDbContext db) : PageModel
{
    public BonLivraison Bon { get; private set; } = null!;
    public PreuveLivraison? Preuve { get; private set; }

    private async Task<bool> ChargerAsync(int id)
    {
        var bl = await db.BonsLivraison.AsNoTracking().Include(b => b.Client).Include(b => b.Tournee).ThenInclude(t => t!.Livreur)
            .Include(b => b.Lignes).ThenInclude(l => l.Article).AsSplitQuery().FirstOrDefaultAsync(b => b.ID == id);
        if (bl == null) return false;
        Bon = bl;
        Preuve = await db.PreuvesLivraison.AsNoTracking().FirstOrDefaultAsync(p => p.BonLivraisonId == id);
        return true;
    }

    public async Task<IActionResult> OnGetAsync(int id) => await ChargerAsync(id) ? Page() : NotFound();

    /// <summary>Image de la preuve : quoi = signature ou photo.</summary>
    public async Task<IActionResult> OnGetImageAsync(int id, string quoi)
    {
        var p = await db.PreuvesLivraison.AsNoTracking().Where(x => x.BonLivraisonId == id)
            .Select(x => quoi == "signature" ? x.Signature : quoi == "photo" ? x.Photo : null).FirstOrDefaultAsync();
        if (p == null) return NotFound();
        Response.Headers.CacheControl = "private, max-age=3600";
        return File(p, quoi == "signature" ? "image/png" : "image/jpeg");
    }

    public async Task<IActionResult> OnGetPdfAsync(int id)
    {
        if (!await ChargerAsync(id)) return NotFound();
        var societe = await db.ParametresSociete.AsNoTracking().Select(p => p.RaisonSociale).FirstOrDefaultAsync() ?? "";
        return File(TourneeService.PreuveLivraisonPdf(Bon, Preuve, societe), "application/pdf", $"BL-signe-{Bon.Numero}.pdf");
    }
}
