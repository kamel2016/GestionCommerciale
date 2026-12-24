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
    private readonly VisiteService? _visites;
    public ClientModel(ApplicationDbContext db, CommandeDistanceService commandes, LangueInterface lg, VisiteService? visites = null) { _db = db; _commandes = commandes; _lg = lg; _visites = visites; }

    /// <summary>S63 : le commercial connecté (null pour l'administration), ses dernières visites chez ce client et la visite prévue.</summary>
    public int? CommercialId { get; private set; }
    public List<VisiteVue> Visites { get; private set; } = new();
    public VisiteVue? VisitePrevue { get; private set; }
    [BindProperty] public ResultatVisite? Resultat { get; set; }
    [BindProperty] public string? CompteRendu { get; set; }
    [BindProperty] public DateTime? Prochaine { get; set; }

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
        await VisiteCommandeAsync(id, r);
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
        await VisiteCommandeAsync(id, r);
        var message = _lg.T("Commande {0} envoyée pour {1} : {2} DT TTC.", r.Commande!.NumeroCommande, client.Nom, FormatMontants.Dinars(r.Commande.MontantTTC))
            + (r.Avertissement != null ? " Attention : " + r.Avertissement : "");
        return new JsonResult(new { ok = true, numero = r.Commande.NumeroCommande, message, dejaRecue = r.DejaRecue });
    }

    /// <summary>S63 : une commande du commercial vaut visite faite (« Commande prise »).</summary>
    private async Task VisiteCommandeAsync(int clientId, ResultatDistance r)
    {
        if (_visites == null || r.DejaRecue || r.Commande == null) return;
        var (commercial, _) = await Perimetre.CommercialAsync(_db, User);
        if (commercial != null) await _visites.CommandePriseAsync(commercial.Id, clientId, r.Commande.Id, User.Identity?.Name, DateTime.Now);
    }

    public async Task<IActionResult> OnPostVisiteAsync(int id)
    {
        if (!await ChargerAsync(id)) return NotFound();
        if (_visites == null || CommercialId == null) return NotFound();
        var e = await _visites.NoterAsync(CommercialId.Value, id, Resultat, CompteRendu, Prochaine, User.Identity?.Name, DateTime.Now);
        if (e != null) { TempData["ErreurVisite"] = _lg.T(e); return Redirect($"/Terrain/Client/{id}#visite"); }
        TempData["Succes"] = _lg.T("Visite chez {0} enregistrée.", Client.Nom) + (Prochaine != null ? " " + _lg.T("Prochaine visite le {0}.", Prochaine.Value.ToString("dd/MM/yyyy")) : "");
        return RedirectToPage("Visites");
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
        if (_visites != null)
        {
            var (commercial, _) = await Perimetre.CommercialAsync(_db, User);
            CommercialId = commercial?.Id;
            Visites = await _visites.FaitesAsync(null, id, DateTime.Today.AddYears(-1), 3);
            if (CommercialId != null) VisitePrevue = (await _visites.PrevuesAsync(CommercialId, DateTime.Today.AddDays(60))).FirstOrDefault(v => v.ClientId == id);
        }
        return true;
    }
}
