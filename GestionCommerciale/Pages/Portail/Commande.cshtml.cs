using GestionCommerciale.Data;
using GestionCommerciale.Helpers;
using GestionCommerciale.Models;
using GestionCommerciale.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace GestionCommerciale.Pages.Portail;

/// <summary>S40 : commande en ligne du client revendeur, à ses prix. Elle arrive « En attente » au bureau.</summary>
public class CommandeModel : PageModel
{
    private readonly ApplicationDbContext _db;
    private readonly CommandeDistanceService _commandes;
    public CommandeModel(ApplicationDbContext db, CommandeDistanceService commandes) { _db = db; _commandes = commandes; }

    public Client? Client { get; private set; }
    public string? Fermeture { get; private set; }
    public List<ArticleCatalogue> Catalogue { get; private set; } = new();
    [BindProperty] public List<LigneDistance> Lignes { get; set; } = new();
    [BindProperty] public string? Commentaire { get; set; }

    public async Task OnGetAsync() => await ChargerAsync();

    public async Task<IActionResult> OnPostAsync()
    {
        if (!await ChargerAsync()) return Page();
        var r = await _commandes.CreerAsync(Client!.Id, Lignes, Commentaire, OrigineCommande.Portail);
        if (r.Erreur != null) { ModelState.AddModelError(string.Empty, r.Erreur); return Page(); }
        TempData["Succes"] = $"Commande {r.Commande!.NumeroCommande} envoyée ({FormatMontants.Dinars(r.Commande.MontantTTC)} DT TTC). Nous vous confirmerons la livraison.";
        return RedirectToPage("Index");
    }

    private async Task<bool> ChargerAsync()
    {
        (Client, Fermeture) = await CompteClient.ChargerAsync(_db, User);
        if (Client == null) return false;
        Catalogue = await _commandes.CatalogueAsync(Client.Id);
        return true;
    }
}
