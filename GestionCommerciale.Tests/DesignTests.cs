using System.Text.RegularExpressions;
using GestionCommerciale.Enums;
using GestionCommerciale.Helpers;
using Microsoft.Extensions.Logging.Abstractions;

namespace GestionCommerciale.Tests;

/// <summary>S26 : système de design unique (une feuille de style, police locale) et corrections vues pendant la refonte.</summary>
public class DesignTests
{
    private static string Projet()
    {
        var racine = AppContext.BaseDirectory;
        while (!File.Exists(Path.Combine(racine, "GestionCommerciale.sln"))) racine = Path.GetDirectoryName(racine)!;
        return Path.Combine(racine, "GestionCommerciale");
    }

    [Fact]
    public void S26_une_seule_feuille_de_style_applicative()
    {
        // Avant : 16 feuilles, dont 6 chargées sur toutes les pages, qui se contredisaient (boutons et menus déformés).
        var projet = Projet();
        var feuilles = Directory.EnumerateFiles(Path.Combine(projet, "wwwroot", "css"), "*.css").Select(Path.GetFileName).ToList();
        Assert.Equal(new[] { "app.css" }, feuilles);

        var lien = new Regex(@"href=""~/css/([\w.-]+)""");
        var vues = Directory.EnumerateFiles(Path.Combine(projet, "Pages"), "*.cshtml", SearchOption.AllDirectories);
        var autres = vues.SelectMany(v => lien.Matches(File.ReadAllText(v)).Select(m => $"{Path.GetFileName(v)} : {m.Groups[1].Value}"))
                         .Where(s => !s.EndsWith(": app.css")).ToList();
        Assert.True(autres.Count == 0, string.Join(", ", autres));
        Assert.False(File.Exists(Path.Combine(projet, "Pages", "Shared", "_Layout.cshtml.css")));
    }

    [Fact]
    public void S26_la_police_est_livree_avec_l_application_et_sa_licence()
    {
        var projet = Projet();
        var css = File.ReadAllText(Path.Combine(projet, "wwwroot", "css", "app.css"));
        var fichiers = Regex.Matches(css, @"url\(""\.\./(lib/ibm-plex-sans/files/[\w.-]+\.woff2)""\)").Select(m => m.Groups[1].Value).Distinct().ToList();
        Assert.NotEmpty(fichiers);
        foreach (var f in fichiers) Assert.True(File.Exists(Path.Combine(projet, "wwwroot", f)), f);
        Assert.True(File.Exists(Path.Combine(projet, "wwwroot", "lib", "ibm-plex-sans", "LICENSE.txt")));
    }

    [Fact]
    public void S26_chaque_statut_de_commande_client_a_son_libelle_dans_la_liste()
    {
        // Constaté : les commandes confirmées s'affichaient « Inconnu ».
        var page = new GestionCommerciale.Pages.CommandeClient.IndexModel(null!, NullLogger<GestionCommerciale.Pages.CommandeClient.IndexModel>.Instance);
        foreach (var statut in Enum.GetValues<StatutCommande>())
        {
            var (classe, libelle) = page.GetStatutBadge(statut);
            Assert.Equal(statut.Libelle(), libelle);
            Assert.StartsWith("statut ", classe);
        }
    }

    [Theory]
    [InlineData("bg-success", "cachet cachet-ok")]
    [InlineData("bg-danger", "cachet cachet-annule")]
    [InlineData("bg-warning text-dark", "cachet cachet-attente")]
    [InlineData("bg-primary", "cachet cachet-info")]
    [InlineData("bg-info text-dark", "cachet cachet-info")]
    [InlineData("bg-secondary", "cachet")]
    [InlineData(null, "cachet")]
    public void S26_le_cachet_reprend_la_couleur_du_statut(string? badge, string attendu)
        => Assert.Equal(attendu, Cachet.DepuisBadge(badge));

    [Fact]
    public void S26_le_bouton_supprimer_de_la_liste_des_categories_envoie_la_suppression()
    {
        // Constaté : le bouton n'était relié à aucun formulaire ni script ; il ne faisait rien.
        var vue = File.ReadAllText(Path.Combine(Projet(), "Pages", "Categories", "Index.cshtml"));
        Assert.Contains("asp-page-handler=\"Delete\"", vue);
        Assert.Contains("onsubmit=\"return confirm(", vue);
    }
}
