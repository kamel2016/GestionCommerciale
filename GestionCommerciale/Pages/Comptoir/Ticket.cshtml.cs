using GestionCommerciale.Data;
using GestionCommerciale.Models;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;

namespace GestionCommerciale.Pages.Comptoir;

/// <summary>S64 : ticket de caisse 80 mm d'une vente au comptoir (réimprimable).</summary>
public class TicketModel(ApplicationDbContext db) : PageModel
{
    public Facture Facture { get; private set; } = null!;
    public ParametresSociete? Societe { get; private set; }
    public List<Reglement> Reglements { get; private set; } = new();
    public bool Imprimer { get; private set; }

    public async Task<IActionResult> OnGetAsync(int id, bool imprimer = false)
    {
        var f = await db.Factures.AsNoTracking().Include(x => x.Client).Include(x => x.Lignes)
            .FirstOrDefaultAsync(x => x.Id == id && x.VenteComptoir && x.Statut == Enums.StatutFacture.Validee);
        if (f == null) return NotFound();
        Facture = f;
        Societe = await db.ParametresSociete.AsNoTracking().FirstOrDefaultAsync();
        Reglements = await db.Reglements.AsNoTracking().Where(r => r.FactureId == id && !r.Annule).ToListAsync();
        Imprimer = imprimer;
        return Page();
    }
}
