using GestionCommerciale.Data;
using GestionCommerciale.Enums;
using GestionCommerciale.Models.Enums;
using GestionCommerciale.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;

namespace GestionCommerciale.Pages.Comptoir;

/// <summary>S64 : vente au comptoir (caisse) : scanner, panier, encaissement, ticket.</summary>
public class IndexModel(ApplicationDbContext db, ComptoirService comptoir, Securite.Journal journal) : PageModel
{
    public sealed class Envoi
    {
        public int? ClientId { get; set; }
        public List<LigneComptoir> Lignes { get; set; } = new();
    }

    [BindProperty] public int? ClientId { get; set; }
    [BindProperty] public List<int> ArticleIds { get; set; } = new();
    [BindProperty] public List<int> Quantites { get; set; } = new();
    [BindProperty] public ModeReglement Mode { get; set; } = ModeReglement.Especes;
    [BindProperty] public decimal? EspecesRecues { get; set; }
    [BindProperty] public string? Reference { get; set; }
    [BindProperty] public string? Banque { get; set; }
    [BindProperty] public bool ConfirmeEspeces { get; set; }

    public List<(int Id, string Nom)> Clients { get; private set; } = new();
    public VentesDuJour DuJour { get; private set; } = new(0, 0, 0, 0, 0);
    public string? Erreur { get; private set; }
    public bool DemanderConfirmation { get; private set; }
    /// <summary>Panier renvoyé à la page après une erreur (JSON pour le script).</summary>
    public string PanierJson { get; private set; } = "[]";
    public Models.Facture? Vente { get; private set; }

    public async Task OnGetAsync(int? vente)
    {
        if (vente != null) Vente = await db.Factures.AsNoTracking().FirstOrDefaultAsync(f => f.Id == vente && f.VenteComptoir);
        await ChargerAsync();
    }

    /// <summary>Calcul du panier en direct (prix, remises, TVA, timbre), sans rien enregistrer.</summary>
    public async Task<IActionResult> OnPostCalculerAsync([FromBody] Envoi? envoi)
        => new JsonResult(await comptoir.CalculerAsync(envoi?.ClientId, envoi?.Lignes ?? new()));

    public async Task<IActionResult> OnPostAsync()
    {
        var lignes = ArticleIds.Zip(Quantites, (a, q) => new LigneComptoir(a, q)).ToList();
        var r = await comptoir.VendreAsync(ClientId, lignes, Mode, Mode == ModeReglement.Especes ? EspecesRecues : null, Reference, Banque, ConfirmeEspeces);
        if (r.Facture == null)
        {
            Erreur = r.Erreur; DemanderConfirmation = r.ConfirmationEspeces;
            PanierJson = System.Text.Json.JsonSerializer.Serialize(lignes.Select(l => new { id = l.ArticleId, q = l.Quantite }));
            await ChargerAsync();
            return Page();
        }
        await journal.NoterAsync("Vente au comptoir", $"{r.Facture.Numero} : {r.Facture.TotalTtc:0.000} DT ({Mode})");
        if (r.Avertissement != null) TempData["Avertissement"] = r.Avertissement;
        return RedirectToPage(new { vente = r.Facture.Id });
    }

    private async Task ChargerAsync()
    {
        var comptoirId = await db.ParametresSociete.AsNoTracking().Select(p => p.ClientComptoirId).FirstOrDefaultAsync();
        Clients = (await db.Clients.AsNoTracking().Where(c => c.EstActif && c.ModeFacturation == ModeFacturation.Passager && c.Id != comptoirId)
            .OrderBy(c => c.Nom).Select(c => new { c.Id, c.Nom, c.MatriculeFiscale }).Take(500).ToListAsync())
            .Select(c => (c.Id, c.Nom + (c.MatriculeFiscale != null ? " · " + c.MatriculeFiscale : ""))).ToList();
        DuJour = await comptoir.DuJourAsync(DateTime.Today);
    }
}
