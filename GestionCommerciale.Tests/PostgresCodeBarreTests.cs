using GestionCommerciale.Models;
using GestionCommerciale.Services;
using GestionCommerciale.Services.Interface;
using Microsoft.EntityFrameworkCore;
using Xunit.Abstractions;

namespace GestionCommerciale.Tests;

/// <summary>
/// S6 : index unique filtré sur Articles.CodeBarre sur un VRAI PostgreSQL (base jetable créée par Migrate()), porté des tests
/// SQL Server (lot 6). Les codes d'erreur et contraintes réels sont écrits dans la sortie du test.
/// </summary>
[Trait("Category", "Postgres")]
public class PostgresCodeBarreTests : IClassFixture<BasePostgresJetableFixture>
{
    private readonly BasePostgresJetableFixture _base;
    private readonly ITestOutputHelper _sortie;

    public PostgresCodeBarreTests(BasePostgresJetableFixture baseJetable, ITestOutputHelper sortie)
    {
        _base = baseJetable;
        _sortie = sortie;
    }

    private static string Unique(string prefixe) => prefixe + "-" + Guid.NewGuid().ToString("N")[..10];

    private static Article Saisie(string reference, string? codeBarre = null) => new()
    {
        Reference = reference, Libelle = "S6", Unite = "Pièce", TauxTVA = 19m, EstActif = true, CodeBarre = codeBarre
    };

    private void Journal(string cas, Npgsql.PostgresException sql)
        => _sortie.WriteLine($"[{cas}] SqlState = {sql.SqlState} | Contrainte = {sql.ConstraintName} | Message = {sql.MessageText}");

    private static void AssertDoublonCodeBarre(Npgsql.PostgresException sql)
    {
        Assert.Equal(Npgsql.PostgresErrorCodes.UniqueViolation, sql.SqlState);
        Assert.Equal("IX_Articles_CodeBarre", sql.ConstraintName);
    }

    private async Task InsererAsync(string reference, string? codeBarre)
    {
        using var contexte = _base.NouveauContexte();
        contexte.Articles.Add(new Article { Reference = reference, Libelle = "Existant", CodeBarre = codeBarre });
        await contexte.SaveChangesAsync();
    }

    /// <summary>Insère un article avec ce code-barres et renvoie la PostgresException du refus (si refus).</summary>
    private async Task<(DbUpdateException Exception, Npgsql.PostgresException Sql)> InsererEnDoublonAsync(string premier, string second)
    {
        await InsererAsync(Unique("S6-A"), premier);
        using var contexte = _base.NouveauContexte();
        contexte.Articles.Add(new Article { Reference = Unique("S6-B"), Libelle = "Doublon", CodeBarre = second });
        var exception = await Assert.ThrowsAsync<DbUpdateException>(() => contexte.SaveChangesAsync());
        return (exception, BasePostgresJetableFixture.ExtrairePostgresException(exception)!);
    }

    [PostgresFact]
    public void S6a_l_index_reel_est_unique_et_filtre_sur_CodeBarre_non_NULL()
    {
        _base.AssurerBase();
        using var contexte = _base.NouveauContexte();

        var lignes = contexte.Database.SqlQueryRaw<string>(
            "SELECT indexdef AS \"Value\" FROM pg_indexes WHERE tablename = 'Articles' AND indexname = 'IX_Articles_CodeBarre'").ToList();

        var ligne = Assert.Single(lignes);
        _sortie.WriteLine("[S6a] " + ligne);
        Assert.StartsWith("CREATE UNIQUE INDEX \"IX_Articles_CodeBarre\"", ligne);
        Assert.Contains("WHERE (\"CodeBarre\" IS NOT NULL)", ligne);
    }

    [PostgresFact]
    public async Task S6b_un_doublon_de_code_barres_donne_23505_avec_le_nom_de_l_index_et_la_detection_nomme_CodeBarre()
    {
        _base.AssurerBase();
        var code = Unique("CB");

        var (exception, sql) = await InsererEnDoublonAsync(code, code);

        Journal("S6b", sql);
        AssertDoublonCodeBarre(sql);
        Assert.Equal("CodeBarre", ArticleService.ChampEnViolationIndexUnique(exception));
        Assert.False(ArticleService.EstViolationIndexReference(exception));
    }

    [PostgresFact]
    public async Task S6c_plusieurs_articles_sans_code_barres_NULL_sont_acceptes()
    {
        _base.AssurerBase();

        await InsererAsync(Unique("S6-N1"), null);
        await InsererAsync(Unique("S6-N2"), null);
        await InsererAsync(Unique("S6-N3"), null);

        using var contexte = _base.NouveauContexte();
        Assert.True(await contexte.Articles.CountAsync(a => a.CodeBarre == null) >= 3);
    }

    [PostgresFact]
    public async Task S6d_la_collation_rend_l_unicite_du_code_barres_insensible_a_la_casse()
    {
        _base.AssurerBase();
        var code = Unique("Abc");

        var (_, sql) = await InsererEnDoublonAsync(code.ToUpperInvariant(), code.ToLowerInvariant());

        Journal("S6d", sql);
        AssertDoublonCodeBarre(sql);
    }

    [PostgresFact]
    public async Task S6e_un_espace_en_fin_de_valeur_est_refuse_par_le_service_meme_si_PostgreSQL_le_distingue()
    {
        // DIFFÉRENCE avec SQL Server : SQL Server ignorait les espaces de fin dans l'index ; PostgreSQL (citext) les compte.
        // Sans conséquence : le service retire les espaces (ArticleValidation.Normaliser) et compare après Trim().
        _base.AssurerBase();
        var code = Unique("Esp");
        await InsererAsync(Unique("S6-E1"), code);

        using (var direct = _base.NouveauContexte())   // constat sur la base seule
        {
            direct.Articles.Add(new Article { Reference = Unique("S6-E2"), Libelle = "Espace de fin", CodeBarre = code + " " });
            await direct.SaveChangesAsync();
        }

        using var contexte = _base.NouveauContexte();   // par le service : refusé
        var resultat = await new ArticleService(contexte).CreerAsync(Saisie(Unique("S6-E3"), code + " "));
        Assert.False(resultat.Succes);
        Assert.Equal("CodeBarre", Assert.Single(resultat.Erreurs).Champ);
    }

    [PostgresFact]
    public async Task S6f_deux_chaines_vides_sont_un_doublon_pour_l_index_le_service_ne_les_ecrit_jamais()
    {
        // Constat qui justifie N1 : le filtre n'exclut que NULL, pas les chaînes vides.
        _base.AssurerBase();

        var (_, sql) = await InsererEnDoublonAsync(string.Empty, string.Empty);

        Journal("S6f", sql);
        AssertDoublonCodeBarre(sql);
    }

    [PostgresFact]
    public async Task S6g_creation_doublon_de_code_barres_simultane_donne_une_erreur_sur_CodeBarre()
    {
        _base.AssurerBase();
        var code = Unique("CB-CREA");
        var reference = Unique("S6G");
        var course = new ActionAvantEnregistrement();
        using var contexte = _base.NouveauContexte(course);
        course.Action = async () =>
        {
            using var autre = _base.NouveauContexte();
            autre.Articles.Add(new Article { Reference = Unique("S6G-1ER"), Libelle = "Arrivé en premier", CodeBarre = code });
            await autre.SaveChangesAsync();
        };

        var resultat = await new ArticleService(contexte).CreerAsync(Saisie(reference, code));   // ne doit pas lever d'exception

        Assert.False(resultat.Succes);
        var erreur = Assert.Single(resultat.Erreurs);
        Assert.Equal("CodeBarre", erreur.Champ);
        Assert.Equal("Ce code-barres existe déjà.", erreur.Message);
        using var releve = _base.NouveauContexte();
        Assert.Equal(0, await releve.Articles.CountAsync(a => a.Reference == reference));
    }

    [PostgresFact]
    public async Task S6h_modification_doublon_de_code_barres_simultane_donne_une_erreur_sur_CodeBarre()
    {
        _base.AssurerBase();
        var reference = Unique("S6H");
        var code = Unique("CB-MOD");
        await InsererAsync(reference, null);
        using var lecture = _base.NouveauContexte();
        var id = (await lecture.Articles.AsNoTracking().SingleAsync(a => a.Reference == reference)).ID;
        var course = new ActionAvantEnregistrement();
        using var contexte = _base.NouveauContexte(course);
        course.Action = async () =>
        {
            using var autre = _base.NouveauContexte();
            autre.Articles.Add(new Article { Reference = Unique("S6H-1ER"), Libelle = "Arrivé en premier", CodeBarre = code });
            await autre.SaveChangesAsync();
        };

        var resultat = await new ArticleService(contexte).ModifierAsync(id, Saisie(reference, code));   // ne doit pas lever d'exception

        Assert.False(resultat.Succes);
        var erreur = Assert.Single(resultat.Erreurs);
        Assert.Equal("CodeBarre", erreur.Champ);
        using var releve = _base.NouveauContexte();
        Assert.Null((await releve.Articles.AsNoTracking().SingleAsync(a => a.ID == id)).CodeBarre);   // inchangé
    }
}
