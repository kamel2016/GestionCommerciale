using System.Net;
using GestionCommerciale.Data;
using GestionCommerciale.Models;
using GestionCommerciale.Securite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace GestionCommerciale.Tests;

/// <summary>S70 : les dossiers d'importation et la nomenclature NGP relèvent des achats (profil Stock), pas de la vente.</summary>
public sealed partial class SecuriteTests
{
    [Fact]
    public async Task S70_dossiers_d_importation_ouverts_aux_achats_pas_a_la_vente()
    {
        var stock = await ConnecteAsync("stock-import@test.tn", Roles.Stock);
        Assert.Contains("Dossiers d'importation", WebUtility.HtmlDecode(await stock.GetStringAsync("/Achats/Importations")));
        Assert.Contains("Charges de l'opération", WebUtility.HtmlDecode(await stock.GetStringAsync("/Achats/Importations/Edit")));
        Assert.Contains("Nomenclature NGP", WebUtility.HtmlDecode(await stock.GetStringAsync("/Achats/Nomenclature")));

        var vente = await ConnecteAsync("vente-import@test.tn", Roles.Vente);
        foreach (var url in new[] { "/Achats/Importations", "/Achats/Importations/Edit", "/Achats/Nomenclature" })
        {
            var r = await vente.GetAsync(url);
            Assert.Contains("AccesRefuse", r.Headers.Location!.ToString());
        }
    }

    [Fact]
    public async Task S70_saisie_d_un_dossier_par_le_formulaire_puis_fiche_et_excel()
    {
        var stock = await ConnecteAsync("stock-import2@test.tn", Roles.Stock);
        int articleId;
        using (var scope = _app.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var a = new Article { Reference = "S70-" + Guid.NewGuid().ToString("N")[..6], Libelle = "Article importé S70", TauxTVA = 19m, PrixAchatHT = 8m, EstActif = true, PoidsUnitaireKg = 2m };
            db.Articles.Add(a);
            await db.SaveChangesAsync();
            articleId = a.ID;
        }

        // Code NGP par la page Nomenclature (taux saisi avec une virgule).
        var r = await EnvoyerAsync(stock, "/Achats/Nomenclature?handler=Ajouter", new() { ["code"] = "s70-9999", ["tauxDroits"] = "12,5", ["libelle"] = "Essai" });
        Assert.Equal(HttpStatusCode.Redirect, r.StatusCode);

        r = await EnvoyerAsync(stock, "/Achats/Importations/Edit", new()
        {
            ["Saisie.Date"] = DateTime.Today.ToString("yyyy-MM-dd"),
            ["Saisie.Provenance"] = "Italie",
            ["Saisie.Lignes[0].ArticleId"] = articleId.ToString(),
            ["Saisie.Lignes[0].Quantite"] = "10",
            ["Saisie.Lignes[0].PrixUnitaireDevise"] = "8",
            ["Saisie.Lignes[0].PoidsKg"] = "20",
            ["Saisie.Lignes[0].CodeNgp"] = "S70-9999",
            ["Saisie.Lignes[0].TauxDroits"] = "12,5",
            ["Saisie.Charges[0].Libelle"] = "Fret",
            ["Saisie.Charges[0].Nature"] = "0",
            ["Saisie.Charges[0].Cle"] = "1",
            ["Saisie.Charges[0].Montant"] = "20",
            ["Saisie.Charges[0].EntreValeurDouane"] = "true",
        });
        Assert.Equal(HttpStatusCode.Redirect, r.StatusCode);
        var fiche = r.Headers.Location!.ToString();
        Assert.Contains("/Achats/Importations/Details/", fiche);

        // 80 + 20 de fret = 100 en douane ; droits 12,5 % = 12,5 ; coût 112,5 ; unitaire 11,25 ; coefficient 1,4063.
        var html = WebUtility.HtmlDecode(await stock.GetStringAsync(fiche));
        Assert.Contains("11,250", html);
        Assert.Contains("1,4063", html);
        var excel = await stock.GetAsync(fiche + "?handler=Excel");
        Assert.Equal(HttpStatusCode.OK, excel.StatusCode);
        Assert.Equal("application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", excel.Content.Headers.ContentType!.MediaType);

        using (var scope = _app.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            Assert.True(await db.CodesNgp.AnyAsync(n => n.Code == "S70-9999" && n.TauxDroits == 12.5m));
        }
    }
}
