using System.Net;
using GestionCommerciale.Data;
using GestionCommerciale.Models;
using GestionCommerciale.Securite;
using GestionCommerciale.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace GestionCommerciale.Tests;

/// <summary>S45 : le livreur envoie la preuve depuis sa page ; la preuve se consulte côté livraisons, pas par un client.</summary>
public sealed partial class SecuriteTests
{
    [Fact]
    public async Task S45_livreur_envoie_signature_et_photo_et_le_bureau_les_consulte()
    {
        var livreur = await ConnecteAsync("livreur-s45@test.tn", Roles.Livreur);
        int bl;
        using (var scope = _app.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var compte = await db.Users.SingleAsync(u => u.Email == "livreur-s45@test.tn");
            var c = new Client { Code = "CLI-S45", Nom = "Superette Wafa" };
            var a = new Article { Reference = "S45", Libelle = "Lait", Quantite = 20, EstActif = true };
            db.AddRange(c, a);
            await db.SaveChangesAsync();
            var b = new BonLivraison { Numero = "BL-S45", ClientId = c.Id, Statut = GestionCommerciale.Enums.StatutBonLivraison.Valide, StatutLivraison = StatutLivraison.AFaire,
                                       Lignes = { new LigneBonLivraison { ArticleId = a.ID, Quantite = 3, PrixUnitaire = 1m } } };
            db.BonsLivraison.Add(b);
            await db.SaveChangesAsync();
            var tournees = scope.ServiceProvider.GetRequiredService<TourneeService>();
            Assert.Null(await tournees.EnregistrerLivreurAsync(null, "Livreur S45", null, null, compte.Id, true));
            var (_, e) = await tournees.CreerAsync(DateTime.Today, (await db.Livreurs.SingleAsync(l => l.Nom == "Livreur S45")).Id, null, null, new[] { b.ID });
            Assert.Null(e);
            bl = b.ID;
        }
        var page = WebUtility.HtmlDecode(await livreur.GetStringAsync("/Chauffeur"));
        Assert.Contains("data-signature", page);
        Assert.Contains("preuve-livraison.js", page);

        var r = await EnvoyerAsync(livreur, "/Chauffeur?handler=Resultat", new()
        {
            ["bon"] = bl.ToString(), ["livree"] = "true", ["receptionnaire"] = "M. Wafa", ["signature"] = PreuveLivraisonS45Tests.Png,
            ["photo"] = PreuveLivraisonS45Tests.Jpeg, ["remarque"] = "RAS", ["lat"] = "36.8", ["lng"] = "10.18", ["precision"] = "15"
        }, "/Chauffeur");
        Assert.Equal(HttpStatusCode.Redirect, r.StatusCode);
        Assert.Contains("preuve enregistrée", WebUtility.HtmlDecode(await livreur.GetStringAsync("/Chauffeur")));

        // Le livreur seul n'a pas accès aux pages de livraison du bureau ; le stock oui.
        Assert.Contains("AccesRefuse", (await livreur.GetAsync($"/Livraisons/Preuve/{bl}")).Headers.Location!.ToString());
        var stock = await ConnecteAsync("stock-s45@test.tn", Roles.Stock);
        var preuve = WebUtility.HtmlDecode(await stock.GetStringAsync($"/Livraisons/Preuve/{bl}"));
        Assert.Contains("M. Wafa", preuve);
        Assert.Contains("RAS", preuve);
        Assert.Contains("query=36.800000,10.180000", preuve);
        var sig = await stock.GetAsync($"/Livraisons/Preuve/{bl}?handler=Image&quoi=signature");
        Assert.Equal("image/png", sig.Content.Headers.ContentType!.MediaType);
        var photo = await stock.GetAsync($"/Livraisons/Preuve/{bl}?handler=Image&quoi=photo");
        Assert.Equal("image/jpeg", photo.Content.Headers.ContentType!.MediaType);
        Assert.Equal(HttpStatusCode.NotFound, (await stock.GetAsync($"/Livraisons/Preuve/{bl}?handler=Image&quoi=autre")).StatusCode);
        QuestPDF.Settings.License = QuestPDF.Infrastructure.LicenseType.Community;
        var pdf = await stock.GetAsync($"/Livraisons/Preuve/{bl}?handler=Pdf");
        Assert.Equal("application/pdf", pdf.Content.Headers.ContentType!.MediaType);
        var client = await ConnecteAsync("client-s45@test.tn", Roles.Client);
        Assert.Contains("AccesRefuse", (await client.GetAsync($"/Livraisons/Preuve/{bl}?handler=Image&quoi=photo")).Headers.Location!.ToString());
    }
}
