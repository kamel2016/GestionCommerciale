using System.Globalization;
using GestionCommerciale.Helpers;

namespace GestionCommerciale.Tests;

/// <summary>
/// S18 : les montants écrits dans les messages des services suivent le format français (virgule décimale, 3 décimales),
/// quelle que soit la culture du serveur. Sous Linux (intégration continue, hébergeur), la culture par défaut est neutre
/// et donnait « 1,234.500 » au lieu de « 1 234,500 ».
/// </summary>
public class FormatMontantsTests
{
    [Theory]
    [InlineData("")]        // culture neutre (cas d'un serveur Linux)
    [InlineData("en-US")]
    [InlineData("fr-FR")]
    public void Un_montant_en_dinars_s_ecrit_a_la_francaise_quelle_que_soit_la_culture_du_serveur(string culture)
    {
        var avant = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(culture);
            var groupe = FormatMontants.CultureFrancaise.NumberFormat.NumberGroupSeparator;

            Assert.Equal("715,000", FormatMontants.Dinars(715m));
            Assert.Equal($"1{groupe}234,500", FormatMontants.Dinars(1234.5m));
            Assert.Equal($"1{groupe}000{groupe}000", FormatMontants.Entier(1_000_000m));
        }
        finally { CultureInfo.CurrentCulture = avant; }
    }
}
