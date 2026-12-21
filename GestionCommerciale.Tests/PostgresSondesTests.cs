using GestionCommerciale.Models;
using GestionCommerciale.Services;
using Npgsql;
using Microsoft.EntityFrameworkCore;
using Xunit.Abstractions;

namespace GestionCommerciale.Tests;

/// <summary>
/// SONDES sur un vrai PostgreSQL (base jetable créée par Migrate()), portées des sondes SQL Server (lot 6). Elles ne testent
/// PAS le service : elles CONSTATENT les codes d'erreur réels de PostgreSQL (23505 doublon, 23503 clé étrangère) et le nom de
/// la contrainte, et vérifient que les détecteurs (ArticleService, ClientService, via Helpers/ErreursSql) y réagissent.
/// La sonde S0b (empreinte du schéma SQL Server reconstruit par 32 migrations) n'a plus d'objet : voir PostgresMigrationTests.
/// Les valeurs observées sont écrites dans la sortie du test.
/// </summary>
[Trait("Category", "Postgres")]
public class PostgresSondesTests : IClassFixture<BasePostgresJetableFixture>
{
    private readonly BasePostgresJetableFixture _base;
    private readonly ITestOutputHelper _sortie;

    public PostgresSondesTests(BasePostgresJetableFixture baseJetable, ITestOutputHelper sortie)
    {
        _base = baseJetable;
        _sortie = sortie;
    }

    private static string Unique(string prefixe) => prefixe + "-" + Guid.NewGuid().ToString("N")[..10];

    private void Journal(string sonde, PostgresException sql)
        => _sortie.WriteLine($"[{sonde}] SqlState = {sql.SqlState} | Contrainte = {sql.ConstraintName} | Message = {sql.MessageText}");

    [PostgresFact]
    public void S0_la_base_jetable_est_creee_par_Migrate_et_les_garde_fous_refusent_une_mauvaise_cible()
    {
        _base.AssurerBase();

        // Garde-fous : mauvaise machine, mauvais nom, base de développement, base système.
        Assert.Throws<InvalidOperationException>(() => BasePostgresJetableFixture.ControlerCible(
            "Host=serveur-distant;Database=gestioncommerciale_test_abc;Username=x"));
        Assert.Throws<InvalidOperationException>(() => BasePostgresJetableFixture.ControlerCible(
            "Host=localhost;Database=gestioncommerciale;Username=x"));
        Assert.Throws<InvalidOperationException>(() => BasePostgresJetableFixture.ControlerCible(
            "Host=localhost;Database=postgres;Username=x"));
        BasePostgresJetableFixture.ControlerCible(_base.ChaineConnexion); // la vraie cible jetable est acceptée

        using var contexte = _base.NouveauContexte();
        var indexes = contexte.Database.SqlQueryRaw<string>(
            "SELECT indexdef AS \"Value\" FROM pg_indexes WHERE tablename = 'Articles' ORDER BY indexname").ToList();
        _sortie.WriteLine("[S0] base : " + _base.NomBase);
        foreach (var ligne in indexes) _sortie.WriteLine("[S0] index Articles : " + ligne);

        Assert.Contains(indexes, l => l.StartsWith("CREATE UNIQUE INDEX \"IX_Articles_Reference\""));
        Assert.Contains(indexes, l => l.StartsWith("CREATE UNIQUE INDEX \"IX_Articles_CodeBarre\"") && l.Contains("WHERE (\"CodeBarre\" IS NOT NULL)"));
    }

    [PostgresFact]
    public async Task S1_un_doublon_de_reference_donne_l_erreur_23505_avec_le_nom_de_l_index()
    {
        _base.AssurerBase();
        var reference = Unique("S1");
        using (var premier = _base.NouveauContexte())
        {
            premier.Articles.Add(new Article { Reference = reference, Libelle = "Premier" });
            await premier.SaveChangesAsync();
        }

        using var second = _base.NouveauContexte();
        second.Articles.Add(new Article { Reference = reference, Libelle = "Doublon" });
        var exception = await Assert.ThrowsAsync<DbUpdateException>(() => second.SaveChangesAsync());

        var sql = BasePostgresJetableFixture.ExtrairePostgresException(exception);
        Assert.NotNull(sql);
        Journal("S1", sql!);
        Assert.Equal(PostgresErrorCodes.UniqueViolation, sql.SqlState);
        Assert.Equal("IX_Articles_Reference", sql.ConstraintName);
        Assert.True(ArticleService.EstViolationIndexReference(exception));
        Assert.Equal("Reference", ArticleService.ChampEnViolationIndexUnique(exception));
    }

    [PostgresFact]
    public async Task S1b_la_collation_rend_l_unicite_insensible_a_la_casse()
    {
        _base.AssurerBase();
        var reference = Unique("S1B");
        using (var premier = _base.NouveauContexte())
        {
            premier.Articles.Add(new Article { Reference = reference.ToUpperInvariant(), Libelle = "Premier" });
            await premier.SaveChangesAsync();
        }

        using var second = _base.NouveauContexte();
        second.Articles.Add(new Article { Reference = reference.ToLowerInvariant(), Libelle = "Même référence, autre casse" });
        var exception = await Assert.ThrowsAsync<DbUpdateException>(() => second.SaveChangesAsync());

        var sql = BasePostgresJetableFixture.ExtrairePostgresException(exception)!;
        Journal("S1b", sql);
        Assert.Equal(PostgresErrorCodes.UniqueViolation, sql.SqlState);
        Assert.Equal("IX_Articles_Reference", sql.ConstraintName);
    }

    [PostgresFact]
    public async Task S2_une_violation_de_cle_primaire_donne_23505_sur_PK_Articles_et_n_est_pas_prise_pour_un_doublon_de_reference()
    {
        _base.AssurerBase();
        int idExistant;
        using (var premier = _base.NouveauContexte())
        {
            var article = new Article { Reference = Unique("S2"), Libelle = "Existant" };
            premier.Articles.Add(article);
            await premier.SaveChangesAsync();
            idExistant = article.ID;
        }

        using var second = _base.NouveauContexte();
        // PostgreSQL (GENERATED BY DEFAULT) accepte un identifiant imposé sans option de session.
        {
            second.Articles.Add(new Article { ID = idExistant, Reference = Unique("S2-AUTRE"), Libelle = "Même clé primaire" });
            var exception = await Assert.ThrowsAsync<DbUpdateException>(() => second.SaveChangesAsync());

            var sql = BasePostgresJetableFixture.ExtrairePostgresException(exception)!;
            Journal("S2", sql);
            Assert.Equal(PostgresErrorCodes.UniqueViolation, sql.SqlState);
            Assert.Equal("PK_Articles", sql.ConstraintName);
            Assert.False(ArticleService.EstViolationIndexReference(exception));   // le nom de l'index de référence n'y figure pas
            Assert.Null(ArticleService.ChampEnViolationIndexUnique(exception));    // ni celui du code-barres : aucun index unique en cause
            Assert.False(ClientService.EstViolationIndexCode(exception));
        }
    }

    [PostgresFact]
    public async Task S3_une_categorie_inexistante_donne_l_erreur_23503_de_cle_etrangere()
    {
        _base.AssurerBase();
        using var contexte = _base.NouveauContexte();
        contexte.Articles.Add(new Article { Reference = Unique("S3"), Libelle = "Catégorie fantôme", CategoryId = 987654 });

        var exception = await Assert.ThrowsAsync<DbUpdateException>(() => contexte.SaveChangesAsync());

        var sql = BasePostgresJetableFixture.ExtrairePostgresException(exception)!;
        Journal("S3", sql);
        Assert.Equal(PostgresErrorCodes.ForeignKeyViolation, sql.SqlState);
        Assert.Equal("FK_Articles_Categories_CategoryId", sql.ConstraintName);
        Assert.True(ClientService.EstViolationCleEtrangere(exception));
        Assert.False(ArticleService.EstViolationIndexReference(exception));
    }
}
