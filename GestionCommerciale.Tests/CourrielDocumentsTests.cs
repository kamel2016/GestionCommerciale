using GestionCommerciale.Enums;
using GestionCommerciale.Infrastructure;
using GestionCommerciale.Models;
using GestionCommerciale.Models.Enums;
using GestionCommerciale.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;

namespace GestionCommerciale.Tests;

/// <summary>Faux serveur d'envoi : garde les e-mails, ou échoue sur demande.</summary>
internal sealed class EnvoiCourrielFactice : IEnvoiCourriel
{
    public bool EstConfigure { get; set; } = true;
    public bool Echouer { get; set; }
    public string? Expediteur => "Test <test@pme.tn>";
    public List<Courriel> Envoyes { get; } = new();

    public Task EnvoyerAsync(Courriel courriel, CancellationToken ct = default)
    {
        if (Echouer) throw new System.Net.Sockets.SocketException(10061);
        Envoyes.Add(courriel);
        return Task.CompletedTask;
    }
}

/// <summary>S28 : envoi d'une facture, d'un avoir ou d'un devis par e-mail (PDF joint, journal, devis marqué envoyé).</summary>
public class CourrielDocumentsTests : ArticleTestBase
{
    private readonly EnvoiCourrielFactice _envoi = new();

    private CourrielDocuments Service()
    {
        QuestPDF.Settings.License = QuestPDF.Infrastructure.LicenseType.Community;
        return new CourrielDocuments(Db, new FacturePdfService(Db), _envoi, new DevisService(Db, new NumerotationSqlite(Db)),
            new Securite.Journal(Db, new HttpContextAccessor()));
    }

    private async Task<(int Client, int Article)> DonneesAsync()
    {
        Db.ParametresSociete.Add(new ParametresSociete { RaisonSociale = "PME Test SARL", MatriculeFiscale = "1234567/A/B/M/000", Adresse = "Tunis", Email = "contact@pme.tn", TimbreFiscal = 1m });
        var c = new Client { Code = "CLI-MAIL", Nom = "Client courriel", Email = "client@exemple.tn", ModeFacturation = ModeFacturation.Passager };
        var a = new Article { Reference = "ART-MAIL", Libelle = "Article courriel", Quantite = 20, PrixVenteHT = 100m, TauxTVA = 19m };
        Db.AddRange(c, a);
        await Db.SaveChangesAsync();
        Db.ChangeTracker.Clear();
        return (c.Id, a.ID);
    }

    private async Task<int> DevisAsync(int client, int article)
    {
        var d = await new DevisService(Db, new NumerotationSqlite(Db)).CreerAsync(new Devis
        {
            ClientId = client, DateDevis = DateTime.Today, DateValidite = DateTime.Today.AddDays(30),
            Lignes = { new LigneDevis { ArticleId = article, Designation = "Article courriel", Quantite = 2, PrixUnitaireHT = 100m, TauxTVA = 19m } }
        }, "test");
        Db.ChangeTracker.Clear();
        return d.Id;
    }

    [Fact]
    public async Task Le_devis_part_en_PDF_au_client_est_note_au_journal_et_passe_a_Envoye()
    {
        var (client, article) = await DonneesAsync();
        var id = await DevisAsync(client, article);

        var brouillon = await Service().PreparerAsync(DocumentEnvoye.Devis, id);
        Assert.Equal("client@exemple.tn", brouillon!.A);
        Assert.Contains("238,000 DT TTC", brouillon.Texte);
        Assert.Contains("PME Test SARL", brouillon.Texte);

        var message = await Service().EnvoyerAsync(DocumentEnvoye.Devis, id, brouillon.A!, null, brouillon.Objet, brouillon.Texte);

        var envoye = Assert.Single(_envoi.Envoyes);
        Assert.Equal("client@exemple.tn", envoye.A);
        Assert.Equal("contact@pme.tn", envoye.RepondreA);
        var piece = Assert.Single(envoye.Pieces);
        Assert.Equal($"Devis-DEV-{DateTime.Today.Year}-00001.pdf", piece.Nom);
        Assert.Equal("%PDF", System.Text.Encoding.ASCII.GetString(piece.Contenu, 0, 4));
        Assert.Contains("marqué comme envoyé", message);
        using var s = AutreSession();
        Assert.Equal(StatutDevis.Envoye, (await s.Devis.SingleAsync(d => d.Id == id)).Statut);
        Assert.Contains(await s.Journal.ToListAsync(), j => j.Action == "Envoi par e-mail" && j.Detail.Contains("client@exemple.tn"));
    }

    [Fact]
    public async Task Une_facture_brouillon_ne_part_pas_une_facture_validee_part()
    {
        var (client, article) = await DonneesAsync();
        var factures = new FactureService(Db, new NumerotationSqlite(Db));
        var f = await factures.CreerDirecteAsync(client, new[] { (article, 1) });
        Db.ChangeTracker.Clear();

        await Assert.ThrowsAsync<InvalidOperationException>(() => Service().PreparerAsync(DocumentEnvoye.Facture, f.Id));

        var (ok, erreur) = await factures.ValiderAsync(f.Id);
        Assert.True(ok, erreur);
        Db.ChangeTracker.Clear();
        var b = await Service().PreparerAsync(DocumentEnvoye.Facture, f.Id);
        var message = await Service().EnvoyerAsync(DocumentEnvoye.Facture, f.Id, "compta@client.tn", "direction@client.tn", b!.Objet, b.Texte);
        Assert.Equal($"Facture {b.Numero} envoyée à compta@client.tn.", message);
        var envoye = Assert.Single(_envoi.Envoyes);
        Assert.Equal("direction@client.tn", envoye.Copie);
        Assert.StartsWith("Facture-FAC-", envoye.Pieces.Single().Nom);
    }

    [Theory]
    [InlineData("pas-une-adresse")]
    [InlineData("a@b.tn, c@d.tn")]
    [InlineData("")]
    public async Task Une_adresse_invalide_ou_multiple_est_refusee_sans_rien_envoyer(string adresse)
    {
        var (client, article) = await DonneesAsync();
        var id = await DevisAsync(client, article);
        await Assert.ThrowsAsync<InvalidOperationException>(() => Service().EnvoyerAsync(DocumentEnvoye.Devis, id, adresse, null, "Objet", "Texte"));
        Assert.Empty(_envoi.Envoyes);
    }

    [Fact]
    public async Task Sans_reglages_ou_si_le_serveur_refuse_rien_ne_change()
    {
        var (client, article) = await DonneesAsync();
        var id = await DevisAsync(client, article);

        _envoi.EstConfigure = false;
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => Service().EnvoyerAsync(DocumentEnvoye.Devis, id, "client@exemple.tn", null, "Objet", "Texte"));
        Assert.Contains("pas configuré", ex.Message);

        _envoi.EstConfigure = true; _envoi.Echouer = true;
        ex = await Assert.ThrowsAsync<InvalidOperationException>(() => Service().EnvoyerAsync(DocumentEnvoye.Devis, id, "client@exemple.tn", null, "Objet", "Texte"));
        Assert.Contains("n'a pas pu être envoyé", ex.Message);

        using var s = AutreSession();
        Assert.Equal(StatutDevis.Brouillon, (await s.Devis.SingleAsync(d => d.Id == id)).Statut);
        Assert.DoesNotContain(await s.Journal.ToListAsync(), j => j.Action == "Envoi par e-mail");
    }

    [Fact]
    public void Les_reglages_ne_sont_complets_qu_avec_un_serveur_et_un_expediteur()
    {
        Assert.False(new ReglagesCourriel().EstConfigure);
        Assert.False(new ReglagesCourriel { Serveur = "smtp.x.tn" }.EstConfigure);
        Assert.True(new ReglagesCourriel { Serveur = "smtp.x.tn", Expediteur = "f@x.tn" }.EstConfigure);
        Assert.Equal(587, new ReglagesCourriel().Port);
    }
}
