using System.Reflection;
using System.Text;
using Npgsql;

namespace GestionCommerciale.Infrastructure
{
    /// <summary>
    /// S25 : hébergement sur Render (Blueprint render.yaml).
    /// 1. Render fournit l'adresse de la base sous forme d'URL (postgresql://utilisateur:motdepasse@hote:port/base) ;
    ///    Npgsql attend la forme « Host=…;Database=… ». <see cref="NormaliserChaine"/> accepte les deux.
    /// 2. Une base Render neuve est vide. Si (et seulement si) Base__InitialisationAuto vaut true, l'application y applique
    ///    au démarrage les scripts SQL du dépôt déjà relus (docs/migration-postgresql-initiale.sql puis docs/migrations/*.sql,
    ///    dans l'ordre de leur nom : exactement ce que fait l'intégration continue), et UNIQUEMENT si la base ne contient
    ///    aucune table. Une base qui contient déjà des tables n'est jamais modifiée : les migrations suivantes restent
    ///    appliquées à la main après relecture et sauvegarde (règle du dépôt).
    /// </summary>
    public static class BaseDeDonnees
    {
        public const string CleInitialisationAuto = "Base:InitialisationAuto";
        private const string PrefixeRessource = "GestionCommerciale.ScriptsSql.";
        private const long CleVerrou = 7_310_250_001; // verrou PostgreSQL : deux démarrages simultanés n'initialisent qu'une fois

        /// <summary>Convertit une URL postgres:// ou postgresql:// en chaîne Npgsql ; toute autre chaîne est rendue telle quelle.</summary>
        public static string NormaliserChaine(string chaine)
        {
            var texte = chaine.Trim();
            if (!texte.StartsWith("postgres://", StringComparison.OrdinalIgnoreCase) &&
                !texte.StartsWith("postgresql://", StringComparison.OrdinalIgnoreCase))
                return chaine;

            var uri = new Uri(texte);
            var identite = uri.UserInfo.Split(':', 2);
            var b = new NpgsqlConnectionStringBuilder
            {
                Host = uri.Host,
                Port = uri.Port > 0 ? uri.Port : 5432,
                Database = Uri.UnescapeDataString(uri.AbsolutePath.TrimStart('/')),
                Username = Uri.UnescapeDataString(identite[0]),
            };
            if (identite.Length > 1) b.Password = Uri.UnescapeDataString(identite[1]);

            foreach (var parametre in uri.Query.TrimStart('?').Split('&', StringSplitOptions.RemoveEmptyEntries))
            {
                var morceaux = parametre.Split('=', 2);
                if (morceaux.Length == 2 && morceaux[0].Equals("sslmode", StringComparison.OrdinalIgnoreCase) &&
                    Enum.TryParse<SslMode>(morceaux[1].Replace("-", ""), ignoreCase: true, out var mode))
                    b.SslMode = mode;
            }
            return b.ConnectionString;
        }

        /// <summary>Scripts embarqués dans l'application, dans l'ordre d'application.</summary>
        public static IReadOnlyList<(string Nom, string Contenu)> Scripts()
        {
            var assembly = typeof(BaseDeDonnees).Assembly;
            return assembly.GetManifestResourceNames()
                .Where(n => n.StartsWith(PrefixeRessource, StringComparison.Ordinal))
                .OrderBy(n => n, StringComparer.Ordinal)   // « 000-initiale » d'abord, puis S19, S20… par nom
                .Select(n => (n[PrefixeRessource.Length..], Lire(assembly, n)))
                .ToList();
        }

        private static string Lire(Assembly assembly, string nom)
        {
            using var flux = assembly.GetManifestResourceStream(nom)!;
            using var lecteur = new StreamReader(flux, Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
            return lecteur.ReadToEnd();
        }

        public enum Resultat { Initialisee, DejaRemplie, TablesInconnues }

        /// <summary>Applique les scripts si la base n'a aucune table. Toute erreur remonte (l'application ne démarre pas).</summary>
        public static async Task<Resultat> InitialiserSiVideAsync(string chaineConnexion, ILogger journal, CancellationToken arret = default)
        {
            await using var connexion = new NpgsqlConnection(chaineConnexion);
            await connexion.OpenAsync(arret);
            await Executer(connexion, $"SELECT pg_advisory_lock({CleVerrou})", arret);
            try
            {
                var tables = await Compter(connexion, "SELECT count(*) FROM information_schema.tables WHERE table_schema = 'public'", arret);
                if (tables > 0)
                {
                    var historique = await Compter(connexion,
                        "SELECT count(*) FROM information_schema.tables WHERE table_schema = 'public' AND table_name = '__EFMigrationsHistory'", arret);
                    if (historique == 0)
                    {
                        journal.LogWarning("Initialisation automatique ignorée : la base contient {Tables} table(s) qui ne viennent pas de cette application. Rien n'a été modifié.", tables);
                        return Resultat.TablesInconnues;
                    }
                    journal.LogInformation("Initialisation automatique : la base contient déjà les tables de l'application, rien à faire.");
                    return Resultat.DejaRemplie;
                }

                foreach (var (nom, contenu) in Scripts())
                {
                    journal.LogInformation("Initialisation de la base : application du script {Script}.", nom);
                    await Executer(connexion, contenu, arret);
                }
                // Les scripts créent l'extension citext : la liste des types connue des connexions (partagée par toutes celles qui
                // utilisent cette chaîne, y compris EF) date d'avant ; sans relecture, la première écriture d'un texte échouait.
                await connexion.ReloadTypesAsync(arret);
                journal.LogInformation("Initialisation de la base terminée.");
                return Resultat.Initialisee;
            }
            finally
            {
                await Executer(connexion, $"SELECT pg_advisory_unlock({CleVerrou})", CancellationToken.None);
            }
        }

        private static async Task Executer(NpgsqlConnection connexion, string sql, CancellationToken arret)
        {
            await using var commande = new NpgsqlCommand(sql, connexion) { CommandTimeout = 300 };
            await commande.ExecuteNonQueryAsync(arret);
        }

        private static async Task<long> Compter(NpgsqlConnection connexion, string sql, CancellationToken arret)
        {
            await using var commande = new NpgsqlCommand(sql, connexion);
            return Convert.ToInt64(await commande.ExecuteScalarAsync(arret));
        }
    }
}
