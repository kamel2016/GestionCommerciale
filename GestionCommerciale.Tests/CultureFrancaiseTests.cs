using System.Net;
using System.Text.RegularExpressions;
using GestionCommerciale.Data;
using GestionCommerciale.Infrastructure;
using GestionCommerciale.Models;
using GestionCommerciale.Securite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace GestionCommerciale.Tests;

public class CultureFrancaiseLectureTests
{
    [Theory]
    [InlineData("10,5", "10.5")]
    [InlineData("10.5", "10.5")]
    [InlineData("1 234,567", "1234.567")]
    [InlineData("1\u202F234,567", "1234.567")]
    [InlineData("1.234,567", "1234.567")]
    [InlineData("1,234.567", "1234.567")]
    [InlineData("-0,001", "-0.001")]
    [InlineData(" 19 ", "19")]
    public void Un_nombre_saisi_avec_virgule_ou_point_est_lu(string saisie, string attendu)
    {
        Assert.True(CultureFrancaise.EssayerLire(saisie, out var v));
        Assert.Equal(decimal.Parse(attendu, System.Globalization.CultureInfo.InvariantCulture), v);
    }

    [Theory]
    [InlineData("abc")]
    [InlineData("1.234.567")]
    [InlineData("1,2,3")]
    [InlineData("12 %")]
    [InlineData("")]
    public void Une_saisie_ambigue_ou_fausse_est_refusee(string saisie) => Assert.False(CultureFrancaise.EssayerLire(saisie, out _));
}

/// <summary>S22 : application réelle sous culture française, quel que soit le serveur.</summary>
public sealed partial class SecuriteTests
{
    private async Task<int> ArticleAsync(decimal prixAchat)
    {
        using var scope = _app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var a = new Article { Reference = "CULT-" + Guid.NewGuid().ToString("N")[..6], Libelle = "Culture", TauxTVA = 19m, PrixAchatHT = prixAchat, PrixVenteHT = 1234.5m, EstActif = true };
        db.Articles.Add(a); await db.SaveChangesAsync(); return a.ID;
    }

    [Fact]
    public async Task Les_champs_numeriques_sont_remplis_avec_un_point_que_le_navigateur_accepte()
    {
        var id = await ArticleAsync(10.5m);
        var c = await ConnecteAsync("stock@test.tn", Roles.Stock);
        var html = await c.GetStringAsync($"/Articles/Edit/{id}");
        var champ = Regex.Match(html, "<input[^>]*name=\"Article.PrixAchatHT\"[^>]*>").Value;
        var valeur = Regex.Match(champ, "value=\"([^\"]*)\"").Groups[1].Value;
        Assert.DoesNotContain(",", valeur);                     // un champ type="number" vide une valeur « 10,500 »
        Assert.Equal(10.5m, decimal.Parse(valeur, System.Globalization.CultureInfo.InvariantCulture));
    }

    [Theory]
    [InlineData("12,345")]
    [InlineData("12.345")]
    public async Task Un_prix_saisi_avec_virgule_ou_point_est_enregistre(string saisie)
    {
        var c = await ConnecteAsync("stock@test.tn", Roles.Stock);
        var reference = "PRIX-" + Guid.NewGuid().ToString("N")[..6];
        var r = await EnvoyerAsync(c, "/Articles/Create", new()
        {
            ["Article.Reference"] = reference, ["Article.Libelle"] = "Prix", ["Article.Unite"] = "Pièce",
            ["Article.TauxTVA"] = "19", ["Article.PrixAchatHT"] = saisie, ["Article.PrixVenteHT"] = "20",
        });
        Assert.Equal(HttpStatusCode.Redirect, r.StatusCode);
        using var scope = _app.Services.CreateScope();
        Assert.Equal(12.345m, (await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Articles.SingleAsync(a => a.Reference == reference)).PrixAchatHT);
    }

    [Fact]
    public async Task Une_saisie_fausse_donne_un_message_en_francais()
    {
        var c = await ConnecteAsync("stock@test.tn", Roles.Stock);
        var r = await EnvoyerAsync(c, "/Articles/Create", new()
        {
            ["Article.Reference"] = "FAUX-1", ["Article.Libelle"] = "Faux", ["Article.Unite"] = "Pièce",
            ["Article.TauxTVA"] = "19", ["Article.PrixAchatHT"] = "abc",
        });
        var html = WebUtility.HtmlDecode(await r.Content.ReadAsStringAsync());
        Assert.Contains("« abc » n'est pas une valeur valide", html);
        Assert.DoesNotContain("is not valid", html);
    }
}
