using System.Text.RegularExpressions;

namespace GestionCommerciale.Tests;

public class RessourcesLocalesTests
{
    private static string Projet()
    {
        var racine = AppContext.BaseDirectory;
        while (!File.Exists(Path.Combine(racine, "GestionCommerciale.sln"))) racine = Path.GetDirectoryName(racine)!;
        return Path.Combine(racine, "GestionCommerciale");
    }

    [Fact]
    public void S24_aucune_feuille_de_style_ni_script_ni_police_ne_vient_d_internet()
    {
        // Constaté au parcours final : sans accès à cdnjs (installation chez un client derrière un pare-feu), toutes les
        // icônes disparaissaient. Les ressources de l'interface doivent être servies par l'application elle-même.
        var projet = Projet();
        var vues = Directory.EnumerateFiles(Path.Combine(projet, "Pages"), "*.cshtml", SearchOption.AllDirectories);
        var styles = Directory.EnumerateFiles(Path.Combine(projet, "wwwroot", "css"), "*.css");
        var externe = new Regex(@"(<link[^>]+href|<script[^>]+src)\s*=\s*""https?://|@import\s+url\(\s*['""]?https?://|url\(\s*['""]?https?://");
        var fautifs = vues.Concat(styles).Where(f => externe.IsMatch(File.ReadAllText(f))).Select(Path.GetFileName).ToList();
        Assert.True(fautifs.Count == 0, string.Join(", ", fautifs));
    }

    [Fact]
    public void S24_la_police_d_icones_est_livree_avec_sa_licence()
    {
        var fa = Path.Combine(Projet(), "wwwroot", "lib", "fontawesome");
        Assert.True(File.Exists(Path.Combine(fa, "css", "all.min.css")));
        Assert.True(File.Exists(Path.Combine(fa, "webfonts", "fa-solid-900.woff2")));
        Assert.True(File.Exists(Path.Combine(fa, "LICENSE.txt")));
    }
}
