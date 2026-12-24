using System.Net;
using GestionCommerciale.Data;
using GestionCommerciale.Models;
using GestionCommerciale.Securite;
using GestionCommerciale.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace GestionCommerciale.Tests;

/// <summary>S56 : assistant de démarrage, coché d'après les données, réservé à l'administrateur, masquable.</summary>
public sealed partial class SecuriteTests
{
    [Fact]
    public async Task S56_l_assistant_suit_les_donnees_et_se_masque()
    {
        var admin = await ConnecteAsync("admin-s56@test.tn", Roles.Admin);
        using (var scope = _app.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var p = await db.ParametresSociete.FirstOrDefaultAsync();
            if (p == null) db.ParametresSociete.Add(p = new ParametresSociete());
            p.RaisonSociale = ""; p.DemarrageTvaVerifiee = false; p.DemarrageMasque = false;
            await db.SaveChangesAsync();
            var etat = await scope.ServiceProvider.GetRequiredService<DemarrageService>().EtatAsync();
            Assert.False(etat.Etapes.Single(e => e.Code == "societe").Faite);
            Assert.Equal("societe", etat.Suivante!.Code);
        }
        var accueil = WebUtility.HtmlDecode(await admin.GetStringAsync("/"));
        Assert.Contains("Prochaine étape : <strong>Renseigner la société</strong>", accueil);

        // Les données font avancer l'assistant ; la TVA se confirme d'un clic.
        using (var scope = _app.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var p = await db.ParametresSociete.FirstAsync();
            p.RaisonSociale = "PME S56"; p.MatriculeFiscale = "1234567/A/B/M/000"; p.Adresse = "Sfax";
            db.Articles.Add(new Article { Reference = "S56", Libelle = "Article S56" });
            await db.SaveChangesAsync();
        }
        await EnvoyerAsync(admin, "/Parametres/Demarrage?handler=Tva", new(), "/Parametres/Demarrage");
        using (var scope = _app.Services.CreateScope())
        {
            var etat = await scope.ServiceProvider.GetRequiredService<DemarrageService>().EtatAsync();
            Assert.True(etat.Etapes.Single(e => e.Code == "societe").Faite);
            Assert.True(etat.Etapes.Single(e => e.Code == "tva").Faite);
            Assert.True(etat.Etapes.Single(e => e.Code == "articles").Faite);
        }
        var page = WebUtility.HtmlDecode(await admin.GetStringAsync("/Parametres/Demarrage"));
        Assert.Contains("Importer depuis Excel", page);
        Assert.Contains("href=\"/Import?Type=Clients\"", page);

        // Masquer depuis l'accueil : l'assistant disparaît de l'accueil mais reste dans le menu.
        var r = await EnvoyerAsync(admin, "/Parametres/Demarrage?handler=Masquer&retour=accueil", new() { ["masque"] = "true" }, "/");
        Assert.Equal("/", r.Headers.Location!.ToString());
        accueil = WebUtility.HtmlDecode(await admin.GetStringAsync("/"));
        Assert.DoesNotContain("Prochaine étape", accueil);
        Assert.Contains("href=\"/Parametres/Demarrage\"", accueil);
    }

    [Fact]
    public async Task S56_l_assistant_est_reserve_a_l_administrateur()
    {
        var vente = await ConnecteAsync("vente-s56@test.tn", Roles.Vente);
        Assert.Contains("AccesRefuse", (await vente.GetAsync("/Parametres/Demarrage")).Headers.Location!.ToString());
        Assert.DoesNotContain("Mise en place :", await vente.GetStringAsync("/"));
    }
}
