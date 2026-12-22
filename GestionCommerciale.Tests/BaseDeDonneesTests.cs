using GestionCommerciale.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Npgsql;

namespace GestionCommerciale.Tests;

public class BaseDeDonneesTests
{
    [Fact]
    public void S25_l_adresse_fournie_par_Render_est_convertie_au_format_Npgsql()
    {
        var b = new NpgsqlConnectionStringBuilder(BaseDeDonnees.NormaliserChaine(
            "postgresql://gc_user:mot%40de%3Apasse@dpg-abc123-a.frankfurt-postgres.render.com/gestioncommerciale?sslmode=require"));
        Assert.Equal("dpg-abc123-a.frankfurt-postgres.render.com", b.Host);
        Assert.Equal(5432, b.Port);                 // port absent de l'adresse : port PostgreSQL habituel
        Assert.Equal("gestioncommerciale", b.Database);
        Assert.Equal("gc_user", b.Username);
        Assert.Equal("mot@de:passe", b.Password);   // caractères spéciaux décodés
        Assert.Equal(SslMode.Require, b.SslMode);
    }

    [Fact]
    public void S25_adresse_interne_avec_port_et_schema_postgres()
    {
        var b = new NpgsqlConnectionStringBuilder(BaseDeDonnees.NormaliserChaine("postgres://u:p@dpg-abc123-a:6543/base"));
        Assert.Equal(("dpg-abc123-a", 6543, "base", "u", "p"), (b.Host, b.Port, b.Database, b.Username, b.Password));
    }

    [Fact]
    public void S25_une_chaine_au_format_Npgsql_est_rendue_telle_quelle()
    {
        const string chaine = "Host=localhost;Database=gc;Username=gc;Password=x";
        Assert.Same(chaine, BaseDeDonnees.NormaliserChaine(chaine));
    }

    [Fact]
    public void S25_les_scripts_embarques_sont_ceux_du_depot_dans_l_ordre_de_l_integration_continue()
    {
        var racine = AppContext.BaseDirectory;
        while (!File.Exists(Path.Combine(racine, "GestionCommerciale.sln"))) racine = Path.GetDirectoryName(racine)!;
        var attendus = new[] { Path.Combine(racine, "docs", "migration-postgresql-initiale.sql") }
            .Concat(Directory.GetFiles(Path.Combine(racine, "docs", "migrations"), "*.sql").OrderBy(f => Path.GetFileName(f), StringComparer.Ordinal))
            .Select(f => File.ReadAllText(f).TrimStart('\uFEFF'))
            .ToList();

        var scripts = BaseDeDonnees.Scripts();

        Assert.Equal("000-initiale.sql", scripts[0].Nom);
        Assert.Equal(attendus, scripts.Select(s => s.Contenu.TrimStart('\uFEFF')));
    }
}

public class BaseDeDonneesPostgresTests : IClassFixture<BasePostgresJetableFixture>
{
    private readonly BasePostgresJetableFixture _base;
    public BaseDeDonneesPostgresTests(BasePostgresJetableFixture b) => _base = b;

    [PostgresFact]
    [Trait("Category", "Postgres")]
    public async Task S25_une_base_vide_recoit_toutes_les_migrations_puis_n_est_plus_touchee()
    {
        _base.AssurerBaseVide();

        Assert.Equal(BaseDeDonnees.Resultat.Initialisee,
            await BaseDeDonnees.InitialiserSiVideAsync(_base.ChaineConnexion, NullLogger.Instance));

        await using (var contexte = _base.NouveauContexte())
        {
            // Aucune migration du code ne manque : les scripts relus produisent exactement le schéma attendu.
            Assert.Empty(await contexte.Database.GetPendingMigrationsAsync());
            Assert.Equal(contexte.Database.GetMigrations(), await contexte.Database.GetAppliedMigrationsAsync());
            Assert.Equal(4, await contexte.TauxTva.CountAsync());   // taux 0 / 7 / 13 / 19 présents

            // Écriture dans la même session que l'initialisation : constaté au conteneur, la première écriture d'un texte
            // échouait (« The NpgsqlDbType 'Citext' isn't present ») tant que la liste des types n'était pas relue.
            contexte.Categories.Add(new GestionCommerciale.Models.Category { Code = "S25", Name = "Écriture après initialisation" });
            await contexte.SaveChangesAsync();
        }

        // Deuxième démarrage : rien n'est rejoué.
        Assert.Equal(BaseDeDonnees.Resultat.DejaRemplie,
            await BaseDeDonnees.InitialiserSiVideAsync(_base.ChaineConnexion, NullLogger.Instance));
    }
}

public class BaseDeDonneesEtrangerePostgresTests : IClassFixture<BasePostgresJetableFixture>
{
    private readonly BasePostgresJetableFixture _base;
    public BaseDeDonneesEtrangerePostgresTests(BasePostgresJetableFixture b) => _base = b;

    [PostgresFact]
    [Trait("Category", "Postgres")]
    public async Task S25_une_base_qui_contient_d_autres_tables_n_est_jamais_modifiee()
    {
        _base.AssurerBaseVide();
        await using (var c = new NpgsqlConnection(_base.ChaineConnexion))
        {
            await c.OpenAsync();
            await new NpgsqlCommand("CREATE TABLE autre_application (id int)", c).ExecuteNonQueryAsync();
        }

        Assert.Equal(BaseDeDonnees.Resultat.TablesInconnues,
            await BaseDeDonnees.InitialiserSiVideAsync(_base.ChaineConnexion, NullLogger.Instance));

        await using var v = new NpgsqlConnection(_base.ChaineConnexion);
        await v.OpenAsync();
        var tables = (long)(await new NpgsqlCommand("SELECT count(*) FROM information_schema.tables WHERE table_schema = 'public'", v).ExecuteScalarAsync())!;
        Assert.Equal(1, tables);
    }
}
