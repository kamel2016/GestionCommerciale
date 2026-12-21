using GestionCommerciale.Data;
using GestionCommerciale.Enums;
using GestionCommerciale.Models;
using GestionCommerciale.Securite;
using GestionCommerciale.Services;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace GestionCommerciale.Tests;

/// <summary>
/// S18c : l'application ne crée plus de paramètres de société fictifs au démarrage (« Raison Sociale 1 », adresse à Paris, matricule
/// inventé), qui apparaissaient sur les factures. Tant qu'un administrateur n'a pas enregistré les paramètres (page Paramètres), la
/// création et la validation des factures et des avoirs sont refusées avec un message clair, au lieu d'une exception non gérée.
/// </summary>
public class ParametresSocieteNonRenseignesTests : ArticleTestBase
{
    private FactureService Factures() => new(Db, new NumerotationSqlite(Db));

    private async Task<(int Client, int Article)> ClientEtArticleAsync()
    {
        var client = new Client { Code = "CLI-" + Guid.NewGuid().ToString("N")[..8], Nom = "Client", ModeFacturation = ModeFacturation.Passager };
        var article = new Article { Reference = "PSN-" + Guid.NewGuid().ToString("N")[..8], Libelle = "Article", Quantite = 100, PrixVenteHT = 10m, TauxTVA = 19m };
        Db.Clients.Add(client); Db.Articles.Add(article);
        await Db.SaveChangesAsync();
        Db.ChangeTracker.Clear();
        return (client.Id, article.ID);
    }

    private async Task EnregistrerParametresAsync()
    {
        Db.ParametresSociete.Add(new ParametresSociete { RaisonSociale = "Société saisie par l'administrateur", MatriculeFiscale = "MF-TEST", Adresse = "Adresse de test" });
        await Db.SaveChangesAsync();
        Db.ChangeTracker.Clear();
    }

    private async Task SupprimerParametresAsync()
    {
        Db.ParametresSociete.RemoveRange(await Db.ParametresSociete.ToListAsync());
        await Db.SaveChangesAsync();
        Db.ChangeTracker.Clear();
    }

    [Fact]
    public async Task Sans_parametres_la_creation_d_une_facture_est_refusee_avec_un_message_clair()
    {
        var (client, article) = await ClientEtArticleAsync();

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => Factures().CreerDirecteAsync(client, new[] { (article, 1) }));

        Assert.Equal(FactureService.MessageParametresNonRenseignes, ex.Message);
        Assert.Equal(0, await Db.Factures.CountAsync());
    }

    [Fact]
    public async Task Sans_parametres_la_validation_d_une_facture_est_refusee_avec_un_message_clair()
    {
        var (client, article) = await ClientEtArticleAsync();
        await EnregistrerParametresAsync();
        var facture = await Factures().CreerDirecteAsync(client, new[] { (article, 1) });
        Db.ChangeTracker.Clear();
        await SupprimerParametresAsync();

        var (ok, erreur) = await Factures().ValiderAsync(facture.Id);

        Assert.False(ok);
        Assert.Equal(FactureService.MessageParametresNonRenseignes, erreur);
        Assert.Equal(StatutFacture.Brouillon, (await Db.Factures.AsNoTracking().SingleAsync(f => f.Id == facture.Id)).Statut);
    }

    [Fact]
    public async Task Sans_parametres_la_creation_d_un_avoir_est_refusee_avec_un_message_clair()
    {
        var (client, article) = await ClientEtArticleAsync();
        await EnregistrerParametresAsync();
        var facture = await Factures().CreerDirecteAsync(client, new[] { (article, 2) });
        var (ok, erreur) = await Factures().ValiderAsync(facture.Id);
        Assert.True(ok, erreur);
        Db.ChangeTracker.Clear();
        var ligne = (await Db.LignesFacture.AsNoTracking().SingleAsync(l => l.FactureId == facture.Id)).Id;
        await SupprimerParametresAsync();

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(
            () => new AvoirService(Db, new NumerotationSqlite(Db)).CreerAsync(facture.Id, "Retour", new[] { (ligne, 1, false) }));

        Assert.Equal(FactureService.MessageParametresNonRenseignes, ex.Message);
        Assert.Equal(0, await Db.Avoirs.CountAsync());
    }

    [Fact]
    public async Task L_accueil_signale_des_parametres_non_renseignes_puis_plus_une_fois_enregistres()
    {
        var page = new GestionCommerciale.Pages.IndexModel(Db);
        await page.OnGetAsync();
        Assert.True(page.ParametresNonRenseignes);

        await EnregistrerParametresAsync();
        page = new GestionCommerciale.Pages.IndexModel(Db);
        await page.OnGetAsync();
        Assert.False(page.ParametresNonRenseignes);
    }
}

/// <summary>S18c : le démarrage réel de l'application (hors environnement de test) ne crée plus aucun paramètre de société.</summary>
public sealed class DemarrageSansParametresFictifsTests : IDisposable
{
    private readonly SqliteConnection _connexion = new("DataSource=:memory:");

    public DemarrageSansParametresFictifsTests() => _connexion.Open();

    public void Dispose() => _connexion.Dispose();

    [Fact]
    public void Le_demarrage_en_production_ne_cree_aucun_parametre_de_societe()
    {
        // Le schéma existe AVANT le démarrage, comme sur une vraie installation (créé par le script de migration).
        using (var schema = new ApplicationDbContext(new DbContextOptionsBuilder<ApplicationDbContext>().UseSqlite(_connexion).Options))
            schema.Database.EnsureCreated();

        using var app = new WebApplicationFactory<Program>().WithWebHostBuilder(b => b.UseEnvironment("Production").ConfigureTestServices(services =>
        {
            foreach (var d in services.Where(d => d.ServiceType.IsGenericType && d.ServiceType.GenericTypeArguments.Contains(typeof(ApplicationDbContext))).ToList())
                services.Remove(d);
            services.AddDbContext<ApplicationDbContext>((sp, o) => o.UseSqlite(_connexion).AddInterceptors(sp.GetRequiredService<InterceptionJournal>()));
        }));
        using var client = app.CreateClient();   // démarre réellement l'application (Program.cs exécuté jusqu'au bout)

        using var scope = app.Services.CreateScope();
        Assert.Equal(0, scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().ParametresSociete.Count());
    }
}
