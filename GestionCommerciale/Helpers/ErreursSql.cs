using Microsoft.Data.SqlClient;

namespace GestionCommerciale.Helpers
{
    /// <summary>Reconnaissance des erreurs SQL Server à traduire en message clair (au lieu d'une erreur 500).</summary>
    public static class ErreursSql
    {
        /// <summary>Message affiché à la victime d'un interblocage : sa transaction est annulée, rien n'est enregistré, le numéro pris est rendu.</summary>
        public const string MessageInterblocage =
            "Une autre opération a été exécutée en même temps que la vôtre. Rien n'a été enregistré : recommencez.";

        /// <summary>Vrai si l'exception, ou l'une de ses exceptions internes, est l'erreur SQL Server 1205 (victime d'un interblocage).</summary>
        public static bool EstInterblocage(Exception? exception)
        {
            for (var e = exception; e != null; e = e.InnerException)
                if (e is SqlException sql && sql.Number == 1205) return true;
            return false;
        }
    }
}
