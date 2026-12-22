using System.Globalization;

namespace GestionCommerciale.Helpers
{
    /// <summary>
    /// S18 : format français des montants dans les messages produits par les services, indépendant de la culture du
    /// serveur (sous Linux, la culture par défaut est neutre : « 1,234.500 » au lieu de « 1 234,500 »).
    /// Même culture que les documents PDF (voir DocumentPdf).
    /// </summary>
    public static class FormatMontants
    {
        public static readonly CultureInfo CultureFrancaise = CultureInfo.GetCultureInfo("fr-FR");

        /// <summary>Montant en dinars, 3 décimales : 1 234,500.</summary>
        public static string Dinars(decimal montant) => montant.ToString("N3", CultureFrancaise);

        /// <summary>Nombre entier avec séparateur de milliers : 1 000 000.</summary>
        public static string Entier(decimal nombre) => nombre.ToString("N0", CultureFrancaise);
    }
}
