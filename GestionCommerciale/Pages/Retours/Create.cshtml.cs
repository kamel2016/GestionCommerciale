using GestionCommerciale.Data;
using GestionCommerciale.Enums;
using GestionCommerciale.Models;
using GestionCommerciale.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;

namespace GestionCommerciale.Pages.Retours;

/// <summary>S46 : saisie d'un retour sur une facture validée : quantité rendue, motif et destination par ligne.</summary>
public class CreateModel(ApplicationDbContext db, RetourClientService retours) : PageModel
{
    public sealed class LigneSaisie
    {
        public int LigneFactureId { get; set; }
        public int Quantite { get; set; }
        public MotifRetour Motif { get; set; }
        public DestinationRetour Destination { get; set; }
    }

    public Facture Facture { get; private set; } = null!;
    public List<LigneRetournable> Retournables { get; private set; } = new();
    [BindProperty] public List<LigneSaisie> Lignes { get; set; } = new();
    [BindProperty] public string? Commentaire { get; set; }
    [BindProperty] public bool ValiderTout { get; set; }
    public string? Erreur { get; private set; }

    private async Task<bool> ChargerAsync(int factureId)
    {
        var f = await db.Factures.AsNoTracking().Include(x => x.Client).FirstOrDefaultAsync(x => x.Id == factureId);
        if (f == null) return false;
        Facture = f;
        Retournables = await retours.LignesRetournablesAsync(factureId);
        return true;
    }

    public async Task<IActionResult> OnGetAsync(int factureId)
    {
        if (!await ChargerAsync(factureId)) return NotFound();
        if (Facture.Statut != StatutFacture.Validee) { TempData["Erreur"] = "Un retour ne peut porter que sur une facture validée."; return RedirectToPage("/Factures/Details", new { id = factureId }); }
        Lignes = Retournables.Select(r => new LigneSaisie { LigneFactureId = r.LigneFactureId }).ToList();
        return Page();
    }

    public async Task<IActionResult> OnPostAsync(int factureId)
    {
        if (!await ChargerAsync(factureId)) return NotFound();
        var connues = Retournables.Select(r => r.LigneFactureId).ToHashSet();
        Lignes = Lignes.Where(l => connues.Contains(l.LigneFactureId)).ToList();
        var (retour, erreur) = await retours.CreerAsync(factureId, Commentaire,
            Lignes.Select(l => new SaisieLigneRetour(l.LigneFactureId, l.Quantite, l.Motif, l.Destination)).ToList(), User.Identity?.Name ?? "");
        if (retour == null)
        {
            Erreur = erreur;
            foreach (var r in Retournables.Where(r => Lignes.All(l => l.LigneFactureId != r.LigneFactureId)))
                Lignes.Add(new LigneSaisie { LigneFactureId = r.LigneFactureId });
            return Page();
        }
        if (ValiderTout)
        {
            var (ok, message) = await retours.ValiderAsync(retour.Id);
            TempData[ok ? "Succes" : "Erreur"] = message;
        }
        else TempData["Succes"] = "Retour enregistré en brouillon.";
        return RedirectToPage("Details", new { id = retour.Id });
    }
}
