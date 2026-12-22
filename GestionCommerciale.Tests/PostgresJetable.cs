using GestionCommerciale.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Npgsql;

namespace GestionCommerciale.Tests;

/// <summary>
/// Tests qui s'exécutent sur un VRAI PostgreSQL, dans une base jetable créée puis supprimée par les tests.
/// Ils ne tournent que si la variable d'environnement GC_TESTS_POSTGRES vaut 1 ; sinon ils sont signalés « ignorés »
/// et la suite par défaut n'est pas affectée. Exemple : GC_TESTS_POSTGRES=1 dotnet test --filter "Category=Postgres".
/// Variables facultatives : GC_TEST_POSTGRES_HOST (localhost par défaut), GC_TEST_POSTGRES_USER (postgres par défaut),
/// GC_TEST_POSTGRES_PASSWORD (aucun mot de passe dans le dépôt).
/// </summary>
public sealed class PostgresFactAttribute : FactAttribute
{
    public const string VariableActivation = "GC_TESTS_POSTGRES";
    public PostgresFactAttribute()
    {
        if (Environment.GetEnvironmentVariable(VariableActivation) != "1")
            Skip = $"Test PostgreSQL ignoré : définir {VariableActivation}=1 (serveur local requis ; base jetable " +
                   $"{BasePostgresJetableFixture.PrefixeBase}*, jamais la base de développement).";
    }
}

/// <summary>Même règle que <see cref="PostgresFactAttribute"/>, pour un test à plusieurs jeux de données.</summary>
public sealed class PostgresTheoryAttribute : TheoryAttribute
{
    public PostgresTheoryAttribute()
    {
        if (Environment.GetEnvironmentVariable(PostgresFactAttribute.VariableActivation) != "1")
            Skip = new PostgresFactAttribute().Skip;
    }
}

/// <summary>
/// Crée UNE base jetable par classe de tests et la supprime à la fin.
/// Le schéma est créé par la VRAIE migration (Migrate()), la même que celle qui sera appliquée en production :
/// les tests vérifient donc aussi le script de docs/migration-postgresql-initiale.sql (accord de l'utilisateur du 2026-12-21).
/// GARDE-FOUS (vérifiés AVANT toute connexion, y compris avant la suppression) :
///   1. le serveur doit être local (localhost, 127.0.0.1 ou ::1) : toute autre adresse est refusée ;
///   2. le nom de la base doit commencer par « gestioncommerciale_test_ ».
/// La chaîne de connexion est construite ICI : appsettings.json (base de développement) n'est jamais lu.
/// </summary>
public sealed class BasePostgresJetableFixture : IDisposable
{
    public const string PrefixeBase = "gestioncommerciale_test_";
    private static readonly string[] HotesLocaux = { "localhost", "127.0.0.1", "::1" };
    private readonly object _verrou = new();
    private bool _creee;

    public string NomBase { get; } = PrefixeBase + Guid.NewGuid().ToString("N");
    public string ChaineConnexion { get; }

    public BasePostgresJetableFixture()
    {
        // Le constructeur ne se connecte à rien : xUnit l'appelle même quand tous les tests sont ignorés.
        var hote = Environment.GetEnvironmentVariable("GC_TEST_POSTGRES_HOST");
        var utilisateur = Environment.GetEnvironmentVariable("GC_TEST_POSTGRES_USER");
        var builder = new NpgsqlConnectionStringBuilder
        {
            Host = string.IsNullOrWhiteSpace(hote) ? "localhost" : hote,
            Database = NomBase,
            Username = string.IsNullOrWhiteSpace(utilisateur) ? "postgres" : utilisateur,
            Password = Environment.GetEnvironmentVariable("GC_TEST_POSTGRES_PASSWORD"),
            IncludeErrorDetail = true,
        };
        ChaineConnexion = builder.ConnectionString;
    }

    /// <summary>Refuse toute cible qui n'est pas locale ou dont la base n'a pas le préfixe jetable.</summary>
    public static void ControlerCible(string chaineConnexion)
    {
        var b = new NpgsqlConnectionStringBuilder(chaineConnexion);

        if (b.Host == null || !HotesLocaux.Contains(b.Host, StringComparer.OrdinalIgnoreCase))
            throw new InvalidOperationException(
                $"Refus : la chaîne de connexion ne pointe pas sur un serveur local (« {b.Host} »). Les tests PostgreSQL n'utilisent qu'un serveur local.");

        if (b.Database == null || !b.Database.StartsWith(PrefixeBase, StringComparison.Ordinal))
            throw new InvalidOperationException(
                $"Refus : la base « {b.Database} » n'a pas le préfixe {PrefixeBase} (base jetable obligatoire).");
    }

    /// <summary>Crée la base au premier appel. Si la création échoue, l'exception remonte telle quelle.</summary>
    public void AssurerBase()
    {
        lock (_verrou)
        {
            if (_creee) return;
            ControlerCible(ChaineConnexion);
            _creee = true; // même en cas d'échec : Dispose tentera de supprimer la base jetable
            using var contexte = NouveauContexte();
            contexte.Database.Migrate();
        }
    }

    /// <summary>S25 : crée la base jetable SANS aucune table (comme une base Render neuve).</summary>
    public void AssurerBaseVide()
    {
        lock (_verrou)
        {
            if (_creee) return;
            ControlerCible(ChaineConnexion);
            _creee = true;
            using var contexte = NouveauContexte();
            Microsoft.EntityFrameworkCore.Infrastructure.AccessorExtensions
                .GetService<Microsoft.EntityFrameworkCore.Storage.IRelationalDatabaseCreator>(contexte.Database).Create();
        }
    }

    public ApplicationDbContext NouveauContexte(params IInterceptor[] intercepteurs)
    {
        ControlerCible(ChaineConnexion);
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseNpgsql(ChaineConnexion)
            .AddInterceptors(intercepteurs)
            .Options;
        return new ApplicationDbContext(options);
    }

    public void Dispose()
    {
        if (!_creee) return;
        ControlerCible(ChaineConnexion);   // jamais de suppression sans les deux garde-fous
        try
        {
            NpgsqlConnection.ClearAllPools();
            using var contexte = NouveauContexte();
            contexte.Database.EnsureDeleted();
        }
        catch
        {
            // La base jetable pourrait rester : son nom (gestioncommerciale_test_*) permet de la retrouver et de la supprimer à la main.
        }
    }

    /// <summary>Retrouve la PostgresException réelle dans une exception d'enregistrement EF.</summary>
    public static PostgresException? ExtrairePostgresException(Exception exception)
    {
        for (Exception? e = exception; e != null; e = e.InnerException)
            if (e is PostgresException pg) return pg;
        return null;
    }
}
