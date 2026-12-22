using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace GestionCommerciale.Tests;

/// <summary>
/// Passage à PostgreSQL, lot 5 : la base jetable est construite par la migration initiale (pas par EnsureCreated).
/// On vérifie qu'elle est la seule appliquée, qu'il n'en reste aucune en attente, et que les précisions décimales
/// décidées au lot 5 sont bien celles de la base. Seulement avec GC_TESTS_POSTGRES=1.
/// </summary>
[Trait("Category", "Postgres")]
public class PostgresMigrationTests : IClassFixture<BasePostgresJetableFixture>
{
    private readonly BasePostgresJetableFixture _base;

    public PostgresMigrationTests(BasePostgresJetableFixture baseJetable)
    {
        _base = baseJetable;
        _base.AssurerBase();
    }

    [PostgresFact]
    public async Task La_base_est_construite_par_la_migration_initiale_puis_les_suivantes_et_rien_n_est_en_attente()
    {
        using var db = _base.NouveauContexte();
        var appliquees = (await db.Database.GetAppliedMigrationsAsync()).ToList();
        // La première est toujours la migration initiale PostgreSQL ; les suivantes viennent des sprints (S19…), dans l'ordre.
        Assert.EndsWith("_PostgreSqlInitiale", appliquees[0]);
        Assert.Equal(db.Database.GetMigrations().ToList(), appliquees);
        Assert.Empty(await db.Database.GetPendingMigrationsAsync());
    }

    [PostgresTheory]
    [InlineData("LignesFacture", "Quantite", 3)]
    [InlineData("BonsReception", "MontantRetenueSource", 3)]
    [InlineData("BonsReception", "TauxRetenueSource", 2)]
    [InlineData("TauxTva", "Taux", 2)]
    public async Task Les_decimaux_ont_la_precision_decidee(string table, string colonne, int echelle)
    {
        await using var connexion = new NpgsqlConnection(_base.ChaineConnexion);
        await connexion.OpenAsync();
        await using var commande = new NpgsqlCommand(
            "SELECT numeric_precision, numeric_scale FROM information_schema.columns WHERE table_name = @t AND column_name = @c", connexion);
        commande.Parameters.AddWithValue("t", table);
        commande.Parameters.AddWithValue("c", colonne);
        await using var lecteur = await commande.ExecuteReaderAsync();
        Assert.True(await lecteur.ReadAsync(), $"Colonne {table}.{colonne} introuvable");
        Assert.Equal(18, lecteur.GetInt32(0));
        Assert.Equal(echelle, lecteur.GetInt32(1));
    }
}
