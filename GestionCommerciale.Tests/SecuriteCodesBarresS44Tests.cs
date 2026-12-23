using System.Net;
using GestionCommerciale.Data;
using GestionCommerciale.Models;
using GestionCommerciale.Securite;
using GestionCommerciale.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace GestionCommerciale.Tests;

/// <summary>S44 : étiquettes réservées au stock ; contrôle de préparation pour l'organisation des livraisons.</summary>
public sealed partial class SecuriteTests
{
    [Fact]
    public async Task S44_etiquettes_creent_les_codes_manquants_et_impriment_une_planche()
    {
        int sansCode, avecCode, pris;
        using (var scope = _app.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var a = new Article { Reference = "E44-A", Libelle = "Savon 100 g", PrixVenteTTC = 1.25m };
            var b = new Article { Reference = "E44-B", Libelle = "Huile 1 L", CodeBarre = "6190000000042", PrixVenteTTC = 6.5m, PiecesParCarton = 12, CodeBarreCarton = "16190000000049" };
            var c = new Article { Reference = "E44-C", Libelle = "Sucre", PrixVenteTTC = 2m };
            db.Articles.AddRange(a, b, c);
            await db.SaveChangesAsync();
            sansCode = a.ID; avecCode = b.ID; pris = c.ID;
            // Le code interne de C est déjà saisi à la main sur un autre article : C doit rester sans code.
            db.Articles.Add(new Article { Reference = "E44-D", Libelle = "Autre", CodeBarre = CodesBarres.CodeInterne(c.ID) });
            await db.SaveChangesAsync();
        }

        var vente = await ConnecteAsync("vente-s44@test.tn", Roles.Vente);
        Assert.Contains("AccesRefuse", (await vente.GetAsync("/Articles/Etiquettes")).Headers.Location!.ToString());

        var stock = await ConnecteAsync("stock-s44@test.tn", Roles.Stock);
        var page = WebUtility.HtmlDecode(await stock.GetStringAsync("/Articles/Etiquettes?SansCode=true"));
        Assert.Contains("Savon 100 g", page);
        Assert.DoesNotContain("Huile 1 L", page);

        var r = await EnvoyerAsync(stock, "/Articles/Etiquettes?handler=Generer", new() { ["ids"] = sansCode.ToString() }, "/Articles/Etiquettes");
        Assert.Equal(HttpStatusCode.Redirect, r.StatusCode);
        r = await EnvoyerAsync(stock, "/Articles/Etiquettes?handler=Generer", new() { ["ids"] = pris.ToString() }, "/Articles/Etiquettes");
        Assert.Equal(HttpStatusCode.Redirect, r.StatusCode);
        using (var scope = _app.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            Assert.Equal(CodesBarres.CodeInterne(sansCode), (await db.Articles.SingleAsync(x => x.ID == sansCode)).CodeBarre);
            Assert.Null((await db.Articles.SingleAsync(x => x.ID == pris)).CodeBarre);
            Assert.Equal("6190000000042", (await db.Articles.SingleAsync(x => x.ID == avecCode)).CodeBarre);
        }

        var planche = WebUtility.HtmlDecode(await stock.GetStringAsync($"/Articles/Etiquettes?handler=Imprimer&ids={sansCode}&ids={avecCode}&n=2&prix=true"));
        Assert.Equal(4, planche.Split("class=\"etiquette\"").Length - 1);
        Assert.Contains("<svg", planche);
        Assert.Contains("6,500 DT", planche.Replace('\u00a0', ' ').Replace('\u202f', ' '));
        var carton = WebUtility.HtmlDecode(await stock.GetStringAsync($"/Articles/Etiquettes?handler=Imprimer&ids={sansCode}&ids={avecCode}&carton=true"));
        Assert.Contains("Carton de 12", carton);
        Assert.Equal(1, carton.Split("class=\"etiquette\"").Length - 1);
        // Aucun article imprimable → retour à la liste avec un message.
        Assert.Equal(HttpStatusCode.Redirect, (await stock.GetAsync($"/Articles/Etiquettes?handler=Imprimer&ids={pris}")).StatusCode);
    }

    [Fact]
    public async Task S44_controle_de_preparation_liste_les_lignes_et_note_au_journal()
    {
        int blId;
        using (var scope = _app.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var client = new Client { Code = "CLI-P44", Nom = "Superette Amine", ModeFacturation = GestionCommerciale.Enums.ModeFacturation.Passager };
            var art = new Article { Reference = "P44", Libelle = "Lait 1 L", CodeBarre = "6190000000059", PiecesParCarton = 6, CodeBarreCarton = "16190000000056", Emplacement = "A-01" };
            db.Clients.Add(client); db.Articles.Add(art);
            await db.SaveChangesAsync();
            var bl = new BonLivraison { Numero = "BL-P44", ClientId = client.Id, Statut = GestionCommerciale.Enums.StatutBonLivraison.Brouillon };
            bl.Lignes.Add(new LigneBonLivraison { ArticleId = art.ID, Quantite = 12, PrixUnitaire = 1m });
            db.BonsLivraison.Add(bl);
            await db.SaveChangesAsync();
            blId = bl.ID;
        }
        var client2 = await ConnecteAsync("client-s44@test.tn", Roles.Client);
        Assert.Contains("AccesRefuse", (await client2.GetAsync($"/Livraisons/Controle/{blId}")).Headers.Location!.ToString());

        var stock = await ConnecteAsync("stock-p44@test.tn", Roles.Stock);
        var page = WebUtility.HtmlDecode(await stock.GetStringAsync($"/Livraisons/Controle/{blId}"));
        Assert.Contains("data-code=\"6190000000059\"", page);
        Assert.Contains("data-code-carton=\"16190000000056\"", page);
        Assert.Contains("data-attendu=\"12\"", page);
        Assert.Contains("data-scanner=\"continu\"", page);
        Assert.Equal(HttpStatusCode.NotFound, (await stock.GetAsync("/Livraisons/Controle/999999")).StatusCode);

        var r = await EnvoyerAsync(stock, $"/Livraisons/Controle/{blId}", new());
        Assert.Equal(HttpStatusCode.Redirect, r.StatusCode);
        using var s2 = _app.Services.CreateScope();
        var journal = s2.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        Assert.True(await journal.Journal.AnyAsync(j => j.Action == "Préparation contrôlée" && j.Detail.Contains("BL-P44")));
    }

    [Fact]
    public async Task S44_saisie_rapide_renvoie_le_code_carton()
    {
        using (var scope = _app.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            db.Articles.Add(new Article { Reference = "R44", Libelle = "Riz 5 kg", CodeBarre = "6190000000066", PiecesParCarton = 4, CodeBarreCarton = "16190000000063" });
            await db.SaveChangesAsync();
        }
        var vente = await ConnecteAsync("vente-r44@test.tn", Roles.Vente);
        var json = await vente.GetStringAsync("/Recherche?handler=Articles");
        Assert.Contains("\"cc\":\"16190000000063\"", json);
        Assert.Contains("\"p\":4", json);
        // La recherche globale (rôle stock : les articles) envoie directement sur la fiche quand on scanne le code du carton.
        var stock = await ConnecteAsync("stock-r44@test.tn", Roles.Stock);
        var r = await stock.GetAsync("/Recherche?q=16190000000063");
        Assert.Equal(HttpStatusCode.Redirect, r.StatusCode);
        Assert.Contains("/Articles/Details/", r.Headers.Location!.ToString());
    }
}
