using GestionCommerciale.Data;
using GestionCommerciale.Models;
using GestionCommerciale.Helpers;
using GestionCommerciale.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;

namespace GestionCommerciale.Pages.Terrain;

/// <summary>S40 : compte d'un client (encours, factures dues, commandes) et prise de commande sur téléphone.</summary>
public class ClientModel : PageModel
{
    private readonly ApplicationDbContext _db;
    private readonly CommandeDistanceService _commandes;
    private readonly LangueInterface _lg;
    public ClientModel(ApplicationDbContext db, CommandeDistanceService commandes, LangueInterface lg) { _db = db; _commandes = commandes; _lg = lg; }

    public Client Client { get; private set; } = null!;
    /// <summary>S42 : numéro WhatsApp du client (null : pas de mobile valide ou WhatsApp désactivé).</summary>
    public string? WhatsApp { get; private set; }
    public SituationClient Situation { get; private set; } = null!;
    public List<ArticleCatalogue> Catalogue { get; private set; } = new();
    [BindProperty] public List<LigneDistance> Lignes { get; set; } = new();
    [BindProperty] public string? Commentaire { get; set; }

    public async Task<IActionResult> OnGetAsync(int id) => await ChargerAsync(id) ? Page() : NotFound();

    public async Task<IActionResult> OnPostAsync(int id)
    {
        if (!await ChargerAsync(id)) return NotFound();
        var r = await _commandes.CreerAsync(id, Lignes, Commentaire, OrigineCommande.Terrain);
        if (r.Erreur != null) { ModelState.AddModelError(string.Empty, _lg.T(r.Erreur)); return Page(); }
        TempData["Succes"] = _lg.T("Commande {0} envoyée pour {1} : {2} DT TTC.", r.Commande!.NumeroCommande, Client.Nom, FormatMontants.Dinars(r.Commande.MontantTTC))
            + (r.Avertissement != null ? " Attention : " + r.Avertissement : "");
        return RedirectToPage("Index");
    }

    /// <summary>S49 : commande envoyée par le téléphone (tout de suite, ou plus tard si elle a été prise sans réseau).</summary>
    public sealed class EnvoiHorsLigne
    {
        public string? Cle { get; set; }
        public List<LigneDistance> Lignes { get; set; } = new();
        public string? Commentaire { get; set; }
        public DateTime? SaisieLe { get; set; }
    }

    public async Task<IActionResult> OnPostHorsLigneAsync(int id, [FromBody] EnvoiHorsLigne? envoi)
    {
        var client = await Perimetre.ClientAsync(_db, User, id);
        if (client == null) return new JsonResult(new { ok = false, erreur = _lg.T("Ce client ne vous est plus attribué.") }) { StatusCode = 404 };
        if (envoi == null || string.IsNullOrWhiteSpace(envoi.Cle))
            return new JsonResult(new { ok = false, erreur = _lg.T("Clé de commande invalide.") }) { StatusCode = 400 };
        var r = await _commandes.CreerAsync(id, envoi.Lignes, envoi.Commentaire, OrigineCommande.Terrain, envoi.Cle, envoi.SaisieLe);
        if (r.Erreur != null) return new JsonResult(new { ok = false, erreur = _lg.T(r.Erreur) }) { StatusCode = 422 };
        var message = _lg.T("Commande {0} envoyée pour {1} : {2} DT TTC.", r.Commande!.NumeroCommande, client.Nom, FormatMontants.Dinars(r.Commande.MontantTTC))
            + (r.Avertissement != null ? " Attention : " + r.Avertissement : "");
        return new JsonResult(new { ok = true, numero = r.Commande.NumeroCommande, message, dejaRecue = r.DejaRecue });
    }

    private async Task<bool> ChargerAsync(int id)
    {
        var client = await Perimetre.ClientAsync(_db, User, id);
        if (client == null) return false;
        Client = client;
        var p = await _db.ParametresSociete.AsNoTracking().FirstOrDefaultAsync();
        WhatsApp = p?.WhatsAppActif == false ? null : WhatsAppService.NumeroClient(client, p?.IndicatifPays ?? "216");
        Situation = await _commandes.SituationAsync(id);
        Catalogue = await _commandes.CatalogueAsync(id);
        return true;
    }
}
