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
    private readonly LangueInterface _lg;
    public CommandeModel(ApplicationDbContext db, CommandeDistanceService commandes, LangueInterface lg) { _db = db; _commandes = commandes; _lg = lg; }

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
        if (r.Erreur != null) { ModelState.AddModelError(string.Empty, _lg.T(r.Erreur)); return Page(); }
        TempData["Succes"] = _lg.T("Commande {0} envoyée ({1} DT TTC). Nous vous confirmerons la livraison.", r.Commande!.NumeroCommande, FormatMontants.Dinars(r.Commande.MontantTTC));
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
