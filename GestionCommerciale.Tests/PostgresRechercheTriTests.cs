using GestionCommerciale.Enums;
using GestionCommerciale.Models;
using GestionCommerciale.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit.Abstractions;

namespace GestionCommerciale.Tests;

/// <summary>
/// Passage à PostgreSQL, lot 7 (recherche et tri) : sur un VRAI PostgreSQL (base jetable créée par Migrate()), seulement avec
/// GC_TESTS_POSTGRES=1. Référence : docs/ETUDE-POSTGRESQL.md, § 2.5 et 2.8, test T10.
/// - T10 : le tri alphabétique suit l'ordre français (« eau, École, Fanny, Zoé »), même si le serveur est créé avec la locale C.
/// - Recherche : chaque forme de requête du code (EF.Functions.Like, ToLower().Contains, Contains) retrouve le texte saisi quelle
///   que soit la casse, comme SQL Server, y compris avec une majuscule accentuée. Les tests passent par les vraies pages.
/// Comme sous SQL Server (collation CI_AS), la recherche reste sensible aux accents : « ecole » ne trouve pas « École ».
/// </summary>
[Trait("Category", "Postgres")]
public class PostgresRechercheTriTests : IClassFixture<BasePostgresJetableFixture>
{
    private readonly BasePostgresJetableFixture _base;
    private readonly ITestOutputHelper _sortie;

    public PostgresRechercheTriTests(BasePostgresJetableFixture baseJetable, ITestOutputHelper sortie)
    {
        _base = baseJetable;
        _sortie = sortie;
        _base.AssurerBase();
    }

    /// <summary>Marqueur propre au test, en lettres seulement (pour tester la casse).</summary>
    private static string Marqueur() => new string(Guid.NewGuid().ToString("N").Where(char.IsLetter).Take(6).ToArray()).PadRight(6, 'x').ToUpperInvariant();

    private sealed class FauxTempData : ITempDataProvider
    {
        public IDictionary<string, object> LoadTempData(HttpContext context) => new Dictionary<string, object>();
        public void SaveTempData(HttpContext context, IDictionary<string, object> values) { }
    }

    private static T Page<T>(T page) where T : PageModel
    {
        var http = new DefaultHttpContext();
        page.PageContext = new PageContext(new ActionContext(http, new RouteData(), new Microsoft.AspNetCore.Mvc.Abstractions.ActionDescriptor()));
        page.TempData = new TempDataDictionary(http, new FauxTempData());
        return page;
    }

    // ------------------------------------------------------------------ T10 : tri français

    [PostgresFact]
    public async Task T10_le_tri_par_nom_des_clients_suit_l_ordre_alphabetique_francais()
    {
        var m = Marqueur();
        using (var db = _base.NouveauContexte())
        {
            foreach (var nom in new[] { "Zoé", "École", "eau", "Fanny" })
                db.Clients.Add(new Client { Code = "T10-" + Guid.NewGuid().ToString("N")[..8], Nom = nom, Prenom = m });
            await db.SaveChangesAsync();
        }

        using var lecture = _base.NouveauContexte();
        var page = Page(new GestionCommerciale.Pages.Clients.IndexModel(lecture, NullLogger<GestionCommerciale.Pages.Clients.IndexModel>.Instance)
        { SearchTerm = m, SortBy = "name" });
        await page.OnGetAsync(CancellationToken.None);

        var noms = page.Clients.Select(c => c.Nom).ToArray();
        _sortie.WriteLine("[T10] " + string.Join(", ", noms));
        Assert.Equal(new[] { "eau", "École", "Fanny", "Zoé" }, noms);
    }

    [PostgresFact]
    public async Task T10b_le_tri_par_libelle_des_articles_suit_l_ordre_alphabetique_francais()
    {
        var m = Marqueur();
        using (var db = _base.NouveauContexte())
        {
            foreach (var libelle in new[] { "Zoé", "Éponge", "eau", "Fil" })
                db.Articles.Add(new Article { Reference = "T10B-" + Guid.NewGuid().ToString("N")[..8], Libelle = libelle + " " + m });
            await db.SaveChangesAsync();
        }

        using var lecture = _base.NouveauContexte();
        var page = Page(new GestionCommerciale.Pages.Articles.IndexModel(lecture, new ArticleService(lecture), NullLogger<GestionCommerciale.Pages.Articles.IndexModel>.Instance)
        { SearchTerm = m, SortBy = "name" });
        await page.OnGetAsync(CancellationToken.None);

        Assert.Equal(new[] { "eau", "Éponge", "Fil", "Zoé" }, page.Articles.Select(a => a.Name.Split(' ')[0]).ToArray());
    }

    [PostgresFact]
    public async Task Toutes_les_colonnes_de_texte_utilisent_la_collation_francaise()
    {
        using var db = _base.NouveauContexte();
        var autres = await db.Database.SqlQueryRaw<string>(
            "SELECT table_name || '.' || column_name AS \"Value\" FROM information_schema.columns " +
            "WHERE table_schema = 'public' AND udt_name = 'citext' AND collation_name IS DISTINCT FROM 'francais'").ToListAsync();
        Assert.Empty(autres);
        Assert.True(await db.Database.SqlQueryRaw<int>(
            "SELECT count(*)::int AS \"Value\" FROM information_schema.columns WHERE table_schema = 'public' AND udt_name = 'citext'").SingleAsync() > 100);
    }

    // ------------------------------------------------------------------ recherche : une forme de requête par page

    [PostgresFact]
    public async Task Clients_EF_Functions_Like_retrouve_le_nom_quelle_que_soit_la_casse()
    {
        var m = Marqueur();
        using (var db = _base.NouveauContexte())
        {
            db.Clients.Add(new Client { Code = "RC-" + Guid.NewGuid().ToString("N")[..8], Nom = "ÉTOILE DUPONT " + m });
            await db.SaveChangesAsync();
        }

        foreach (var saisie in new[] { "étoile dupont " + m.ToLowerInvariant(), "Étoile Dupont " + m, m.ToLowerInvariant() })
        {
            using var lecture = _base.NouveauContexte();
            var page = Page(new GestionCommerciale.Pages.Clients.IndexModel(lecture, NullLogger<GestionCommerciale.Pages.Clients.IndexModel>.Instance) { SearchTerm = saisie });
            await page.OnGetAsync(CancellationToken.None);
            Assert.True(page.Clients.Count == 1, $"« {saisie} » : {page.Clients.Count} client(s)");
        }
    }

    [PostgresFact]
    public async Task Articles_ToLower_Contains_retrouve_un_libelle_en_majuscules_accentuees()
    {
        var m = Marqueur();
        using (var db = _base.NouveauContexte())
        {
            db.Articles.Add(new Article { Reference = "RA-" + Guid.NewGuid().ToString("N")[..8], Libelle = "ÉCRAN LARGE " + m });
            await db.SaveChangesAsync();
        }

        foreach (var saisie in new[] { "écran large " + m.ToLowerInvariant(), "ÉCRAN LARGE " + m, "Écran" + " large " + m })
        {
            using var lecture = _base.NouveauContexte();
            var page = Page(new GestionCommerciale.Pages.Articles.IndexModel(lecture, new ArticleService(lecture), NullLogger<GestionCommerciale.Pages.Articles.IndexModel>.Instance) { SearchTerm = saisie });
            await page.OnGetAsync(CancellationToken.None);
            Assert.True(page.Articles.Count == 1, $"« {saisie} » : {page.Articles.Count} article(s)");
        }
    }

    [PostgresFact]
    public async Task Fournisseurs_ToLower_Contains_retrouve_un_nom_en_majuscules_accentuees()
    {
        var m = Marqueur();
        using (var db = _base.NouveauContexte())
        {
            db.Fournisseurs.Add(new Fournisseur { Nom = "ÉTABLISSEMENTS BEN SALAH " + m });
            await db.SaveChangesAsync();
        }

        foreach (var saisie in new[] { "établissements ben salah " + m.ToLowerInvariant(), "Établissements Ben Salah " + m })
        {
            using var lecture = _base.NouveauContexte();
            var page = Page(new GestionCommerciale.Pages.Fournisseurs.IndexModel(lecture, NullLogger<GestionCommerciale.Pages.Fournisseurs.IndexModel>.Instance) { SearchTerm = saisie });
            await page.OnGetAsync(null);
            Assert.True(page.Fournisseurs.Count == 1, $"« {saisie} » : {page.Fournisseurs.Count} fournisseur(s)");
        }
    }

    [PostgresFact]
    public async Task Bons_de_livraison_et_factures_Contains_retrouvent_numero_et_client_quelle_que_soit_la_casse()
    {
        var m = Marqueur();
        using (var db = _base.NouveauContexte())
        {
            var client = new Client { Code = "RB-" + Guid.NewGuid().ToString("N")[..8], Nom = "SOCIÉTÉ " + m };
            db.Clients.Add(client);
            await db.SaveChangesAsync();
            db.BonsLivraison.Add(new BonLivraison { Numero = "BL-" + m, ClientId = client.Id, Statut = StatutBonLivraison.Brouillon });
            db.Factures.Add(new Facture { Numero = "FAC-" + m, ClientId = client.Id, Statut = StatutFacture.Brouillon });
            await db.SaveChangesAsync();
        }

        foreach (var saisie in new[] { "bl-" + m.ToLowerInvariant(), "société " + m.ToLowerInvariant() })
        {
            using var lecture = _base.NouveauContexte();
            var page = new GestionCommerciale.Pages.BonsLivraison.IndexModel(lecture) { Recherche = saisie };
            await page.OnGetAsync();
            Assert.True(page.BonsLivraison.Count == 1, $"BL « {saisie} » : {page.BonsLivraison.Count}");
        }
        foreach (var saisie in new[] { "fac-" + m.ToLowerInvariant(), "société " + m.ToLowerInvariant() })
        {
            using var lecture = _base.NouveauContexte();
            var page = new GestionCommerciale.Pages.Factures.IndexModel(lecture) { Recherche = saisie };
            await page.OnGetAsync();
            Assert.True(page.Factures.Count == 1, $"Facture « {saisie} » : {page.Factures.Count}");
        }
    }

    [PostgresFact]
    public async Task Journal_Contains_retrouve_l_utilisateur_quelle_que_soit_la_casse()
    {
        var m = Marqueur();
        using (var db = _base.NouveauContexte())
        {
            db.Journal.Add(new JournalAction { Utilisateur = "Gérant." + m + "@exemple.tn", Action = "Test", Detail = "lot 7" });
            await db.SaveChangesAsync();
        }

        using var lecture = _base.NouveauContexte();
        var page = new GestionCommerciale.Pages.Journal.IndexModel(lecture) { Utilisateur = "GÉRANT." + m.ToLowerInvariant() };
        await page.OnGetAsync();
        Assert.Single(page.Lignes);
    }

    [PostgresFact]
    public async Task Comme_sous_SQL_Server_la_recherche_reste_sensible_aux_accents()
    {
        var m = Marqueur();
        using (var db = _base.NouveauContexte())
        {
            db.Clients.Add(new Client { Code = "RX-" + Guid.NewGuid().ToString("N")[..8], Nom = "École " + m });
            await db.SaveChangesAsync();
        }

        using var lecture = _base.NouveauContexte();
        var page = Page(new GestionCommerciale.Pages.Clients.IndexModel(lecture, NullLogger<GestionCommerciale.Pages.Clients.IndexModel>.Instance) { SearchTerm = "ecole " + m });
        await page.OnGetAsync(CancellationToken.None);
        Assert.Empty(page.Clients);
    }
}
