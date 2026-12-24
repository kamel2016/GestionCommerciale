using System.Net;
using System.Text.RegularExpressions;
using GestionCommerciale.Data;
using GestionCommerciale.Securite;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace GestionCommerciale.Tests;

/// <summary>
/// S14 : l'application réelle (démarrée en mémoire sur SQLite) exige une connexion pour toutes ses pages, applique les rôles, et la page de
/// première installation se ferme dès qu'un compte existe.
/// </summary>
public sealed partial class SecuriteTests : IDisposable
{
    private readonly SqliteConnection _connexion = new("DataSource=:memory:");
    private readonly WebApplicationFactory<Program> _app;

    public SecuriteTests()
    {
        _connexion.Open();
        _app = new WebApplicationFactory<Program>().WithWebHostBuilder(b => b.UseEnvironment("Tests").UseSetting("AlerteMatin:Tache", "non").ConfigureTestServices(services =>
        {
            // Retire TOUTE la configuration SQL Server du contexte, puis branche SQLite : aucune base réelle n'est touchée.
            foreach (var d in services.Where(d => d.ServiceType.IsGenericType && d.ServiceType.GenericTypeArguments.Contains(typeof(ApplicationDbContext))).ToList())
                services.Remove(d);
            services.AddDbContext<ApplicationDbContext>((sp, o) => o.UseSqlite(_connexion).AddInterceptors(sp.GetRequiredService<InterceptionJournal>()));
        }));
        using var scope = _app.Services.CreateScope();
        scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Database.EnsureCreated();
    }

    public void Dispose()
    {
        _app.Dispose();
        _connexion.Dispose();
    }

    private HttpClient Client() => _app.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false, BaseAddress = new Uri("https://localhost") });

    private const string MotDePasse = "Motdepasse-Test-1";

    private async Task CreerCompteAsync(string email, string role)
    {
        using var scope = _app.Services.CreateScope();
        var comptes = scope.ServiceProvider.GetRequiredService<GestionComptes>();
        var erreurs = await comptes.CreerAsync(email, MotDePasse, role);
        Assert.Empty(erreurs);
    }

    private static async Task<HttpResponseMessage> EnvoyerAsync(HttpClient c, string page, Dictionary<string, string> champs, string? pageDuJeton = null)
    {
        var html = await (await c.GetAsync(pageDuJeton ?? page)).Content.ReadAsStringAsync();
        var jeton = Regex.Match(html, "name=\"__RequestVerificationToken\" type=\"hidden\" value=\"([^\"]+)\"").Groups[1].Value;
        Assert.NotEqual("", jeton);
        champs["__RequestVerificationToken"] = jeton;
        return await c.PostAsync(page, new FormUrlEncodedContent(champs));
    }

    private async Task<HttpClient> ConnecteAsync(string email, string role)
    {
        await CreerCompteAsync(email, role);
        var c = Client();
        var r = await EnvoyerAsync(c, "/Compte/Connexion", new() { ["Email"] = email, ["MotDePasse"] = MotDePasse });
        Assert.Equal(HttpStatusCode.Redirect, r.StatusCode);
        return c;
    }

    [Theory]
    [InlineData("/")]
    [InlineData("/Factures")]
    [InlineData("/Factures/Pdf?id=1")]
    [InlineData("/Factures/Reglements/1")]
    [InlineData("/Factures/Echeancier")]
    [InlineData("/Avoirs")]
    [InlineData("/Avoirs/Pdf/1")]
    [InlineData("/Clients")]
    [InlineData("/Articles")]
    [InlineData("/Fournisseurs")]
    [InlineData("/BonsLivraison")]
    [InlineData("/Parametres")]
    [InlineData("/Stock/Mouvements")]
    [InlineData("/Utilisateurs")]
    [InlineData("/Import")]
    [InlineData("/Rapports")]
    [InlineData("/Rapports?Type=Tva")]
    public async Task Sans_connexion_chaque_page_renvoie_vers_la_connexion(string url)
    {
        await CreerCompteAsync("admin@test.tn", Roles.Admin);

        var r = await Client().GetAsync(url);

        Assert.Equal(HttpStatusCode.Redirect, r.StatusCode);
        Assert.Contains("/Compte/Connexion", r.Headers.Location!.ToString());
    }

    [Theory]
    [InlineData(Roles.Vente, "/Factures", true)]
    [InlineData(Roles.Vente, "/Clients", true)]
    [InlineData(Roles.Vente, "/Articles", false)]
    [InlineData(Roles.Vente, "/Parametres", false)]
    [InlineData(Roles.Vente, "/Utilisateurs", false)]
    [InlineData(Roles.Stock, "/Articles", true)]
    [InlineData(Roles.Stock, "/Factures", false)]
    [InlineData(Roles.Stock, "/Clients", false)]
    [InlineData(Roles.Stock, "/Parametres", false)]
    [InlineData(Roles.Admin, "/Factures", true)]
    [InlineData(Roles.Admin, "/Articles", true)]
    [InlineData(Roles.Admin, "/Parametres", true)]
    [InlineData(Roles.Admin, "/Utilisateurs", true)]
    [InlineData(Roles.Admin, "/Import", true)]
    [InlineData(Roles.Stock, "/Import", false)]
    [InlineData(Roles.Vente, "/Rapports?Type=Ventes", true)]
    [InlineData(Roles.Vente, "/Rapports?Type=Balance", true)]
    [InlineData(Roles.Vente, "/Rapports?Type=Tva", false)]
    [InlineData(Roles.Vente, "/Rapports?Type=Stock", false)]
    [InlineData(Roles.Stock, "/Rapports?Type=Stock", true)]
    [InlineData(Roles.Stock, "/Rapports?Type=Ventes", false)]
    [InlineData(Roles.Admin, "/Rapports?Type=Tva", true)]
    [InlineData(Roles.Admin, "/Rapports?Type=Retenues", true)]
    [InlineData(Roles.Admin, "/Rapports?Type=Stock", true)]
    [InlineData(Roles.Vente, "/Rapports?Type=Tva&handler=Excel", false)]
    [InlineData(Roles.Admin, "/Rapports?Type=Ventes&handler=Excel", true)]
    public async Task Chaque_role_n_accede_qu_a_ses_pages(string role, string url, bool autorise)
    {
        var c = await ConnecteAsync($"{role.ToLower()}@test.tn", role);

        var r = await c.GetAsync(url);

        if (autorise) Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        else Assert.Contains("/Compte/AccesRefuse", r.Headers.Location!.ToString());
    }

    [Theory]
    [InlineData(Roles.Vente, false)]
    [InlineData(Roles.Admin, true)]
    public async Task Les_actions_sensibles_sont_reservees_a_l_admin_meme_par_un_envoi_direct(string role, bool autorise)
    {
        var c = await ConnecteAsync($"{role.ToLower()}@test.tn", role);

        foreach (var url in new[] { "/Factures/Details/999?handler=Valider", "/Factures/Details/999?handler=Annuler", "/Avoirs/Details/999?handler=Valider", "/Factures/Reglements/999?handler=Annuler", "/Factures/Reglements/999?handler=Impaye" })
        {
            var r = await EnvoyerAsync(c, url, new(), pageDuJeton: "/Clients/Create");
            var refuse = r.Headers.Location?.ToString().Contains("/Compte/AccesRefuse") == true;
            Assert.True(refuse != autorise, $"{role} {url} : {r.StatusCode} {r.Headers.Location}");
        }
    }

    [Fact]
    public async Task La_premiere_installation_cree_l_administrateur_puis_se_ferme()
    {
        var c = Client();
        Assert.Contains("/Installation", (await c.GetAsync("/Compte/Connexion")).Headers.Location!.ToString());

        var r = await EnvoyerAsync(c, "/Installation", new() { ["Email"] = "chef@test.tn", ["MotDePasse"] = MotDePasse, ["Confirmation"] = MotDePasse });

        Assert.Equal(HttpStatusCode.Redirect, r.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await c.GetAsync("/Installation")).StatusCode);
        using var scope = _app.Services.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<IdentityUser>>();
        var chef = await users.FindByEmailAsync("chef@test.tn");
        Assert.True(await users.IsInRoleAsync(chef!, Roles.Admin));
        Assert.NotEqual(MotDePasse, chef!.PasswordHash);
    }

    [Fact]
    public async Task Cinq_echecs_bloquent_le_compte_meme_avec_le_bon_mot_de_passe_ensuite()
    {
        await CreerCompteAsync("v@test.tn", Roles.Vente);
        var c = Client();
        for (int i = 0; i < 5; i++)
            await EnvoyerAsync(c, "/Compte/Connexion", new() { ["Email"] = "v@test.tn", ["MotDePasse"] = "faux-mot-de-passe" });

        var r = await EnvoyerAsync(c, "/Compte/Connexion", new() { ["Email"] = "v@test.tn", ["MotDePasse"] = MotDePasse });

        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        Assert.Contains("bloqu", await r.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Le_dernier_administrateur_actif_ne_peut_pas_etre_desactive_ni_retrograde()
    {
        await CreerCompteAsync("seul@test.tn", Roles.Admin);
        using var scope = _app.Services.CreateScope();
        var comptes = scope.ServiceProvider.GetRequiredService<GestionComptes>();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<IdentityUser>>();
        var id = (await users.FindByEmailAsync("seul@test.tn"))!.Id;

        Assert.NotEmpty(await comptes.DesactiverAsync(id));
        Assert.NotEmpty(await comptes.ChangerRoleAsync(id, Roles.Vente));
        Assert.True(await users.IsInRoleAsync((await users.FindByIdAsync(id))!, Roles.Admin));
    }
}
