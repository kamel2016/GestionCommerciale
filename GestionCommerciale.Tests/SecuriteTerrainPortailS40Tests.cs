using System.Net;
using GestionCommerciale.Data;
using GestionCommerciale.Enums;
using GestionCommerciale.Models;
using GestionCommerciale.Securite;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace GestionCommerciale.Tests;

/// <summary>S40 : le commercial terrain ne voit que ses clients ; le client du portail ne voit que son compte ; aucun des deux n'ouvre les pages internes.</summary>
public sealed partial class SecuriteTests
{
    private static readonly string[] PagesInternes = { "/", "/Recherche?q=a", "/Rapports", "/Clients", "/Factures", "/Factures/Pdf?id=1", "/Articles", "/Commande_Client", "/Livraisons", "/Chauffeur", "/Pilotage/Marges", "/Utilisateurs/Portail" };

    private async Task<(int A, int B, int FactureB)> PreparerTerrainAsync(string? commercialEmail, string? clientEmail)
    {
        using var scope = _app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<IdentityUser>>();
        if (!await db.ParametresSociete.AnyAsync())
            db.ParametresSociete.Add(new ParametresSociete { RaisonSociale = "Société test", MatriculeFiscale = "MF-TEST", Adresse = "Adresse", PortailClientsActif = true });
        var commercial = new Commercial { Nom = "Karim", UtilisateurId = commercialEmail == null ? null : (await users.FindByEmailAsync(commercialEmail))!.Id };
        db.Commerciaux.Add(commercial);
        await db.SaveChangesAsync();
        var a = new Client { Code = "CLI-A", Nom = "Client Alpha", CommercialId = commercial.Id, UtilisateurPortailId = clientEmail == null ? null : (await users.FindByEmailAsync(clientEmail))!.Id };
        var b = new Client { Code = "CLI-B", Nom = "Client Bravo" };
        db.Clients.AddRange(a, b);
        db.Articles.Add(new Article { Reference = "S40-1", Libelle = "Article S40", Quantite = 50, PrixVenteHT = 4m, TauxTVA = 19m });
        await db.SaveChangesAsync();
        var f = new Facture { Numero = "FAC-B-1", ClientId = b.Id, Date = DateTime.Today, Statut = StatutFacture.Validee };
        db.Factures.Add(f);
        await db.SaveChangesAsync();
        return (a.Id, b.Id, f.Id);
    }

    [Fact]
    public async Task S40_le_commercial_ne_voit_que_ses_clients_et_commande_pour_eux()
    {
        await CreerCompteAsync("commercial-s40@test.tn", Roles.Commercial);
        var (a, b, _) = await PreparerTerrainAsync("commercial-s40@test.tn", null);
        var c = Client();
        var r = await EnvoyerAsync(c, "/Compte/Connexion", new() { ["Email"] = "commercial-s40@test.tn", ["MotDePasse"] = MotDePasse });
        Assert.Equal("/Terrain", r.Headers.Location!.ToString());
        var liste = WebUtility.HtmlDecode(await c.GetStringAsync("/Terrain"));
        Assert.Contains("Client Alpha", liste);
        Assert.DoesNotContain("Client Bravo", liste);
        Assert.Equal(HttpStatusCode.NotFound, (await c.GetAsync($"/Terrain/Client/{b}")).StatusCode);
        Assert.Contains("Nouvelle commande", WebUtility.HtmlDecode(await c.GetStringAsync($"/Terrain/Client/{a}")));
        foreach (var url in PagesInternes)
            Assert.Contains("AccesRefuse", (await c.GetAsync(url)).Headers.Location!.ToString());

        using var scope = _app.Services.CreateScope();
        var article = await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Articles.SingleAsync(x => x.Reference == "S40-1");
        r = await EnvoyerAsync(c, $"/Terrain/Client/{a}", new() { ["Lignes[0].ArticleId"] = article.ID.ToString(), ["Lignes[0].Quantite"] = "3", ["Lignes[0].PrixUnitaire"] = "0.001" });
        Assert.Equal(HttpStatusCode.Redirect, r.StatusCode);
        using var s2 = _app.Services.CreateScope();
        var cmd = await s2.ServiceProvider.GetRequiredService<ApplicationDbContext>().CommandesClient.SingleAsync();
        Assert.Equal((a, OrigineCommande.Terrain, 12m), (cmd.ClientId, cmd.Origine, cmd.MontantHT));
        // Un envoi pour un client qui n'est pas le sien est refusé.
        Assert.Equal(HttpStatusCode.NotFound, (await EnvoyerAsync(c, $"/Terrain/Client/{b}", new() { ["Lignes[0].ArticleId"] = article.ID.ToString(), ["Lignes[0].Quantite"] = "1" }, $"/Terrain/Client/{a}")).StatusCode);
    }

    [Fact]
    public async Task S40_le_client_du_portail_ne_voit_que_son_compte()
    {
        await CreerCompteAsync("revendeur-s40@test.tn", Roles.Client);
        var (_, _, factureB) = await PreparerTerrainAsync(null, "revendeur-s40@test.tn");
        var c = Client();
        var r = await EnvoyerAsync(c, "/Compte/Connexion", new() { ["Email"] = "revendeur-s40@test.tn", ["MotDePasse"] = MotDePasse });
        Assert.Equal("/Portail", r.Headers.Location!.ToString());
        var page = WebUtility.HtmlDecode(await c.GetStringAsync("/Portail"));
        Assert.Contains("Client Alpha", page);
        Assert.DoesNotContain("Client Bravo", page);
        Assert.Contains("Article S40", WebUtility.HtmlDecode(await c.GetStringAsync("/Portail/Commande")));
        Assert.Equal(HttpStatusCode.NotFound, (await c.GetAsync($"/Portail?handler=Facture&id={factureB}")).StatusCode);
        foreach (var url in PagesInternes.Append("/Terrain"))
            Assert.Contains("AccesRefuse", (await c.GetAsync(url)).Headers.Location!.ToString());

        // Portail fermé : plus rien n'est montré.
        using (var scope = _app.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            (await db.ParametresSociete.SingleAsync()).PortailClientsActif = false;
            await db.SaveChangesAsync();
        }
        page = WebUtility.HtmlDecode(await c.GetStringAsync("/Portail"));
        Assert.Contains("pas ouvert", page);
        Assert.DoesNotContain("Reste à payer", page);
    }

    [Fact]
    public async Task S40_les_roles_internes_gardent_leurs_pages_et_l_admin_relie_les_comptes()
    {
        var vente = await ConnecteAsync("vente-s40@test.tn", Roles.Vente);
        Assert.Equal(HttpStatusCode.OK, (await vente.GetAsync("/")).StatusCode);
        Assert.Contains("Mes clients", WebUtility.HtmlDecode(await vente.GetStringAsync("/Terrain")));
        Assert.Contains("AccesRefuse", (await vente.GetAsync("/Utilisateurs/Portail")).Headers.Location!.ToString());
        Assert.Contains("AccesRefuse", (await vente.GetAsync("/Portail")).Headers.Location!.ToString());
        var stock = await ConnecteAsync("stock-s40@test.tn", Roles.Stock);
        Assert.Contains("AccesRefuse", (await stock.GetAsync("/Terrain")).Headers.Location!.ToString());

        await CreerCompteAsync("revendeur2-s40@test.tn", Roles.Client);
        var (a, _, _) = await PreparerTerrainAsync(null, null);
        var admin = await ConnecteAsync("admin-s40@test.tn", Roles.Admin);
        Assert.Contains("revendeur2-s40@test.tn", WebUtility.HtmlDecode(await admin.GetStringAsync("/Utilisateurs/Portail")));
        string id;
        using (var scope = _app.Services.CreateScope())
            id = (await scope.ServiceProvider.GetRequiredService<UserManager<IdentityUser>>().FindByEmailAsync("revendeur2-s40@test.tn"))!.Id;
        var r = await EnvoyerAsync(admin, "/Utilisateurs/Portail", new() { ["compteId"] = id, ["clientId"] = a.ToString() });
        Assert.Equal(HttpStatusCode.Redirect, r.StatusCode);
        using var s2 = _app.Services.CreateScope();
        Assert.Equal(id, (await s2.ServiceProvider.GetRequiredService<ApplicationDbContext>().Clients.SingleAsync(c => c.Id == a)).UtilisateurPortailId);
    }
}
