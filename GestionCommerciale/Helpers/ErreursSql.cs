using Npgsql;

namespace GestionCommerciale.Helpers
{
    /// <summary>
    /// Reconnaissance des erreurs de la base à traduire en message clair (au lieu d'une erreur 500). SEUL endroit du code qui connaît
    /// les codes d'erreur : PostgreSQL en production, SQLite pour les tests rapides (messages « UNIQUE/FOREIGN KEY constraint failed »).
    /// Prouvé sur un vrai PostgreSQL par PostgresErreursTests.
    /// </summary>
    public static class ErreursSql
    {
        /// <summary>Message affiché à la victime d'un interblocage : sa transaction est annulée, rien n'est enregistré, le numéro pris est rendu.</summary>
        public const string MessageInterblocage =
            "Une autre opération a été exécutée en même temps que la vôtre. Rien n'a été enregistré : recommencez.";

        /// <summary>Vrai si l'exception, ou l'une de ses exceptions internes, est un interblocage PostgreSQL (40P01).</summary>
        public static bool EstInterblocage(Exception? exception)
            => Postgres(exception)?.SqlState == PostgresErrorCodes.DeadlockDetected;

        /// <summary>
        /// Vrai si l'erreur vient de l'index unique <paramref name="nomIndex"/> (PostgreSQL : 23505 et nom de l'index ;
        /// SQLite des tests : « UNIQUE constraint failed: <paramref name="colonneSqlite"/> », sous la forme Table.Colonne).
        /// Une autre violation d'unicité (clé primaire, autre index) n'est PAS reconnue.
        /// </summary>
        public static bool EstDoublon(Exception? exception, string nomIndex, string colonneSqlite)
        {
            var pg = Postgres(exception);
            if (pg != null)
                return pg.SqlState == PostgresErrorCodes.UniqueViolation && string.Equals(pg.ConstraintName, nomIndex, StringComparison.Ordinal);

            return Sqlite(exception)?.Message.Contains("UNIQUE constraint failed: " + colonneSqlite, StringComparison.OrdinalIgnoreCase) == true;
        }

        /// <summary>Vrai si l'erreur vient d'une clé étrangère (PostgreSQL : 23503 ; SQLite des tests : « FOREIGN KEY constraint failed »).</summary>
        public static bool EstCleEtrangere(Exception? exception)
        {
            var pg = Postgres(exception);
            if (pg != null)
                return pg.SqlState == PostgresErrorCodes.ForeignKeyViolation;

            return Sqlite(exception)?.Message.Contains("FOREIGN KEY constraint failed", StringComparison.OrdinalIgnoreCase) == true;
        }

        private static PostgresException? Postgres(Exception? exception)
        {
            for (var e = exception; e != null; e = e.InnerException)
                if (e is PostgresException pg) return pg;
            return null;
        }

        // Par son nom : le projet principal ne dépend pas de SQLite, réservé aux tests.
        private static Exception? Sqlite(Exception? exception)
        {
            for (var e = exception; e != null; e = e.InnerException)
                if (e.GetType().Name == "SqliteException") return e;
            return null;
        }
    }
}
