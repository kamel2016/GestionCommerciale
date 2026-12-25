using System.Text.RegularExpressions;
using GestionCommerciale.Models;

namespace GestionCommerciale.Helpers
{
    /// <summary>
    /// Règles de validation des clients, centralisées pour Create et Edit.
    /// Chaque méthode renvoie null si la valeur est correcte, sinon le message d'erreur.
    /// </summary>
    public static class ClientValidation
    {
        // Code postal tunisien : 4 chiffres.
        private static readonly Regex CodePostalRegex = new(@"^[0-9]{4}\z", RegexOptions.Compiled, TimeSpan.FromSeconds(1));

        public static string? ValiderMatriculeFiscale(string? valeur)
        {
            // S18d (décision de l'utilisateur du 2026-12-21) : même règle que le matricule de la société,
            // voir Models/MatriculeFiscal.cs. Remplace la règle souple du 2026-11-16. Le champ reste facultatif.
            if (string.IsNullOrWhiteSpace(valeur)) return null;
            var v = valeur.Trim(' ');
            // Seuls les espaces sont tolérés autour : un retour à la ligne ou une tabulation est refusé ici
            // (le service, lui, nettoie avant de valider : voir ClientService.Normaliser).
            return v == v.Trim() && MatriculeFiscal.EstValide(v) ? null : MatriculeFiscal.MessageFormatInvalide;
        }

        public static string? ValiderCodePostal(string? valeur)
        {
            if (string.IsNullOrWhiteSpace(valeur)) return null; // champ facultatif
            return CodePostalRegex.IsMatch(valeur.Trim(' '))
                ? null
                : "Le code postal doit contenir exactement 4 chiffres.";
        }

        public static string? ValiderRemise(decimal valeur)
            => valeur is >= 0 and <= 100
                ? null
                : "La remise doit être comprise entre 0 et 100 %.";

        public static string? ValiderPlafondCredit(decimal valeur)
            => valeur >= 0
                ? null
                : "Le plafond de crédit ne peut pas être négatif.";

        public static string? ValiderDelaiPaiement(int valeur)
            => valeur >= 0
                ? null
                : "Le délai de paiement ne peut pas être négatif.";

        /// <summary>
        /// Contrôle tous les champs d'un client. Renvoie des couples (nom du champ, message),
        /// prêts à être ajoutés au ModelState : ModelState.AddModelError($"Client.{champ}", message).
        /// </summary>
        public static IEnumerable<(string Champ, string Message)> Valider(Client client)
        {
            var erreurs = new List<(string, string)>();

            void Ajouter(string champ, string? message)
            {
                if (message != null) erreurs.Add((champ, message));
            }

            Ajouter(nameof(Client.MatriculeFiscale), ValiderMatriculeFiscale(client.MatriculeFiscale));
            Ajouter(nameof(Client.CodePostal), ValiderCodePostal(client.CodePostal));
            Ajouter(nameof(Client.RemiseDefaut), ValiderRemise(client.RemiseDefaut));
            Ajouter(nameof(Client.PlafondCredit), ValiderPlafondCredit(client.PlafondCredit));
            Ajouter(nameof(Client.DelaiPaiement), ValiderDelaiPaiement(client.DelaiPaiement));

            return erreurs;
        }
    }
}
