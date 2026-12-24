using System.Net;
using GestionCommerciale.Data;
using GestionCommerciale.Enums;
using GestionCommerciale.Models;
using GestionCommerciale.Securite;
using GestionCommerciale.Services;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace GestionCommerciale.Tests;

/// <summary>S55 : alerte du matin : abonnement par l'utilisateur, une seule fois par jour, à l'heure de Tunis, pas le dimanche, rien s'il n'y a rien.</summary>
public sealed partial class SecuriteTests
{
    [Fact]
    public async Task S55_alerte_du_matin_abonnement_heure_et_un_envoi_par_jour()
    {
        var (app, envoi) = AppAvecCourriel();
        await using var _fermer = app;   // libère l'application de test (limite de surveillances de fichiers)
        await CreerCompteAsync("alerte-s55@test.tn", Roles.Vente);
        var c = Client(app);
        await EnvoyerAsync(c, "/Compte/Connexion", new() { ["Email"] = "alerte-s55@test.tn", ["MotDePasse"] = MotDePasse });
        Assert.Contains("Recevoir l'alerte chaque matin", WebUtility.HtmlDecode(await c.GetStringAsync("/Compte/AlerteMatin")));
        var r = await EnvoyerAsync(c, "/Compte/AlerteMatin", new() { ["recevoir"] = "true" }, "/Compte/AlerteMatin");
        Assert.Equal(HttpStatusCode.Redirect, r.StatusCode);

        using (var scope = app.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            if (!await db.ParametresSociete.AnyAsync()) db.ParametresSociete.Add(new ParametresSociete { RaisonSociale = "S55", MatriculeFiscale = "1234567/A/B/M/000", Adresse = "Tunis" });
            var client = new Client { Code = "C55", Nom = "Client S55" };
            db.Add(client);
            await db.SaveChangesAsync();
            db.CommandesClient.Add(new CommandeClient { NumeroCommande = "CC-S55", ClientId = client.Id, Statut = StatutCommande.EnAttente, Origine = OrigineCommande.Portail, MontantTTC = 10m });
            await db.SaveChangesAsync();
            // Le compte « vente » ne doit pas voir les tâches d'achat : un article sous seuil ne change rien.
            db.Articles.Add(new Article { Reference = "S55", Libelle = "Sous seuil", Quantite = 0, StockMin = 9, EstActif = true });
            await db.SaveChangesAsync();
        }

        using (var scope = app.Services.CreateScope())
        {
            var s = scope.ServiceProvider.GetRequiredService<AlerteMatinService>();
            // Mercredi 6 h 30 UTC = 7 h 30 à Tunis : envoi ; une seconde fois dans la journée : rien.
            Assert.Equal(0, await s.EnvoyerDuJourAsync(new DateTime(2026, 12, 23, 5, 30, 0, DateTimeKind.Utc)));    // 6 h 30 à Tunis : trop tôt
            Assert.Equal(1, await s.EnvoyerDuJourAsync(new DateTime(2026, 12, 23, 6, 30, 0, DateTimeKind.Utc)));
            Assert.Equal(0, await s.EnvoyerDuJourAsync(new DateTime(2026, 12, 23, 15, 0, 0, DateTimeKind.Utc)));
            Assert.Equal(0, await s.EnvoyerDuJourAsync(new DateTime(2026, 12, 27, 9, 0, 0, DateTimeKind.Utc)));    // dimanche
        }
        var courriel = Assert.Single(envoi.Envoyes, e => e.A == "alerte-s55@test.tn");
        Assert.Equal("À faire aujourd'hui : 1 point dont 1 urgent", courriel.Objet);
        Assert.Contains("[URGENT] Confirmer 1 commande client", courriel.Texte);
        Assert.Contains("https://gestion.exemple.tn/Commande_Client?StatutFilter=EnAttente", courriel.Texte);
        Assert.DoesNotContain("Réapprovisionner", courriel.Texte);

        // Désabonnement : plus rien le lendemain ; le chauffeur n'a pas accès à la page.
        await EnvoyerAsync(c, "/Compte/AlerteMatin", new() { ["recevoir"] = "false" }, "/Compte/AlerteMatin");
        using (var scope = app.Services.CreateScope())
            Assert.Equal(0, await scope.ServiceProvider.GetRequiredService<AlerteMatinService>().EnvoyerDuJourAsync(new DateTime(2026, 12, 24, 7, 0, 0, DateTimeKind.Utc)));
        var chauffeur = await ConnecteAsync("livreur-s55@test.tn", Roles.Livreur);
        Assert.Contains("AccesRefuse", (await chauffeur.GetAsync("/Compte/AlerteMatin")).Headers.Location!.ToString());
    }

    [Fact]
    public async Task S55_les_delais_de_a_faire_aujourd_hui_viennent_des_parametres()
    {
        using var scope = _app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var p = await db.ParametresSociete.FirstOrDefaultAsync();
        if (p == null) { p = new ParametresSociete { RaisonSociale = "S55", MatriculeFiscale = "1234567/A/B/M/000", Adresse = "Tunis" }; db.ParametresSociete.Add(p); }
        p.TacheJoursDevis = 10;
        var client = new Client { Code = "C55B", Nom = "Client S55B" };
        db.Add(client);
        await db.SaveChangesAsync();
        db.Devis.Add(new Devis { Numero = "DEV-S55", ClientId = client.Id, Statut = StatutDevis.Envoye, DateValidite = DateTime.Today.AddDays(8) });
        await db.SaveChangesAsync();
        var taches = await scope.ServiceProvider.GetRequiredService<TachesDuJourService>().ListerAsync(DateTime.Today, new ProfilTaches(true, false, false, false));
        Assert.Contains(taches, t => t.Titre.StartsWith("Rappeler pour") && t.Detail.Contains("10 jours"));
    }
}
