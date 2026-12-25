using System.ComponentModel.DataAnnotations;
using System.Text.RegularExpressions;

namespace GestionCommerciale.Models
{
    /// <summary>
    /// Contrôle de structure du matricule fiscal tunisien (S18c, décision de l'utilisateur du 2026-12-21) :
    /// 7 chiffres, puis 3 lettres, puis 3 chiffres (n° d'établissement), par ex. 1234567/A/B/M/000 ou 1234567ABM000.
    /// Une barre « / » ou un espace est permis entre les blocs. Aucune liste de lettres n'est imposée et la clé
    /// de contrôle n'est pas calculée (règles non fournies).
    /// </summary>
    public static class MatriculeFiscal
    {
        public const string MessageFormatInvalide =
            "Le matricule fiscal doit comporter 7 chiffres, 3 lettres et 3 chiffres (exemple : 1234567/A/B/M/000).";

        private static readonly Regex Format = new(
            @"^\d{7}[/ ]?[A-Z][/ ]?[A-Z][/ ]?[A-Z][/ ]?\d{3}\z",
            RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));

        /// <summary>Forme enregistrée : espaces de début et de fin retirés, lettres en majuscules ; séparateurs conservés tels que saisis.</summary>
        public static string? Normaliser(string? valeur) => valeur?.Trim().ToUpperInvariant();

        public static bool EstValide(string? valeur)
        {
            var v = Normaliser(valeur);
            return !string.IsNullOrEmpty(v) && Format.IsMatch(v);
        }
    }

    /// <summary>
    /// S18e : même règle sous forme d'attribut, pour les formulaires et l'import qui s'appuient sur la validation
    /// des annotations (fournisseurs). Champ facultatif : une valeur vide est acceptée.
    /// Contrôle applicatif seulement : aucun effet sur le schéma de la base.
    /// </summary>
    [AttributeUsage(AttributeTargets.Property)]
    public sealed class MatriculeFiscalTunisienAttribute : ValidationAttribute
    {
        public MatriculeFiscalTunisienAttribute() : base(MatriculeFiscal.MessageFormatInvalide) { }

        public override bool IsValid(object? value)
            => value is not string s || string.IsNullOrWhiteSpace(s) || MatriculeFiscal.EstValide(s);
    }
}
