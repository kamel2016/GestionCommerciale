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
    /// 3. S41 (accord explicite du propriétaire, 2026-12-23) : si Base__MigrationAuto vaut true (par défaut : la valeur de
    ///    Base__InitialisationAuto), une base qui contient DÉJÀ les tables de l'application reçoit au démarrage les scripts
    ///    docs/migrations/*.sql qui lui manquent, dans l'ordre de leur nom. Un script n'est lancé que si l'une de ses migrations
    ///    est absente de __EFMigrationsHistory ; chaque script est une transaction (tout ou rien) et chaque migration y est
    ///    protégée par « IF NOT EXISTS » : un second passage ne refait rien. En cas d'erreur, rien n'est modifié par ce script
    ///    et l'application ne démarre pas (l'hébergeur garde la version précédente en ligne). Mettre false pour revenir à
    ///    l'application manuelle (production chez un client, après sauvegarde).
    /// </summary>
    public static class BaseDeDonnees
    {
        public const string CleInitialisationAuto = "Base:InitialisationAuto";
        public const string CleMigrationAuto = "Base:MigrationAuto";
        private const string ScriptInitial = "000-initiale.sql";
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

        public enum Resultat { Initialisee, DejaRemplie, MiseAJour, TablesInconnues }

        /// <summary>Identifiants de migration EF cités par un script (« 20261223123904_S40TerrainPortail »).</summary>
        public static IReadOnlyList<string> Migrations(string script) =>
            System.Text.RegularExpressions.Regex.Matches(script, @"'(\d{14}_[A-Za-z0-9_]+)'", System.Text.RegularExpressions.RegexOptions.None, TimeSpan.FromSeconds(5)).Select(m => m.Groups[1].Value).Distinct().ToList();

        /// <summary>
        /// Applique les scripts si la base n'a aucune table ; sinon, si <paramref name="miseAJour"/>, applique les scripts de
        /// docs/migrations qui manquent. Toute erreur remonte (l'application ne démarre pas).
        /// </summary>
        public static async Task<Resultat> InitialiserSiVideAsync(string chaineConnexion, ILogger journal, CancellationToken arret = default, bool miseAJour = false)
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
                    if (!miseAJour)
                    {
                        journal.LogInformation("Initialisation automatique : la base contient déjà les tables de l'application, rien à faire.");
                        return Resultat.DejaRemplie;
                    }
                    return await MettreAJourAsync(connexion, journal, arret);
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

        private static async Task<Resultat> MettreAJourAsync(NpgsqlConnection connexion, ILogger journal, CancellationToken arret)
        {
            var appliquees = new HashSet<string>(StringComparer.Ordinal);
            await using (var lecture = new NpgsqlCommand("SELECT \"MigrationId\" FROM \"__EFMigrationsHistory\"", connexion))
            await using (var r = await lecture.ExecuteReaderAsync(arret))
                while (await r.ReadAsync(arret)) appliquees.Add(r.GetString(0));

            var nombre = 0;
            foreach (var (nom, contenu) in Scripts().Where(s => s.Nom != ScriptInitial))
            {
                var manquantes = Migrations(contenu).Where(m => !appliquees.Contains(m)).ToList();
                if (manquantes.Count == 0) continue;
                journal.LogInformation("Mise à jour de la base : application du script {Script} ({Migrations}).", nom, string.Join(", ", manquantes));
                await Executer(connexion, contenu, arret);
                foreach (var m in manquantes) appliquees.Add(m);
                nombre++;
            }
            if (nombre == 0)
            {
                journal.LogInformation("Mise à jour automatique : la base est déjà à jour, rien à faire.");
                return Resultat.DejaRemplie;
            }
            await connexion.ReloadTypesAsync(arret);
            journal.LogInformation("Mise à jour de la base terminée : {Nombre} script(s) appliqué(s).", nombre);
            return Resultat.MiseAJour;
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
