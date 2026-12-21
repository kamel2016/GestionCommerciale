using GestionCommerciale.Data;
using GestionCommerciale.Models;
using GestionCommerciale.Securite;
using Microsoft.Extensions.DependencyInjection;

namespace GestionCommerciale.Tests;

/// <summary>S18c : bandeau de la page d'accueil quand les paramètres de la société n'ont jamais été enregistrés (application réelle).</summary>
public sealed partial class SecuriteTests
{
    [Fact]
    public async Task L_accueil_affiche_le_bandeau_avec_le_lien_pour_l_administrateur_tant_que_les_parametres_manquent()
    {
        var c = await ConnecteAsync("admin@test.tn", Roles.Admin);

        var html = await c.GetStringAsync("/");
        Assert.Contains("Paramètres de la société à renseigner", html);
        Assert.Contains("href=\"/Parametres\"", html);

        using (var scope = _app.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            db.ParametresSociete.Add(new ParametresSociete { RaisonSociale = "Société saisie", MatriculeFiscale = "MF-TEST", Adresse = "Adresse de test" });
            await db.SaveChangesAsync();
        }
        Assert.DoesNotContain("Paramètres de la société à renseigner", await c.GetStringAsync("/"));
    }

    [Fact]
    public async Task Un_utilisateur_non_administrateur_voit_le_bandeau_sans_le_lien()
    {
        var c = await ConnecteAsync("vente@test.tn", Roles.Vente);

        var html = await c.GetStringAsync("/");

        Assert.Contains("Paramètres de la société à renseigner", html);
        Assert.Contains("Seul un administrateur peut les enregistrer.", html);
        Assert.DoesNotContain("Renseigner les paramètres", html);
    }
}
