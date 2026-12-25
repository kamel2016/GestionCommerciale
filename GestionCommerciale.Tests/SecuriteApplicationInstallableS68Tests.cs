using System.Net;
using System.Text.Json;
using GestionCommerciale.Securite;

namespace GestionCommerciale.Tests;

/// <summary>S68 : manifeste et icônes servis sans connexion ; l'application installée ouvre l'espace du profil.</summary>
public sealed partial class SecuriteTests
{
    [Fact]
    public async Task S68_manifeste_et_icones_accessibles_sans_connexion()
    {
        var anonyme = Client();
        var r = await anonyme.GetAsync("/manifest.webmanifest");
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        Assert.Equal("application/manifest+json", r.Content.Headers.ContentType!.MediaType);
        using var json = JsonDocument.Parse(await r.Content.ReadAsStringAsync());
        Assert.Equal("/Compte/Demarrer", json.RootElement.GetProperty("start_url").GetString());
        Assert.Equal("standalone", json.RootElement.GetProperty("display").GetString());
        foreach (var icone in json.RootElement.GetProperty("icons").EnumerateArray())
        {
            var i = await anonyme.GetAsync(icone.GetProperty("src").GetString());
            Assert.Equal(HttpStatusCode.OK, i.StatusCode);
            Assert.Equal("image/png", i.Content.Headers.ContentType!.MediaType);
        }
        await CreerCompteAsync("admin-s68@test.tn", Roles.Admin);   // sans compte, la connexion renvoie vers l'installation
        var connexion = await anonyme.GetStringAsync("/Compte/Connexion");
        Assert.Contains("rel=\"manifest\"", connexion);
        Assert.Contains("/js/installer.js", connexion);
    }

    [Theory]
    [InlineData(Roles.Livreur, "/Chauffeur")]
    [InlineData(Roles.Commercial, "/Terrain")]
    [InlineData(Roles.Client, "/Portail")]
    [InlineData(Roles.Vente, "/")]
    [InlineData(Roles.Admin, "/")]
    public void S68_espace_d_arrivee_selon_le_profil(string role, string attendu)
        => Assert.Equal(attendu, Roles.Accueil(r => r == role));

    [Fact]
    public async Task S68_demarrer_redirige_vers_l_espace_ou_demande_la_connexion()
    {
        var anonyme = Client();
        var r = await anonyme.GetAsync("/Compte/Demarrer");
        Assert.Equal(HttpStatusCode.Redirect, r.StatusCode);
        Assert.Contains("/Compte/Connexion", r.Headers.Location!.ToString());

        var vente = await ConnecteAsync("vente-s68@test.tn", Roles.Vente);
        var v = await vente.GetAsync("/Compte/Demarrer");
        Assert.Equal(HttpStatusCode.Redirect, v.StatusCode);
        Assert.Equal("/", v.Headers.Location!.ToString());
    }
}
