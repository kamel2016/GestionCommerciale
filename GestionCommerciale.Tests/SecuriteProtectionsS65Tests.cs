using System.Net;
using GestionCommerciale.Securite;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

namespace GestionCommerciale.Tests;

/// <summary>S65 (audit de sécurité) : en-têtes de sécurité et limite d'essais par adresse IP.</summary>
public sealed partial class SecuriteTests
{
    /// <summary>Le serveur de test en mémoire ne donne pas d'adresse IP : on en impose une, lue dans l'en-tête X-Test-IP.</summary>
    private sealed class IpDeTest : IStartupFilter
    {
        public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> suite) => app =>
        {
            app.Use((ctx, n) =>
            {
                ctx.Connection.RemoteIpAddress = IPAddress.Parse(ctx.Request.Headers["X-Test-IP"].FirstOrDefault() ?? "10.0.0.1");
                return n(ctx);
            });
            suite(app);
        };
    }

    private WebApplicationFactory<Program> AppAvecIp(int essais, int partages) => _app.WithWebHostBuilder(b => b
        .UseSetting(ProtectionsWeb.CleEssais, essais.ToString())
        .UseSetting(ProtectionsWeb.ClePartages, partages.ToString())
        .ConfigureTestServices(s => s.AddSingleton<IStartupFilter, IpDeTest>()));

    [Theory]
    [InlineData("/Compte/Connexion")]
    [InlineData("/Factures")]          // redirection vers la connexion : les en-têtes y sont aussi
    [InlineData("/css/site.css")]
    public async Task S65_en_tetes_de_securite_sur_toutes_les_reponses(string url)
    {
        var r = await Client().GetAsync(url);

        Assert.Equal(ProtectionsWeb.Csp, r.Headers.GetValues("Content-Security-Policy").Single());
        Assert.Contains("frame-ancestors 'self'", ProtectionsWeb.Csp);
        Assert.Contains("object-src 'none'", ProtectionsWeb.Csp);
        Assert.Equal("nosniff", r.Headers.GetValues("X-Content-Type-Options").Single());
        Assert.Equal("SAMEORIGIN", r.Headers.GetValues("X-Frame-Options").Single());
        Assert.Equal("strict-origin-when-cross-origin", r.Headers.GetValues("Referrer-Policy").Single());
        Assert.Contains("camera=(self)", r.Headers.GetValues("Permissions-Policy").Single());
    }

    [Fact]
    public async Task S65_le_lien_de_partage_garde_sa_politique_de_provenance_plus_stricte()
    {
        var r = await Client().GetAsync("/Partage/Document?t=faux");

        Assert.Equal(HttpStatusCode.NotFound, r.StatusCode);
        Assert.Equal("no-referrer", r.Headers.GetValues("Referrer-Policy").Single());
    }

    [Theory]
    [InlineData("POST", "/Compte/Connexion", "essais")]
    [InlineData("POST", "/compte/connexion", "essais")]
    [InlineData("POST", "/Compte/MotDePasseOublie", "essais")]
    [InlineData("POST", "/Compte/Reinitialiser", "essais")]
    [InlineData("POST", "/Installation", "essais")]
    [InlineData("GET", "/Compte/Connexion", null)]
    [InlineData("GET", "/Partage/Document", "partage")]
    [InlineData("POST", "/Factures/CreateDirecte", null)]
    [InlineData("GET", "/", null)]
    public void S65_requetes_limitees(string methode, string chemin, string? groupe)
    {
        var ctx = new DefaultHttpContext();
        ctx.Request.Method = methode;
        ctx.Request.Path = chemin;

        Assert.Equal(groupe, ProtectionsWeb.Groupe(ctx.Request));
    }

    [Fact]
    public async Task S65_trop_d_essais_de_connexion_depuis_une_adresse_sont_refuses_les_autres_adresses_passent()
    {
        await CreerCompteAsync("vente@test.tn", Roles.Vente);
        using var app = AppAvecIp(essais: 3, partages: 30);
        var c = app.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false, BaseAddress = new Uri("https://localhost") });
        var faux = new Dictionary<string, string> { ["Email"] = "vente@test.tn", ["MotDePasse"] = "faux-mot-de-passe" };

        for (var i = 0; i < 3; i++)
            Assert.Equal(HttpStatusCode.OK, (await EnvoyerAsync(c, "/Compte/Connexion", new(faux))).StatusCode);   // refus normal : page réaffichée
        var bloque = await EnvoyerAsync(c, "/Compte/Connexion", new(faux));
        Assert.Equal(HttpStatusCode.TooManyRequests, bloque.StatusCode);
        Assert.Contains("Trop d'essais", await bloque.Content.ReadAsStringAsync());

        // La page reste consultable, et une autre adresse peut se connecter avec le bon mot de passe.
        Assert.Equal(HttpStatusCode.OK, (await c.GetAsync("/Compte/Connexion")).StatusCode);
        var autre = app.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false, BaseAddress = new Uri("https://localhost") });
        autre.DefaultRequestHeaders.Add("X-Test-IP", "10.0.0.2");
        var ok = await EnvoyerAsync(autre, "/Compte/Connexion", new() { ["Email"] = "vente@test.tn", ["MotDePasse"] = MotDePasse });
        Assert.Equal(HttpStatusCode.Redirect, ok.StatusCode);
    }

    [Fact]
    public async Task S65_les_liens_de_partage_sont_limites_par_adresse()
    {
        using var app = AppAvecIp(essais: 10, partages: 2);
        var c = app.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false, BaseAddress = new Uri("https://localhost") });

        Assert.Equal(HttpStatusCode.NotFound, (await c.GetAsync("/Partage/Document?t=a")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await c.GetAsync("/Partage/Document?t=b")).StatusCode);
        Assert.Equal(HttpStatusCode.TooManyRequests, (await c.GetAsync("/Partage/Document?t=c")).StatusCode);
    }
}
