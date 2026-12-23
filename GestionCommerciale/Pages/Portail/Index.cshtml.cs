using GestionCommerciale.Data;
using GestionCommerciale.Models;
using GestionCommerciale.Services;
using GestionCommerciale.Services.Interface;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;

namespace GestionCommerciale.Pages.Portail;

/// <summary>S40 : espace du client revendeur : son solde, ses factures (PDF), ses commandes. Ne voit QUE son propre compte.</summary>
public class IndexModel : PageModel
{
    private readonly ApplicationDbContext _db;
    private readonly CommandeDistanceService _commandes;
    private readonly IFacturePdfService _pdf;
    public IndexModel(ApplicationDbContext db, CommandeDistanceService commandes, IFacturePdfService pdf) { _db = db; _commandes = commandes; _pdf = pdf; }

    public Client? Client { get; private set; }
    public SituationClient? Situation { get; private set; }
    public List<Facture> Payees { get; private set; } = new();
    public string? Fermeture { get; private set; }
    public string Societe { get; private set; } = "";
    public string? TelephoneSociete { get; private set; }

    public async Task OnGetAsync()
    {
        var (client, fermeture) = await CompteClient.ChargerAsync(_db, User);
        Fermeture = fermeture; Client = client;
        var p = await _db.ParametresSociete.AsNoTracking().FirstOrDefaultAsync();
        Societe = p?.RaisonSociale ?? ""; TelephoneSociete = p?.Telephone;
        if (client == null) return;
        Situation = await _commandes.SituationAsync(client.Id);
        Payees = Situation.Factures.Where(f => SituationClient.Reste(f) == 0).Take(20).ToList();
    }

    /// <summary>PDF d'une facture validée du client connecté (sinon 404 : rien n'est révélé des autres clients).</summary>
    public async Task<IActionResult> OnGetFactureAsync(int id)
    {
        var (client, _) = await CompteClient.ChargerAsync(_db, User);
        if (client == null || !await _db.Factures.AnyAsync(f => f.Id == id && f.ClientId == client.Id && f.Statut != Enums.StatutFacture.Brouillon))
            return NotFound();
        return File(await _pdf.GenererAsync(id), "application/pdf");
    }
}

/// <summary>S40 : client relié au compte connecté (Clients.UtilisateurPortailId), si le portail est ouvert.</summary>
public static class CompteClient
{
    public static async Task<(Client? Client, string? Fermeture)> ChargerAsync(ApplicationDbContext db, System.Security.Claims.ClaimsPrincipal user)
    {
        if (!await db.ParametresSociete.AsNoTracking().AnyAsync(p => p.PortailClientsActif))
            return (null, "L'espace client n'est pas ouvert pour le moment.");
        var id = user.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value;
        var client = id == null ? null : await db.Clients.AsNoTracking().FirstOrDefaultAsync(c => c.UtilisateurPortailId == id);
        if (client == null) return (null, "Votre compte n'est relié à aucune fiche client. Contactez-nous.");
        if (!client.EstActif) return (null, "Votre compte client est désactivé. Contactez-nous.");
        return (client, null);
    }
}
