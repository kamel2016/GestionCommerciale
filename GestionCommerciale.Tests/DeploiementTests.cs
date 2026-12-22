using System.Net;
using GestionCommerciale.Data;
using GestionCommerciale.Securite;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace GestionCommerciale.Tests;

/// <summary>
/// S19 (déploiement) : l'application tourne dans un conteneur derrière le serveur mandataire d'un hébergeur.
/// - les clés qui protègent les cookies de connexion et les formulaires sont gardées en base : un redéploiement ne déconnecte personne ;
/// - un contrôle de santé public (/sante) dit si l'application et sa base répondent ;
/// - avec Hebergement__Mandataire=true, une requête arrivée en HTTPS chez l'hébergeur n'est pas redirigée en boucle.
/// </summary>
public sealed class DeploiementTests : IDisposable
{
    private readonly SqliteConnection _connexion = new("DataSource=:memory:");

    public DeploiementTests() => _connexion.Open();
    public void Dispose() => _connexion.Dispose();

    private WebApplicationFactory<Program> Application(Action<IWebHostBuilder>? reglage = null)
    {
        var app = new WebApplicationFactory<Program>().WithWebHostBuilder(b =>
        {
            b.UseEnvironment("Production");
            reglage?.Invoke(b);
            b.ConfigureTestServices(services =>
            {
                foreach (var d in services.Where(d => d.ServiceType.IsGenericType && d.ServiceType.GenericTypeArguments.Contains(typeof(ApplicationDbContext))).ToList())
                    services.Remove(d);
                services.AddDbContext<ApplicationDbContext>((sp, o) => o.UseSqlite(_connexion).AddInterceptors(sp.GetRequiredService<InterceptionJournal>()));
            });
        });
        using var scope = app.Services.CreateScope();
        scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Database.EnsureCreated();
        return app;
    }

    [Fact]
    public void Les_cles_de_protection_sont_gardees_en_base_et_relues_par_une_nouvelle_instance()
    {
        string protege;
        using (var premiere = Application())
            protege = premiere.Services.GetRequiredService<IDataProtectionProvider>().CreateProtector("essai").Protect("bonjour");

        using (var scope = Application().Services.CreateScope())
            Assert.True(scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().DataProtectionKeys.Any());

        // Une seconde instance (cas d'un redéploiement) relit la même clé : ce qui a été protégé reste lisible.
        using var seconde = Application();
        Assert.Equal("bonjour", seconde.Services.GetRequiredService<IDataProtectionProvider>().CreateProtector("essai").Unprotect(protege));
    }

    [Fact]
    public async Task Le_controle_de_sante_repond_sans_connexion()
    {
        using var app = Application();
        var r = await app.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false, BaseAddress = new Uri("https://localhost") }).GetAsync("/sante");

        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        Assert.Equal("ok", await r.Content.ReadAsStringAsync());
    }

    [Theory]
    [InlineData(true, HttpStatusCode.OK)]                    // réglage activé : l'en-tête de l'hébergeur est pris en compte
    [InlineData(false, HttpStatusCode.TemporaryRedirect)]    // sans le réglage : l'application croit être en HTTP et redirige
    public async Task Derriere_le_mandataire_une_requete_arrivee_en_https_n_est_pas_redirigee(bool reglageActive, HttpStatusCode attendu)
    {
        using var app = Application(b =>
        {
            b.UseSetting("https_port", "443");
            if (reglageActive) b.UseSetting("Hebergement:Mandataire", "true");
        });
        var client = app.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false, BaseAddress = new Uri("http://localhost") });
        var requete = new HttpRequestMessage(HttpMethod.Get, "/sante");
        requete.Headers.Add("X-Forwarded-Proto", "https");

        var r = await client.SendAsync(requete);

        Assert.Equal(attendu, r.StatusCode);
    }

    private const string JetonInstallation = "jeton-secret-de-test-1234";

    private async Task<HttpStatusCode> InstallationDepuisAsync(string adresseClient, string? jetonConfigure, string? jetonDonne)
    {
        using var app = Application(b =>
        {
            b.UseSetting("Hebergement:Mandataire", "true");
            if (jetonConfigure != null) b.UseSetting("INSTALLATION_JETON", jetonConfigure);
        });
        var client = app.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false, BaseAddress = new Uri("https://localhost") });
        var requete = new HttpRequestMessage(HttpMethod.Get, "/Installation" + (jetonDonne == null ? "" : "?jeton=" + Uri.EscapeDataString(jetonDonne)));
        requete.Headers.Add("X-Forwarded-For", adresseClient);
        return (await client.SendAsync(requete)).StatusCode;
    }

    [Theory]
    [InlineData("203.0.113.5", null, null, HttpStatusCode.NotFound)]                                  // à distance, sans jeton : fermée
    [InlineData("203.0.113.5", JetonInstallation, null, HttpStatusCode.NotFound)]                     // jeton configuré mais non donné
    [InlineData("203.0.113.5", JetonInstallation, "mauvais-jeton-1234567", HttpStatusCode.NotFound)]  // mauvais jeton
    [InlineData("203.0.113.5", JetonInstallation, JetonInstallation, HttpStatusCode.OK)]              // bon jeton : ouverte
    [InlineData("203.0.113.5", "trop-court", "trop-court", HttpStatusCode.NotFound)]                  // jeton trop court : ignoré
    [InlineData("127.0.0.1", null, null, HttpStatusCode.NotFound)]                                    // faux en-tête « local » : fermée
    [InlineData("127.0.0.1", JetonInstallation, null, HttpStatusCode.NotFound)]
    public async Task Chez_un_hebergeur_l_installation_demande_le_jeton_secret(string adresse, string? configure, string? donne, HttpStatusCode attendu)
        => Assert.Equal(attendu, await InstallationDepuisAsync(adresse, configure, donne));

    [Fact]
    public async Task Avec_le_jeton_l_administrateur_est_cree_puis_la_page_se_ferme()
    {
        using var app = Application(b =>
        {
            b.UseSetting("Hebergement:Mandataire", "true");
            b.UseSetting("INSTALLATION_JETON", JetonInstallation);
        });
        var client = app.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false, BaseAddress = new Uri("https://localhost") });
        client.DefaultRequestHeaders.Add("X-Forwarded-For", "203.0.113.5");
        var url = "/Installation?jeton=" + JetonInstallation;
        var html = await client.GetStringAsync(url);
        var jetonFormulaire = System.Text.RegularExpressions.Regex.Match(html, "name=\"__RequestVerificationToken\" type=\"hidden\" value=\"([^\"]+)\"").Groups[1].Value;
        Assert.Contains($"value=\"{JetonInstallation}\"", html);   // le jeton suit dans le formulaire

        var r = await client.PostAsync("/Installation", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = jetonFormulaire,
            ["Jeton"] = JetonInstallation,
            ["Email"] = "chef@test.tn",
            ["MotDePasse"] = "Motdepasse-Test-1",
            ["Confirmation"] = "Motdepasse-Test-1",
        }));

        Assert.Equal(HttpStatusCode.Redirect, r.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync(url)).StatusCode);   // un compte existe : fermée, même avec le jeton
    }

    [Theory]
    [InlineData("10000", "http://0.0.0.0:10000")]
    [InlineData(null, null)]
    [InlineData("abc", null)]
    public void Le_port_impose_par_l_hebergeur_est_respecte(string? port, string? attendu)
        => Assert.Equal(attendu, GestionCommerciale.Infrastructure.Hebergement.AdresseDEcoute(port));
}
