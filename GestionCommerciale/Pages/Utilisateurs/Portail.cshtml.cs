using GestionCommerciale.Data;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;

namespace GestionCommerciale.Pages.Utilisateurs;

/// <summary>S40 : relier chaque compte du rôle « Client » à sa fiche client (accès au portail). Administrateur seulement.</summary>
public class PortailModel : PageModel
{
    private readonly ApplicationDbContext _db;
    private readonly UserManager<IdentityUser> _users;
    private readonly Securite.Journal _journal;
    public PortailModel(ApplicationDbContext db, UserManager<IdentityUser> users, Securite.Journal journal) { _db = db; _users = users; _journal = journal; }

    public sealed record Compte(string Id, string Email, int? ClientId);
    public List<Compte> Comptes { get; private set; } = new();
    public List<(int Id, string Libelle)> Clients { get; private set; } = new();
    public bool PortailOuvert { get; private set; }

    public async Task OnGetAsync() => await ChargerAsync();

    public async Task<IActionResult> OnPostAsync(string compteId, int? clientId)
    {
        var compte = (await _users.GetUsersInRoleAsync(Securite.Roles.Client)).FirstOrDefault(u => u.Id == compteId);
        if (compte == null) { TempData["Erreur"] = "Compte introuvable ou sans le rôle « Client »."; return RedirectToPage(); }
        await using var tx = await _db.Database.BeginTransactionAsync();
        foreach (var ancien in await _db.Clients.Where(c => c.UtilisateurPortailId == compteId && c.Id != clientId).ToListAsync())
            ancien.UtilisateurPortailId = null;
        string detail = $"{compte.Email} : aucun client";
        if (clientId != null)
        {
            var client = await _db.Clients.FirstOrDefaultAsync(c => c.Id == clientId);
            if (client == null) { TempData["Erreur"] = "Client introuvable."; return RedirectToPage(); }
            if (client.UtilisateurPortailId != null && client.UtilisateurPortailId != compteId)
            { TempData["Erreur"] = $"« {client.Nom} » est déjà relié à un autre compte."; return RedirectToPage(); }
            client.UtilisateurPortailId = compteId;
            detail = $"{compte.Email} → {client.Code} {client.Nom}";
        }
        await _db.SaveChangesAsync();
        await tx.CommitAsync();
        await _journal.NoterAsync("Accès portail", detail);
        TempData["Succes"] = "Accès au portail enregistré.";
        return RedirectToPage();
    }

    private async Task ChargerAsync()
    {
        PortailOuvert = await _db.ParametresSociete.AsNoTracking().AnyAsync(p => p.PortailClientsActif);
        var liens = await _db.Clients.AsNoTracking().Where(c => c.UtilisateurPortailId != null)
            .Select(c => new { c.Id, c.UtilisateurPortailId }).ToListAsync();
        Comptes = (await _users.GetUsersInRoleAsync(Securite.Roles.Client)).OrderBy(u => u.Email)
            .Select(u => new Compte(u.Id, u.Email ?? u.UserName ?? u.Id, liens.FirstOrDefault(l => l.UtilisateurPortailId == u.Id)?.Id)).ToList();
        Clients = (await _db.Clients.AsNoTracking().Where(c => c.EstActif).OrderBy(c => c.Nom).Select(c => new { c.Id, c.Code, c.Nom }).ToListAsync())
            .Select(c => (c.Id, $"{c.Nom} ({c.Code})")).ToList();
    }
}
