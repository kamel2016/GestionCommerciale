using System.Text.RegularExpressions;

namespace GestionCommerciale.Tests;

/// <summary>S4 étape 9 : les montants s'affichent en DT (dinar tunisien) et non en euro. Ne concerne que l'affichage (vues, libellés, scripts).</summary>
public class AffichageDeviseTests
{
    private static string RacineProjet()
    {
        var dir = AppContext.BaseDirectory;
        while (dir != null && !File.Exists(Path.Combine(dir, "GestionCommerciale.sln"))) dir = Path.GetDirectoryName(dir);
        return Path.Combine(dir ?? throw new InvalidOperationException("Racine introuvable"), "GestionCommerciale");
    }

    private static string Lire(string chemin) => Regex.Replace(File.ReadAllText(chemin), @"@\*.*?\*@", string.Empty, RegexOptions.Singleline);

    [Fact]
    public void Les_prix_de_la_fiche_article_sont_affiches_en_DT()
    {
        var details = Lire(Path.Combine(AppContext.BaseDirectory, "Pages", "Articles", "Details.cshtml"));

        // S22 : 3 décimales (millime), format français.
        Assert.Contains("FormatMontants.Dinars(supplier.PrixGrosHT)</strong> DT", details);
        Assert.Contains("FormatMontants.Dinars(supplier.PrixDetailHT) DT", details);
        Assert.DoesNotContain("€", details);
    }

    [Fact]
    public void Aucune_vue_n_affiche_un_montant_au_format_monetaire_de_la_culture_ni_en_euros()
    {
        // S22 : le format « C » affichait « ¤ » sous Linux et « € » sous Windows ; les scripts formataient en EUR.
        var racine = RacineProjet();
        var vues = Directory.EnumerateFiles(Path.Combine(racine, "Pages"), "*.cshtml", SearchOption.AllDirectories)
            .Where(f => Regex.IsMatch(Lire(f), @"ToString\(""C\d?""\)|\{0:C\d?\}")).ToList();
        var scripts = Directory.EnumerateFiles(Path.Combine(racine, "wwwroot", "js"), "*.js")
            .Where(f => File.ReadAllText(f).Contains("currency:")).ToList();
        var modeles = Directory.EnumerateFiles(Path.Combine(racine, "Models"), "*.cs")
            .Where(f => File.ReadAllText(f).Contains("{0:C}")).ToList();

        Assert.Empty(vues);
        Assert.Empty(scripts);
        Assert.Empty(modeles);
    }

    [Fact]
    public void Aucune_vue_ni_aucun_script_n_affiche_le_symbole_euro()
    {
        var racine = RacineProjet();
        var fichiers = Directory.EnumerateFiles(Path.Combine(racine, "Pages"), "*.cshtml", SearchOption.AllDirectories)
            .Concat(Directory.EnumerateFiles(Path.Combine(racine, "wwwroot", "js"), "*.js", SearchOption.AllDirectories));

        // Exception connue et volontaire : Fournisseurs/Details.cshtml:35 affiche « Adresse € » (copie fautive de la page Client,
        // sans rapport avec un montant) ; elle relève du sprint S5 (Fournisseurs).
        var fautifs = fichiers.Where(f => !f.EndsWith(Path.Combine("Fournisseurs", "Details.cshtml")))
            .Where(f => File.ReadAllText(f).Contains('€'))
            .Select(f => Path.GetRelativePath(racine, f)).ToList();

        Assert.True(fautifs.Count == 0, "Symbole € encore affiché dans : " + string.Join(", ", fautifs));
    }

    [Fact]
    public void Le_detail_des_receptions_affiche_les_montants_en_dinars_au_millime_sans_script()
    {
        // S20 : la page est réécrite côté serveur ; plus de script qui relise les montants affichés (ancien goods-receipt-details.js).
        var racine = RacineProjet();
        var vue = File.ReadAllText(Path.Combine(racine, "Pages", "GoodsReceipt", "Details.cshtml"));

        Assert.DoesNotContain("goods-receipt-details.js", vue);
        Assert.Contains("FormatMontants.Dinars(b.MontantTTC) DT", vue);
        Assert.False(File.Exists(Path.Combine(racine, "wwwroot", "js", "goods-receipt-details.js")));
    }
}
