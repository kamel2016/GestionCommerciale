using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.RegularExpressions;
using GestionCommerciale.Data;
using GestionCommerciale.Models;
using GestionCommerciale.Securite;
using GestionCommerciale.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace GestionCommerciale.Tests;

/// <summary>S49 : une commande prise sans réseau, renvoyée avec la même clé, n'est créée qu'une fois.</summary>
public class CommandesHorsLigneS49Tests : ArticleTestBase
{
    private CommandeDistanceService Service() => new(Db, new TarifService(Db), new NumerotationSqlite(Db), new Securite.Journal(Db, new HttpContextAccessor()));

    private async Task<(int Client, int Article)> PreparerAsync()
    {
        Db.ParametresSociete.Add(new ParametresSociete { RaisonSociale = "Test", MatriculeFiscale = "MF", Adresse = "Tunis" });
        var c = new Client { Code = "CLI-S49", Nom = "Superette Nour" };
        var a = new Article { Reference = "S49", Libelle = "Huile 1 L", Quantite = 40, PrixVenteHT = 5m, TauxTVA = 19m, EstActif = true };
        Db.AddRange(c, a);
        await Db.SaveChangesAsync();
        Db.ChangeTracker.Clear();
        return (c.Id, a.ID);
    }

    [Fact]
    public async Task Meme_cle_meme_commande_et_heure_de_saisie_notee()
    {
        var (c, a) = await PreparerAsync();
        var cle = Guid.NewGuid().ToString().ToUpperInvariant();
        var saisie = DateTime.Now.AddHours(-3);
        var r1 = await Service().CreerAsync(c, new[] { new LigneDistance(a, 4) }, "derrière la mosquée", OrigineCommande.Terrain, cle, saisie);
        Assert.Null(r1.Erreur);
        Assert.False(r1.DejaRecue);
        Db.ChangeTracker.Clear();
        var r2 = await Service().CreerAsync(c, new[] { new LigneDistance(a, 4) }, "derrière la mosquée", OrigineCommande.Terrain, cle.ToLowerInvariant(), saisie);
        Assert.True(r2.DejaRecue);
        Assert.Equal(r1.Commande!.NumeroCommande, r2.Commande!.NumeroCommande);
        using var s = AutreSession();
        var cmd = await s.CommandesClient.SingleAsync();
        Assert.Equal(cle.ToLowerInvariant(), cmd.CleHorsLigne);
        Assert.Equal(saisie.ToString("g"), cmd.DateSaisieHorsLigne!.Value.ToString("g"));
        Assert.Contains($"prise sans réseau le {saisie:dd/MM à HH:mm}", cmd.Commentaire);
        Assert.EndsWith(": derrière la mosquée", cmd.Commentaire);
        Assert.Contains(await s.Journal.Select(j => j.Detail).ToListAsync(), d => d.Contains("(prise sans réseau)"));
    }

    [Fact]
    public async Task Cle_invalide_ou_d_un_autre_client_refusee_et_heure_absurde_ignoree()
    {
        var (c, a) = await PreparerAsync();
        Assert.Equal("Clé de commande invalide.", (await Service().CreerAsync(c, new[] { new LigneDistance(a, 1) }, null, OrigineCommande.Terrain, "pas-une-cle")).Erreur);
        var cle = Guid.NewGuid().ToString();
        var r = await Service().CreerAsync(c, new[] { new LigneDistance(a, 1) }, null, OrigineCommande.Terrain, cle, DateTime.Now.AddYears(1));
        Assert.Null(r.Erreur);
        Assert.Null(r.Commande!.DateSaisieHorsLigne);
        var autre = new Client { Code = "CLI-S49B", Nom = "Autre" };
        Db.Clients.Add(autre);
        await Db.SaveChangesAsync();
        Db.ChangeTracker.Clear();
        Assert.Equal("Clé de commande invalide.", (await Service().CreerAsync(autre.Id, new[] { new LigneDistance(a, 1) }, null, OrigineCommande.Terrain, cle)).Erreur);
    }

    [Fact]
    public async Task Le_stock_est_controle_le_jour_de_la_reception()
    {
        var (c, a) = await PreparerAsync();
        var r = await Service().CreerAsync(c, new[] { new LigneDistance(a, 41) }, null, OrigineCommande.Terrain, Guid.NewGuid().ToString(), DateTime.Now);
        Assert.Contains("Quantité non disponible", r.Erreur);
    }
}

public sealed partial class SecuriteTests
{
    private static async Task<HttpResponseMessage> EnvoyerJsonAsync(HttpClient c, string url, object corps, string pageDuJeton)
    {
        var html = await c.GetStringAsync(pageDuJeton);
        var jeton = Regex.Match(html, "name=\"__RequestVerificationToken\" type=\"hidden\" value=\"([^\"]+)\"").Groups[1].Value;
        var req = new HttpRequestMessage(HttpMethod.Post, url) { Content = JsonContent.Create(corps) };
        req.Headers.Add("RequestVerificationToken", jeton);
        return await c.SendAsync(req);
    }

    [Fact]
    public async Task S49_le_commercial_envoie_une_commande_gardee_et_le_renvoi_ne_double_pas()
    {
        await CreerCompteAsync("commercial-s49@test.tn", Roles.Commercial);
        var (a, b, _) = await PreparerTerrainAsync("commercial-s49@test.tn", null);
        var c = Client();
        await EnvoyerAsync(c, "/Compte/Connexion", new() { ["Email"] = "commercial-s49@test.tn", ["MotDePasse"] = MotDePasse });
        var terrain = WebUtility.HtmlDecode(await c.GetStringAsync("/Terrain"));
        Assert.Contains("hors-ligne.js", terrain);
        Assert.Contains("data-utilisateur=\"commercial-s49@test.tn\"", terrain);
        Assert.Contains("data-commande-terrain", await c.GetStringAsync($"/Terrain/Client/{a}"));

        int article;
        using (var scope = _app.Services.CreateScope())
            article = (await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Articles.SingleAsync(x => x.Reference == "S40-1")).ID;
        var corps = new { cle = Guid.NewGuid().ToString(), lignes = new[] { new { articleId = article, quantite = 2 } }, commentaire = "sans réseau", saisieLe = DateTime.Now.AddMinutes(-30).ToString("s") };
        var r1 = await EnvoyerJsonAsync(c, $"/Terrain/Client/{a}?handler=HorsLigne", corps, "/Terrain");
        Assert.Equal(HttpStatusCode.OK, r1.StatusCode);
        var j1 = JsonDocument.Parse(await r1.Content.ReadAsStringAsync()).RootElement;
        Assert.True(j1.GetProperty("ok").GetBoolean());
        Assert.False(j1.GetProperty("dejaRecue").GetBoolean());
        var r2 = await EnvoyerJsonAsync(c, $"/Terrain/Client/{a}?handler=HorsLigne", corps, "/Terrain");
        var j2 = JsonDocument.Parse(await r2.Content.ReadAsStringAsync()).RootElement;
        Assert.True(j2.GetProperty("dejaRecue").GetBoolean());
        Assert.Equal(j1.GetProperty("numero").GetString(), j2.GetProperty("numero").GetString());
        using (var scope = _app.Services.CreateScope())
        {
            var cmd = await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().CommandesClient.SingleAsync();
            Assert.Equal((a, OrigineCommande.Terrain, 8m), (cmd.ClientId, cmd.Origine, cmd.MontantHT));
        }

        // Refus métier : 422 avec le motif ; client d'un autre commercial : 404 ; sans jeton : refusé.
        var r3 = await EnvoyerJsonAsync(c, $"/Terrain/Client/{a}?handler=HorsLigne", new { cle = Guid.NewGuid().ToString(), lignes = new[] { new { articleId = article, quantite = 999 } } }, "/Terrain");
        Assert.Equal((HttpStatusCode)422, r3.StatusCode);
        Assert.Contains("Quantité non disponible", JsonDocument.Parse(await r3.Content.ReadAsStringAsync()).RootElement.GetProperty("erreur").GetString());
        Assert.Equal(HttpStatusCode.NotFound, (await EnvoyerJsonAsync(c, $"/Terrain/Client/{b}?handler=HorsLigne", corps, "/Terrain")).StatusCode);
        var sansJeton = await c.PostAsync($"/Terrain/Client/{a}?handler=HorsLigne", JsonContent.Create(corps));
        Assert.Equal(HttpStatusCode.BadRequest, sansJeton.StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await c.GetAsync("/sw.js")).StatusCode);
    }
}
