using System.Text.RegularExpressions;
using GestionCommerciale.Securite;
using GestionCommerciale.Services;

namespace GestionCommerciale.Tests;

/// <summary>S61 : messages d'erreur des espaces traduits en arabe, lien d'évitement, choix du thème.</summary>
public sealed partial class SecuriteTests
{
    /// <summary>Tous les messages renvoyés au livreur (NoterLivraisonAsync) et au commercial ou client (commande à distance) ont leur arabe.</summary>
    [Fact]
    public void S61_les_erreurs_vues_par_livreur_commercial_et_client_sont_traduites()
    {
        var racine = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../GestionCommerciale/Services"));
        var tournee = File.ReadAllText(Path.Combine(racine, "TourneeService.cs"));
        var debut = tournee.IndexOf("NoterLivraisonAsync(", StringComparison.Ordinal);
        var bloc = tournee[debut..tournee.IndexOf("SaveChangesAsync", debut, StringComparison.Ordinal)];
        var distance = File.ReadAllText(Path.Combine(racine, "CommandeDistanceService.cs"));
        var messages = Regex.Matches(bloc, "return \"([^\"]+)\"").Select(m => m.Groups[1].Value)
            .Concat(Regex.Matches(distance, "new\\(null, \"([^\"]+)\"").Select(m => m.Groups[1].Value)).Distinct().ToList();
        Assert.True(messages.Count >= 15, $"{messages.Count} messages trouvés seulement");
        Assert.Empty(messages.Where(m => !Traductions.Existe(m)));
    }

    [Fact]
    public void S61_message_avec_valeurs_traduit_par_modele()
    {
        Assert.Equal("الكمية غير متوفرة لـ «Huile 1 L»: 12 قطعة على الأكثر اليوم.",
            Traductions.Arabe("Quantité non disponible pour « Huile 1 L » : 12 pièce(s) au plus aujourd'hui."));
        Assert.Equal("Texte inconnu.", Traductions.Arabe("Texte inconnu."));
    }

    [Fact]
    public async Task S61_lien_d_evitement_et_bouton_de_theme_sur_toutes_les_pages()
    {
        var vente = await ConnecteAsync("vente-s61@test.tn", Roles.Vente);
        var page = await vente.GetStringAsync("/");
        Assert.Contains("class=\"aller-contenu\" href=\"#contenu\"", page);
        Assert.Contains("id=\"contenu\"", page);
        Assert.Contains("data-theme-bouton", page);
        Assert.Contains("localStorage.getItem('gc-theme')", page);

        var livreur = await ConnecteAsync("livreur-s61@test.tn", Roles.Livreur);
        await livreur.GetAsync("/langue/ar?retour=%2F");
        var ar = System.Net.WebUtility.HtmlDecode(await livreur.GetStringAsync("/Chauffeur"));
        Assert.Contains("الانتقال إلى المحتوى", ar);
        Assert.Contains("data-sombre=\"المظهر: داكن\"", ar);
    }
}
