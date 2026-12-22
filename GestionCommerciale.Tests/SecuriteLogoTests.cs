using System.Net;
using System.Text.RegularExpressions;
using GestionCommerciale.Data;
using GestionCommerciale.Models;
using GestionCommerciale.Securite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace GestionCommerciale.Tests;

/// <summary>
/// S19 : le logo de la société est gardé EN BASE (et non plus comme fichier du conteneur, perdu à chaque redéploiement).
/// Il est servi par /logo-societe aux utilisateurs connectés et repris dans les PDF.
/// </summary>
public sealed partial class SecuriteTests
{
    // Plus petite image PNG valide (1 × 1 pixel).
    private static readonly byte[] PngMinimal = Convert.FromBase64String(
        "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNk+M9QDwADhgGAWjR9awAAAABJRU5ErkJggg==");

    private async Task<HttpResponseMessage> EnvoyerParametresAvecLogoAsync(HttpClient c, byte[] logo, string nomFichier)
    {
        var html = await c.GetStringAsync("/Parametres");
        var jeton = Regex.Match(html, "name=\"__RequestVerificationToken\" type=\"hidden\" value=\"([^\"]+)\"").Groups[1].Value;
        var formulaire = new MultipartFormDataContent
        {
            { new StringContent(jeton), "__RequestVerificationToken" },
            { new StringContent("Société au logo"), "Parametres.RaisonSociale" },
            { new StringContent("1234567/A/B/M/000"), "Parametres.MatriculeFiscale" },
            { new StringContent("Rue de Tunis"), "Parametres.Adresse" },
            { new StringContent("19"), "Parametres.TauxTVADefaut" },
            { new ByteArrayContent(logo), "LogoFile", nomFichier },
        };
        return await c.PostAsync("/Parametres", formulaire);
    }

    [Fact]
    public async Task Le_logo_envoye_est_garde_en_base_et_servi_aux_utilisateurs_connectes()
    {
        var c = await ConnecteAsync("admin@test.tn", Roles.Admin);

        var r = await EnvoyerParametresAvecLogoAsync(c, PngMinimal, "logo.png");
        Assert.Equal(HttpStatusCode.Redirect, r.StatusCode);

        using (var scope = _app.Services.CreateScope())
        {
            var p = await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().ParametresSociete.SingleAsync();
            Assert.Equal(PngMinimal, p.LogoContenu);
            Assert.Equal("image/png", p.LogoTypeMime);
        }

        var logo = await c.GetAsync("/logo-societe");
        Assert.Equal(HttpStatusCode.OK, logo.StatusCode);
        Assert.Equal("image/png", logo.Content.Headers.ContentType?.MediaType);
        Assert.Equal(PngMinimal, await logo.Content.ReadAsByteArrayAsync());
        Assert.Contains("src=\"/logo-societe", await c.GetStringAsync("/Parametres"));

        // Sans connexion : pas de logo.
        Assert.NotEqual(HttpStatusCode.OK, (await Client().GetAsync("/logo-societe")).StatusCode);
    }

    [Fact]
    public async Task Un_fichier_qui_n_est_pas_une_image_est_refuse_meme_avec_l_extension_png()
    {
        var c = await ConnecteAsync("admin@test.tn", Roles.Admin);

        var r = await EnvoyerParametresAvecLogoAsync(c, "ceci n'est pas une image"u8.ToArray(), "faux.png");

        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        Assert.Contains("PNG ou JPG", await r.Content.ReadAsStringAsync());
        using var scope = _app.Services.CreateScope();
        Assert.False(await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().ParametresSociete.AnyAsync(p => p.LogoContenu != null));
    }

    [Fact]
    public async Task Sans_logo_l_adresse_du_logo_repond_introuvable()
    {
        var c = await ConnecteAsync("vente@test.tn", Roles.Vente);
        Assert.Equal(HttpStatusCode.NotFound, (await c.GetAsync("/logo-societe")).StatusCode);
    }
}
