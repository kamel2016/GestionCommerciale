using GestionCommerciale.Data;
using GestionCommerciale.Services;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;

namespace GestionCommerciale.Pages.Terrain;

/// <summary>S40 : accueil du commercial sur téléphone : ses clients, leur encours et un accès direct à la prise de commande.</summary>
public class IndexModel : PageModel
{
    private readonly ApplicationDbContext _db;
    public IndexModel(ApplicationDbContext db) => _db = db;

    public sealed record LigneClient(int Id, string Code, string Nom, string? Ville, string? Telephone, decimal Encours, decimal Plafond, int CommandesEnAttente);

    [Microsoft.AspNetCore.Mvc.BindProperty(SupportsGet = true)] public string? Q { get; set; }
    public List<LigneClient> Clients { get; private set; } = new();
    public string? NomCommercial { get; private set; }
    /// <summary>S54 : objectif du mois du commercial connecté (null s'il n'en a pas).</summary>
    public SuiviObjectif? Objectif { get; private set; }
    public bool SansFiche { get; private set; }
    public int Total { get; private set; }

    public async Task OnGetAsync()
    {
        var (commercial, toutVoir) = await Perimetre.CommercialAsync(_db, User);
        if (commercial == null && !toutVoir) { SansFiche = true; return; }
        NomCommercial = commercial?.Nom;
        if (commercial != null)
        {
            var j = DateTime.Today;
            Objectif = (await new ObjectifService(_db, new PilotageService(_db)).SuiviAsync(j.Year, j.Month, j, commercial.Id)).FirstOrDefault(s => s.Objectif != null);
        }
        var q = _db.Clients.AsNoTracking().Where(c => c.EstActif);
        if (!toutVoir) q = q.Where(c => c.CommercialId == commercial!.Id);
        if (!string.IsNullOrWhiteSpace(Q))
        {
            var t = Q.Trim().ToLower();
            q = q.Where(c => c.Nom.ToLower().Contains(t) || c.Code.ToLower().Contains(t) || (c.Ville != null && c.Ville.ToLower().Contains(t)));
        }
        Total = await q.CountAsync();
        var clients = await q.OrderBy(c => c.Nom).Take(60).ToListAsync();
        var ids = clients.Select(c => c.Id).ToList();
        var enAttente = await _db.CommandesClient.AsNoTracking().Where(c => ids.Contains(c.ClientId) && c.Statut == Enums.StatutCommande.EnAttente)
            .GroupBy(c => c.ClientId).Select(g => new { g.Key, N = g.Count() }).ToDictionaryAsync(x => x.Key, x => x.N);
        var encours = new EncoursService(_db);
        foreach (var c in clients)
        {
            var e = await encours.EncoursAsync(c.Id);
            Clients.Add(new LigneClient(c.Id, c.Code, c.Nom, c.Ville, c.Mobile ?? c.Telephone, e.Total, e.Plafond, enAttente.GetValueOrDefault(c.Id)));
        }
    }
}

/// <summary>S40 : périmètre d'un utilisateur du terrain. Un commercial ne voit que les clients qui lui sont attribués ; admin et ventes voient tout.</summary>
public static class Perimetre
{
    public static async Task<(Models.Commercial? Commercial, bool ToutVoir)> CommercialAsync(ApplicationDbContext db, System.Security.Claims.ClaimsPrincipal user)
    {
        var id = user.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value;
        var fiche = id == null ? null : await db.Commerciaux.AsNoTracking().FirstOrDefaultAsync(c => c.UtilisateurId == id && c.EstActif);
        var toutVoir = user.IsInRole(Securite.Roles.Admin) || user.IsInRole(Securite.Roles.Vente);
        return (fiche, toutVoir);
    }

    /// <summary>Le client est-il dans le périmètre ? (refus = 404, pour ne rien révéler).</summary>
    public static async Task<Models.Client?> ClientAsync(ApplicationDbContext db, System.Security.Claims.ClaimsPrincipal user, int clientId)
    {
        var (commercial, toutVoir) = await CommercialAsync(db, user);
        var client = await db.Clients.AsNoTracking().FirstOrDefaultAsync(c => c.Id == clientId && c.EstActif);
        if (client == null) return null;
        return toutVoir || (commercial != null && client.CommercialId == commercial.Id) ? client : null;
    }
}
