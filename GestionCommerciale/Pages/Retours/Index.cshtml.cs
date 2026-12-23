using GestionCommerciale.Data;
using GestionCommerciale.Models;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;

namespace GestionCommerciale.Pages.Retours;

/// <summary>S46 : liste des retours clients et ce qu'ils représentent sur la période (remis en stock, au rebut, par motif).</summary>
public class IndexModel(ApplicationDbContext db) : PageModel
{
    public sealed record ParMotif(MotifRetour Motif, int Pieces, decimal Valeur);

    [BindProperty(SupportsGet = true)] public DateTime? Du { get; set; }
    [BindProperty(SupportsGet = true)] public DateTime? Au { get; set; }
    public List<RetourClient> Retours { get; private set; } = new();
    public decimal ValeurStock { get; private set; }
    public decimal ValeurRebut { get; private set; }
    public List<ParMotif> Motifs { get; private set; } = new();

    public async Task OnGetAsync()
    {
        Du ??= new DateTime(DateTime.Today.Year, DateTime.Today.Month, 1);
        Au ??= DateTime.Today;
        var debut = Du.Value.Date;
        var fin = Au.Value.Date.AddDays(1);
        Retours = await db.RetoursClients.AsNoTracking().Include(r => r.Client).Include(r => r.Facture).Include(r => r.Avoir).Include(r => r.Lignes)
            .Where(r => r.Statut == StatutRetour.Brouillon || (r.Date >= debut && r.Date < fin))
            .OrderByDescending(r => r.Statut == StatutRetour.Brouillon).ThenByDescending(r => r.Date).ThenByDescending(r => r.Id).Take(300).AsSplitQuery().ToListAsync();
        var lignes = Retours.Where(r => r.Statut == StatutRetour.Valide).SelectMany(r => r.Lignes).ToList();
        ValeurStock = lignes.Where(l => l.Destination == DestinationRetour.RemiseEnStock).Sum(l => l.ValeurHt);
        ValeurRebut = lignes.Where(l => l.Destination == DestinationRetour.Rebut).Sum(l => l.ValeurHt);
        Motifs = lignes.GroupBy(l => l.Motif).Select(g => new ParMotif(g.Key, g.Sum(l => l.Quantite), g.Sum(l => l.ValeurHt))).OrderByDescending(m => m.Valeur).ToList();
    }
}
