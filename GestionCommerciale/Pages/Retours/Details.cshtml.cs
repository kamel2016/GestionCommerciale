using GestionCommerciale.Data;
using GestionCommerciale.Models;
using GestionCommerciale.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;

namespace GestionCommerciale.Pages.Retours;

public class DetailsModel(ApplicationDbContext db, RetourClientService retours) : PageModel
{
    public RetourClient Retour { get; private set; } = null!;

    public async Task<IActionResult> OnGetAsync(int id)
    {
        var r = await db.RetoursClients.AsNoTracking().Include(x => x.Client).Include(x => x.Facture).Include(x => x.Avoir).Include(x => x.Lignes)
            .AsSplitQuery().FirstOrDefaultAsync(x => x.Id == id);
        if (r == null) return NotFound();
        Retour = r;
        return Page();
    }

    public async Task<IActionResult> OnPostValiderAsync(int id)
    {
        if (!await db.RetoursClients.AnyAsync(r => r.Id == id)) return NotFound();
        var (ok, message) = await retours.ValiderAsync(id);
        TempData[ok ? "Succes" : "Erreur"] = message;
        return RedirectToPage(new { id });
    }

    public async Task<IActionResult> OnPostAnnulerAsync(int id)
    {
        var erreur = await retours.AnnulerAsync(id);
        TempData[erreur == null ? "Succes" : "Erreur"] = erreur ?? "Retour annulé.";
        return RedirectToPage(new { id });
    }
}
