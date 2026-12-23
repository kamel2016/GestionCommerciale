using System.Net;
using GestionCommerciale.Data;
using GestionCommerciale.Models;
using GestionCommerciale.Securite;
using GestionCommerciale.Services;
using GestionCommerciale.Services.Interface;
using Microsoft.Extensions.DependencyInjection;

namespace GestionCommerciale.Tests;

/// <summary>S42 : WhatsApp réservé aux ventes ; le lien de partage ouvre le PDF sans connexion, et rien d'autre.</summary>
public sealed partial class SecuriteTests
{
    private async Task<int> FactureValideeS42Async()
    {
        using var scope = _app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        QuestPDF.Settings.License = QuestPDF.Infrastructure.LicenseType.Community;
        db.ParametresSociete.Add(new ParametresSociete { RaisonSociale = "Grossiste Nour", MatriculeFiscale = "1234567A/A/M/000", Adresse = "Sfax", TimbreFiscal = 1m });
        var client = new Client { Code = "CLI-W42", Nom = "Épicerie Salma", Mobile = "22 333 444", ModeFacturation = GestionCommerciale.Enums.ModeFacturation.Passager };
        var article = new Article { Reference = "W42", Libelle = "Article", Quantite = 50, PrixVenteHT = 10m, TauxTVA = 19m };
        db.Clients.Add(client); db.Articles.Add(article);
        await db.SaveChangesAsync();
        var factures = scope.ServiceProvider.GetRequiredService<IFactureService>();
        var f = await factures.CreerDirecteAsync(client.Id, new[] { (article.ID, 2) });
        var (okV, errV) = await factures.ValiderAsync(f.Id); Assert.True(okV, errV);
        return f.Id;
    }

    [Fact]
    public async Task S42_whatsapp_reserve_aux_ventes_et_lien_de_partage_limite_au_document()
    {
        var id = await FactureValideeS42Async();
        var vente = await ConnecteAsync("vente-s42@test.tn", Roles.Vente);
        var page = WebUtility.HtmlDecode(await vente.GetStringAsync($"/WhatsApp/Envoyer/Facture/{id}"));
        Assert.Contains("+21622333444", page);
        Assert.Contains("/Partage/Document?t=", page);
        var r = await EnvoyerAsync(vente, $"/WhatsApp/Envoyer/Facture/{id}", new() { ["Telephone"] = "22 333 444", ["Texte"] = "Bonjour & merci" });
        Assert.Equal("https://wa.me/21622333444?text=Bonjour%20%26%20merci", r.Headers.Location!.AbsoluteUri);
        r = await EnvoyerAsync(vente, $"/WhatsApp/Envoyer/Facture/{id}", new() { ["Telephone"] = "12", ["Texte"] = "x" });
        Assert.Contains("Numéro invalide", WebUtility.HtmlDecode(await r.Content.ReadAsStringAsync()));

        var stock = await ConnecteAsync("stock-s42@test.tn", Roles.Stock);
        Assert.Contains("AccesRefuse", (await stock.GetAsync($"/WhatsApp/Envoyer/Facture/{id}")).Headers.Location!.ToString());

        // Lien de partage : sans connexion, PDF de CE document ; jeton faux → page « lien expiré » (404).
        string jeton;
        using (var scope = _app.Services.CreateScope())
            jeton = scope.ServiceProvider.GetRequiredService<WhatsAppService>().Jeton(DocumentWhatsApp.Facture, id, 30);
        var anonyme = Client();
        var pdf = await anonyme.GetAsync("/Partage/Document?t=" + Uri.EscapeDataString(jeton));
        Assert.Equal(HttpStatusCode.OK, pdf.StatusCode);
        Assert.Equal("application/pdf", pdf.Content.Headers.ContentType!.MediaType);
        var faux = await anonyme.GetAsync("/Partage/Document?t=abc");
        Assert.Equal(HttpStatusCode.NotFound, faux.StatusCode);
        Assert.Contains("plus valable", WebUtility.HtmlDecode(await faux.Content.ReadAsStringAsync()));
        Assert.Contains("Connexion", (await anonyme.GetAsync($"/Factures/Pdf?id={id}")).Headers.Location!.ToString());
    }
}
