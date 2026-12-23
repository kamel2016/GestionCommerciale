using GestionCommerciale.Enums;
using GestionCommerciale.Models;
using GestionCommerciale.Services;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;

namespace GestionCommerciale.Tests;

/// <summary>S42 : numéros tunisiens, liens signés vers un seul document, textes des messages.</summary>
public sealed class WhatsAppS42Tests : ArticleTestBase
{
    private readonly WhatsAppService _service;
    public WhatsAppS42Tests() => _service = new WhatsAppService(Db, new EphemeralDataProtectionProvider());

    [Theory]
    [InlineData("22 333 444", "21622333444")]
    [InlineData("22.333.444", "21622333444")]
    [InlineData("+216 22 333 444", "21622333444")]
    [InlineData("00216 22 333 444", "21622333444")]
    [InlineData("21622333444", "21622333444")]
    [InlineData("+33 6 12 34 56 78", "33612345678")]
    [InlineData("71 000", null)]
    [InlineData("", null)]
    [InlineData("abc", null)]
    public void Les_numeros_sont_mis_au_format_international(string saisi, string? attendu)
        => Assert.Equal(attendu, WhatsAppService.Numero(saisi, "216"));

    [Fact]
    public void Le_mobile_passe_avant_le_telephone_fixe()
    {
        Assert.Equal("21698765432", WhatsAppService.NumeroClient(new Client { Telephone = "71 123 456", Mobile = "98 765 432" }, "216"));
        Assert.Equal("21671123456", WhatsAppService.NumeroClient(new Client { Telephone = "71 123 456", Mobile = "12" }, "216"));
    }

    [Fact]
    public void Le_lien_wa_me_encode_le_texte()
        => Assert.Equal("https://wa.me/21622333444?text=Bonjour%2C%0AFacture%20%26%20lien", WhatsAppService.LienWhatsApp("21622333444", "Bonjour,\nFacture & lien"));

    [Fact]
    public void Un_jeton_ne_designe_que_son_document_et_expire()
    {
        var jeton = _service.Jeton(DocumentWhatsApp.Facture, 42, 30);
        Assert.Equal((DocumentWhatsApp.Facture, 42), _service.Lire(jeton));
        Assert.Null(_service.Lire(jeton[..^2] + "xx"));                                   // modifié
        Assert.Null(_service.Lire("FAC-42"));
        Assert.Null(_service.Lire(null));
        Assert.Null(_service.Lire(_service.Jeton(DocumentWhatsApp.Facture, 42, -1)));     // expiré
        var autre = new WhatsAppService(Db, new EphemeralDataProtectionProvider());          // autre installation
        Assert.Null(autre.Lire(jeton));
    }

    private async Task<(Client Client, Facture Facture)> FactureAsync(DateTime? echeance = null)
    {
        Db.ParametresSociete.Add(new ParametresSociete { RaisonSociale = "Grossiste Nour", MatriculeFiscale = "MF", Adresse = "Sfax", TimbreFiscal = 1m, RetenueActive = false });
        var client = new Client { Code = "CLI-W", Nom = "Épicerie Salma", Mobile = "22 333 444", ModeFacturation = GestionCommerciale.Enums.ModeFacturation.Passager };
        var article = new Article { Reference = "W-1", Libelle = "Article", Quantite = 50, PrixVenteHT = 10m, TauxTVA = 19m };
        Db.Clients.Add(client); Db.Articles.Add(article);
        await Db.SaveChangesAsync();
        var factures = new FactureService(Db, new NumerotationSqlite(Db));
        var f = await factures.CreerDirecteAsync(client.Id, new[] { (article.ID, 2) });
        var (okV, errV) = await factures.ValiderAsync(f.Id); Assert.True(okV, errV);
        if (echeance != null) { var e = await Db.Factures.SingleAsync(x => x.Id == f.Id); e.DateEcheance = echeance; await Db.SaveChangesAsync(); }
        Db.ChangeTracker.Clear();
        return (client, await Db.Factures.AsNoTracking().SingleAsync(x => x.Id == f.Id));
    }

    [Fact]
    public async Task Le_message_d_une_facture_contient_montant_et_lien_vers_son_pdf()
    {
        var (_, f) = await FactureAsync();
        var b = await _service.PreparerAsync(DocumentWhatsApp.Facture, f.Id, "https://gc.example", DateTime.Today);
        Assert.NotNull(b);
        Assert.Equal("21622333444", b!.Numero);
        Assert.Contains($"facture {f.Numero}", b.Texte);
        Assert.Contains("24,800 DT", b.Texte.Replace('\u202f', ' ').Replace('\u00a0', ' '));   // 20 HT + 19 % + timbre 1
        var lien = b.Texte.Split('\n').Single(l => l.StartsWith("https://gc.example/Partage/Document?t="));
        Assert.Equal((DocumentWhatsApp.Facture, f.Id), _service.Lire(lien[(lien.IndexOf("?t=") + 3)..]));
        Assert.EndsWith("Grossiste Nour", b.Texte);

        var p = await Db.ParametresSociete.SingleAsync(); p.WhatsAppLienDocument = false; await Db.SaveChangesAsync();
        Assert.DoesNotContain("Partage", (await _service.PreparerAsync(DocumentWhatsApp.Facture, f.Id, "https://gc.example", DateTime.Today))!.Texte);
        p.WhatsAppActif = false; await Db.SaveChangesAsync();
        await Assert.ThrowsAsync<InvalidOperationException>(() => _service.PreparerAsync(DocumentWhatsApp.Facture, f.Id, "https://gc.example", DateTime.Today));
    }

    [Fact]
    public async Task La_relance_liste_les_factures_en_retard_et_refuse_sans_retard()
    {
        var (client, f) = await FactureAsync(DateTime.Today.AddDays(-10));
        var b = await _service.PreparerAsync(DocumentWhatsApp.Relance, client.Id, "https://gc.example", DateTime.Today);
        Assert.Contains($"- {f.Numero}", b!.Texte);
        Assert.Contains("Total restant dû", b.Texte);
        await Assert.ThrowsAsync<InvalidOperationException>(() => _service.PreparerAsync(DocumentWhatsApp.Relance, client.Id, "https://gc.example", DateTime.Today.AddDays(-30)));
    }

    [Fact]
    public async Task Un_brouillon_ne_part_pas()
    {
        var (client, _) = await FactureAsync();
        var article = await Db.Articles.FirstAsync();
        var brouillon = await new FactureService(Db, new NumerotationSqlite(Db)).CreerDirecteAsync(client.Id, new[] { (article.ID, 1) });
        await Assert.ThrowsAsync<InvalidOperationException>(() => _service.PreparerAsync(DocumentWhatsApp.Facture, brouillon.Id, "https://x", DateTime.Today));
        Assert.Null(await _service.PreparerAsync(DocumentWhatsApp.Facture, 99999, "https://x", DateTime.Today));
    }
}
