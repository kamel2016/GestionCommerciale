using System.Net;
using System.Text.RegularExpressions;
using GestionCommerciale.Infrastructure;
using GestionCommerciale.Securite;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

namespace GestionCommerciale.Tests;

/// <summary>S33 : mot de passe oublié en libre-service, par l'application réelle avec un faux serveur d'envoi.</summary>
public sealed partial class SecuriteTests
{
    private (WebApplicationFactory<Program> App, EnvoiCourrielFactice Envoi) AppAvecCourriel()
    {
        var envoi = new EnvoiCourrielFactice();
        var app = _app.WithWebHostBuilder(b => b
            .UseSetting("Courriel:AdresseApplication", "https://gestion.exemple.tn")
            .UseSetting("AlerteMatin:Tache", "non")
            .ConfigureTestServices(s => s.AddSingleton<IEnvoiCourriel>(envoi)));
        return (app, envoi);
    }

    private static HttpClient Client(WebApplicationFactory<Program> app)
        => app.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false, BaseAddress = new Uri("https://localhost") });

    [Fact]
    public async Task S33_le_lien_recu_par_e_mail_permet_de_changer_le_mot_de_passe_une_seule_fois()
    {
        await CreerCompteAsync("oubli@test.tn", Roles.Vente);
        var (app, envoi) = AppAvecCourriel();
        await using var _fermer = app;   // libère l'application de test (limite de surveillances de fichiers)
        var c = Client(app);

        Assert.Contains("href=\"/Compte/MotDePasseOublie\"", await c.GetStringAsync("/Compte/Connexion"));
        var r = await EnvoyerAsync(c, "/Compte/MotDePasseOublie", new() { ["Email"] = "oubli@test.tn" });
        Assert.Contains("Si un compte actif correspond", WebUtility.HtmlDecode(await r.Content.ReadAsStringAsync()));

        var courriel = Assert.Single(envoi.Envoyes);
        Assert.Equal("oubli@test.tn", courriel.A);
        var lien = Regex.Match(courriel.Texte, @"https://gestion\.exemple\.tn(/Compte/Reinitialiser\?\S+)").Groups[1].Value;
        Assert.NotEqual("", lien);   // construit sur l'adresse configurée, pas sur l'adresse de la requête

        // Une seconde demande dans les 5 minutes n'envoie rien de plus.
        await EnvoyerAsync(c, "/Compte/MotDePasseOublie", new() { ["Email"] = "oubli@test.tn" });
        Assert.Single(envoi.Envoyes);

        var query = Microsoft.AspNetCore.WebUtilities.QueryHelpers.ParseQuery(new Uri("https://x" + lien).Query);
        var champs = new Dictionary<string, string> { ["Email"] = query["email"]!, ["Jeton"] = query["jeton"]!, ["MotDePasse"] = "Nouveau-Secret-42", ["Confirmation"] = "Nouveau-Secret-42" };
        r = await EnvoyerAsync(c, "/Compte/Reinitialiser", new(champs), pageDuJeton: lien);
        Assert.Contains("Votre mot de passe est changé", WebUtility.HtmlDecode(await r.Content.ReadAsStringAsync()));

        // Connexion avec le nouveau mot de passe ; l'ancien ne marche plus ; le lien ne resert pas.
        Assert.Equal(HttpStatusCode.Redirect, (await EnvoyerAsync(Client(app), "/Compte/Connexion", new() { ["Email"] = "oubli@test.tn", ["MotDePasse"] = "Nouveau-Secret-42" })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await EnvoyerAsync(Client(app), "/Compte/Connexion", new() { ["Email"] = "oubli@test.tn", ["MotDePasse"] = MotDePasse })).StatusCode);
        champs["MotDePasse"] = champs["Confirmation"] = "Encore-Autre-77";
        r = await EnvoyerAsync(c, "/Compte/Reinitialiser", new(champs), pageDuJeton: lien);
        Assert.Contains("n'est plus valable", WebUtility.HtmlDecode(await r.Content.ReadAsStringAsync()));
    }

    [Fact]
    public async Task S33_une_adresse_inconnue_ou_un_compte_desactive_ne_recoivent_rien_et_la_reponse_est_identique()
    {
        await CreerCompteAsync("desactive@test.tn", Roles.Vente);
        using (var scope = _app.Services.CreateScope())
        {
            var users = scope.ServiceProvider.GetRequiredService<UserManager<IdentityUser>>();
            var u = await users.FindByEmailAsync("desactive@test.tn");
            await users.SetLockoutEndDateAsync(u!, DateTimeOffset.MaxValue);
        }
        var (app, envoi) = AppAvecCourriel();
        await using var _fermer = app;   // libère l'application de test (limite de surveillances de fichiers)
        foreach (var email in new[] { "personne@test.tn", "desactive@test.tn" })
        {
            var r = await EnvoyerAsync(Client(app), "/Compte/MotDePasseOublie", new() { ["Email"] = email });
            Assert.Contains("Si un compte actif correspond", WebUtility.HtmlDecode(await r.Content.ReadAsStringAsync()));
        }
        Assert.Empty(envoi.Envoyes);
    }

    [Fact]
    public async Task S33_sans_envoi_d_e_mails_configure_la_page_renvoie_vers_l_administrateur()
    {
        var page = WebUtility.HtmlDecode(await Client().GetStringAsync("/Compte/MotDePasseOublie"));
        Assert.Contains("n'est pas activé sur ce serveur", page);
        var r = await Client().GetAsync("/Compte/Reinitialiser?email=x@test.tn&jeton=abc");
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);   // page publique, mais un jeton faux ne change rien
    }
}
