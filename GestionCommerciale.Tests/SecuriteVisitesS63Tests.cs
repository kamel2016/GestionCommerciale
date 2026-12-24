using System.Net;
using GestionCommerciale.Data;
using GestionCommerciale.Models;
using GestionCommerciale.Securite;
using GestionCommerciale.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace GestionCommerciale.Tests;

/// <summary>S63 : visites des commerciaux (planification, compte rendu, commande = visite, clients à revoir, périmètre).</summary>
public sealed partial class SecuriteTests
{
    [Fact]
    public async Task S63_planifier_noter_annuler_et_clients_a_revoir()
    {
        var (a, b, _) = await PreparerTerrainAsync(null, null);
        using var scope = _app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var service = new VisiteService(db);
        var karim = await db.Commerciaux.SingleAsync();
        var j = new DateTime(2026, 12, 24);

        // Client Alpha (attribué, jamais visité) est à revoir ; Client Bravo n'a pas de commercial : jamais listé.
        Assert.Equal(new[] { a }, (await service.AVisiterAsync(null, j)).Select(x => x.ClientId));
        Assert.Equal(30, await service.JoursSansVisiteAsync());

        Assert.Equal("La date de visite est déjà passée.", await service.PlanifierAsync(karim.Id, a, j.AddDays(-1), "x", j));
        Assert.Null(await service.PlanifierAsync(karim.Id, a, j.AddDays(2), "x", j));
        Assert.Contains("déjà prévue", await service.PlanifierAsync(karim.Id, a, j.AddDays(2), "x", j));
        Assert.Empty(await service.AVisiterAsync(null, j));             // une visite est prévue : il n'est plus « à revoir »

        // Compte rendu le jour prévu : la visite prévue devient faite ; la suivante est planifiée.
        var jourJ = j.AddDays(2).AddHours(10);
        Assert.Equal("Choisissez le résultat de la visite.", await service.NoterAsync(karim.Id, a, null, null, null, "x", jourJ));
        Assert.Null(await service.NoterAsync(karim.Id, a, ResultatVisite.PasDeBesoin, "  Stock encore plein  ", jourJ.Date.AddDays(14), "x", jourJ));
        var liste = await db.Visites.AsNoTracking().OrderBy(v => v.Id).ToListAsync();
        Assert.Equal(2, liste.Count);
        Assert.Equal((StatutVisite.Faite, ResultatVisite.PasDeBesoin, "Stock encore plein"), (liste[0].Statut, liste[0].Resultat, liste[0].CompteRendu));
        Assert.Equal((StatutVisite.Prevue, jourJ.Date.AddDays(14)), (liste[1].Statut, liste[1].DatePrevue));

        // Une commande le même jour complète la visite (le compte rendu reste).
        await service.CommandePriseAsync(karim.Id, a, 999, "x", jourJ.AddHours(1));
        var v1 = await db.Visites.AsNoTracking().SingleAsync(v => v.Id == liste[0].Id);
        Assert.Equal((ResultatVisite.Commande, 999, "Stock encore plein"), (v1.Resultat, v1.CommandeClientId, v1.CompteRendu));

        Assert.Null(await service.AnnulerAsync(liste[1].Id, karim.Id));
        Assert.Equal("Seule une visite prévue peut être annulée.", await service.AnnulerAsync(liste[1].Id, null));
        // 31 jours après la visite, sans rien de prévu : de nouveau à revoir.
        var revoir = await service.AVisiterAsync(karim.Id, jourJ.Date.AddDays(31));
        Assert.Equal((a, 31), (revoir.Single().ClientId, revoir.Single().Jours));

        var stats = (await service.StatsAsync(new DateTime(2026, 12, 1), new DateTime(2026, 12, 31), new DateTime(2026, 12, 31))).Single();
        Assert.Equal((1, 1, 100m), (stats.Faites, stats.AvecCommande, stats.TauxCommande));
    }

    [Fact]
    public async Task S63_le_commercial_note_sa_visite_et_sa_commande_compte_comme_visite()
    {
        await CreerCompteAsync("commercial-s63@test.tn", Roles.Commercial);
        var (a, b, _) = await PreparerTerrainAsync("commercial-s63@test.tn", null);
        var c = Client();
        await EnvoyerAsync(c, "/Compte/Connexion", new() { ["Email"] = "commercial-s63@test.tn", ["MotDePasse"] = MotDePasse });
        var page = WebUtility.HtmlDecode(await c.GetStringAsync("/Terrain/Visites"));
        Assert.Contains("Client Alpha", page);                // à revoir
        Assert.DoesNotContain("Client Bravo", page);
        Assert.Contains("Enregistrer la visite", WebUtility.HtmlDecode(await c.GetStringAsync($"/Terrain/Client/{a}")));

        // Planifier chez un client qui n'est pas le sien : refusé (404).
        var demain = DateTime.Today.AddDays(1).ToString("yyyy-MM-dd");
        Assert.Equal(HttpStatusCode.NotFound, (await EnvoyerAsync(c, $"/Terrain/Visites?handler=Planifier&clientId={b}", new() { ["date"] = demain }, "/Terrain/Visites")).StatusCode);
        Assert.Equal(HttpStatusCode.Redirect, (await EnvoyerAsync(c, $"/Terrain/Visites?handler=Planifier&clientId={a}", new() { ["date"] = demain }, "/Terrain/Visites")).StatusCode);
        Assert.Contains("Visite prévue chez Client Alpha", WebUtility.HtmlDecode(await c.GetStringAsync("/Terrain/Visites")));

        var r = await EnvoyerAsync(c, $"/Terrain/Client/{a}?handler=Visite", new() { ["Resultat"] = "Absent", ["CompteRendu"] = "Magasin fermé" }, $"/Terrain/Client/{a}");
        Assert.Equal("/Terrain/Visites", r.Headers.Location!.ToString());

        using var scope = _app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var article = await db.Articles.SingleAsync(x => x.Reference == "S40-1");
        r = await EnvoyerAsync(c, $"/Terrain/Client/{a}", new() { ["Lignes[0].ArticleId"] = article.ID.ToString(), ["Lignes[0].Quantite"] = "2" });
        Assert.Equal(HttpStatusCode.Redirect, r.StatusCode);
        using var s2 = _app.Services.CreateScope();
        var visites = await s2.ServiceProvider.GetRequiredService<ApplicationDbContext>().Visites.AsNoTracking().ToListAsync();
        var faite = visites.Single(v => v.Statut == StatutVisite.Faite);
        Assert.Equal((ResultatVisite.Commande, "Magasin fermé"), (faite.Resultat, faite.CompteRendu));
        Assert.NotNull(faite.CommandeClientId);
        Assert.DoesNotContain(visites, v => v.Statut == StatutVisite.Prevue);   // celle de demain est terminée par la visite d'aujourd'hui
        Assert.Single(visites);

        // En arabe.
        await c.GetAsync("/langue/ar?retour=%2F");
        Assert.Contains("زياراتي", WebUtility.HtmlDecode(await c.GetStringAsync("/Terrain/Visites")));
        // La page du bureau est réservée à l'administrateur.
        Assert.Contains("AccesRefuse", (await c.GetAsync("/Pilotage/Visites")).Headers.Location!.ToString());
        var admin = await ConnecteAsync("admin-s63@test.tn", Roles.Admin);
        var bureau = WebUtility.HtmlDecode(await admin.GetStringAsync("/Pilotage/Visites"));
        Assert.Contains("Magasin fermé", bureau);
        Assert.Contains("Karim", bureau);
    }
}
