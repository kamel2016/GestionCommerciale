using GestionCommerciale.Models;
using GestionCommerciale.Services;
using Microsoft.EntityFrameworkCore;

namespace GestionCommerciale.Tests;

/// <summary>
/// S12 : contenu des PDF de facture et d'avoir. L'en-tête vient des paramètres société, le net à payer est le TTC (les règlements et avoirs
/// postérieurs ne modifient pas la facture imprimée), la retenue prévue est une information, la TVA est récapitulée par taux.
/// </summary>
public class DocumentImprimableTests : ArticleTestBase
{
    private FactureService Factures() => new(Db, new NumerotationSqlite(Db));
    private DocumentImprimableFactory Fabrique() => new(Db);

    private async Task<int> FactureAsync(bool valider = true, bool retenue = false)
    {
        Db.ParametresSociete.Add(new ParametresSociete
        {
            RaisonSociale = "Electro Import SARL", MatriculeFiscale = "1234567A/A/M/000", RegistreCommerce = "B0123452026",
            Adresse = "5 rue de la Liberté, Tunis", Telephone = "71000000", Email = "contact@exemple.tn",
            TauxFodec = 1m, TimbreFiscal = 1.000m, RetenueActive = retenue
        });
        var client = new Client
        {
            Code = "CLI-PDF", Nom = "Client imprimé", Adresse = "Sfax", MatriculeFiscale = "7654321B/A/M/000",
            ModeFacturation = Enums.ModeFacturation.Passager, SoumisRetenueSource = retenue, TauxRetenueSource = retenue ? 1.5m : 0m
        };
        var a = new Article { Reference = "PDF-1", Libelle = "Écran", Quantite = 50, PrixVenteHT = 100m, TauxTVA = 19m, Fodec = true };
        var b = new Article { Reference = "PDF-2", Libelle = "Câble", Quantite = 50, PrixVenteHT = 10m, TauxTVA = 7m };
        Db.Clients.Add(client); Db.Articles.AddRange(a, b);
        await Db.SaveChangesAsync();
        var f = await Factures().CreerDirecteAsync(client.Id, new[] { (a.ID, retenue ? 20 : 2), (b.ID, 3) });
        Db.ChangeTracker.Clear();
        if (valider) { var (ok, e) = await Factures().ValiderAsync(f.Id); Assert.True(ok, e); Db.ChangeTracker.Clear(); }
        return f.Id;
    }

    [Fact]
    public async Task La_facture_reprend_la_societe_le_client_les_lignes_et_la_tva_par_taux()
    {
        var id = await FactureAsync();

        var d = await Fabrique().FactureAsync(id);

        Assert.Equal(("Electro Import SARL", "1234567A/A/M/000", "B0123452026"), (d.Societe.RaisonSociale, d.Societe.MatriculeFiscale, d.Societe.RegistreCommerce));
        Assert.Equal(("Client imprimé", "7654321B/A/M/000"), (d.ClientNom, d.ClientMatricule));
        Assert.Equal("FACTURE", d.Titre);
        Assert.StartsWith("FAC-", d.Numero);
        Assert.Null(d.Filigrane);
        Assert.Equal(2, d.Lignes.Count);
        // HT 200 + 30 = 230 ; FODEC 1 % de 200 = 2 ; TVA 19 % sur 200 = 38 et 7 % sur 30 = 2,1 ; timbre 1
        Assert.Equal((230.000m, 2.000m, 40.100m, 1.000m, 273.100m), (d.TotalHt, d.Fodec, d.TotalTva, d.Timbre, d.TotalTtc));
        Assert.Equal(new[] { (7m, 30.000m, 2.100m), (19m, 200.000m, 38.000m) }, d.RecapTva.Select(r => (r.TauxTVA, r.BaseHT, r.MontantTVA)));
        Assert.Equal("Deux cent soixante-treize dinars et cent millimes", d.MontantEnLettres);
    }

    [Fact]
    public async Task Le_recap_tva_reste_juste_si_le_taux_de_fodec_des_parametres_change_apres_la_validation()
    {
        var id = await FactureAsync();
        using (var s = AutreSession()) { var p = await s.ParametresSociete.SingleAsync(); p.TauxFodec = 5m; p.BaseTvaInclutFodec = true; await s.SaveChangesAsync(); }

        var d = await Fabrique().FactureAsync(id);

        Assert.Equal(40.100m, d.RecapTva.Sum(r => r.MontantTVA));
    }

    [Fact]
    public async Task Le_net_a_payer_est_le_ttc_meme_apres_un_reglement_et_la_retenue_est_en_information()
    {
        var id = await FactureAsync(retenue: true);
        await new ReglementService(Db).AjouterAsync(new Reglement { FactureId = id, Montant = 100m, Mode = Models.Enums.ModeReglement.Virement });
        Db.ChangeTracker.Clear();

        var d = await Fabrique().FactureAsync(id);

        Assert.Equal(d.TotalTtc, d.NetAPayer);
        Assert.Equal(1.5m, d.TauxRetenue);
        Assert.True(d.Retenue > 0);
        Assert.Equal(d.TotalTtc - d.Retenue, d.AEncaisser);
    }

    [Fact]
    public async Task Une_facture_brouillon_est_marquee_et_sans_numero()
    {
        var id = await FactureAsync(valider: false);

        var d = await Fabrique().FactureAsync(id);

        Assert.Equal(("BROUILLON", "BROUILLON"), (d.Filigrane, d.Numero));
    }

    [Fact]
    public async Task L_avoir_reference_la_facture_d_origine_avec_motif_et_sans_timbre()
    {
        var id = await FactureAsync();
        using var s = AutreSession();
        var ligne = await s.LignesFacture.AsNoTracking().OrderBy(l => l.Id).FirstAsync();
        var avoirs = new AvoirService(Db, new NumerotationSqlite(Db));
        var avoir = await avoirs.CreerAsync(id, "Retour marchandise", new[] { (ligne.Id, 1, true) });
        Db.ChangeTracker.Clear();
        await avoirs.ValiderAsync(avoir.Id);
        Db.ChangeTracker.Clear();

        var d = await Fabrique().AvoirAsync(avoir.Id);

        var facture = await s.Factures.AsNoTracking().SingleAsync();
        Assert.Equal("AVOIR", d.Titre);
        Assert.StartsWith("AV-", d.Numero);
        Assert.Equal($"Avoir sur la facture {facture.Numero} du {facture.Date:dd/MM/yyyy}", d.Reference);
        Assert.Equal("Retour marchandise", d.Motif);
        Assert.Equal((0m, 0m), (d.Timbre, d.Retenue));
        Assert.Equal(d.TotalTva, d.RecapTva.Sum(r => r.MontantTVA));
    }

    [Fact]
    public async Task Un_document_inconnu_est_signale()
    {
        await Assert.ThrowsAsync<InvalidOperationException>(() => Fabrique().FactureAsync(999));
        await Assert.ThrowsAsync<InvalidOperationException>(() => Fabrique().AvoirAsync(999));
    }

    [Fact]
    public async Task Les_deux_pdf_se_generent()
    {
        QuestPDF.Settings.License = QuestPDF.Infrastructure.LicenseType.Community;
        var id = await FactureAsync();

        var pdf = await new FacturePdfService(Db).GenererAsync(id);

        Assert.Equal("%PDF", System.Text.Encoding.ASCII.GetString(pdf, 0, 4));
        // Aperçu en image, pour relecture à l'oeil (dossier donné par la variable GC_APERCU_PDF).
        var dossier = Environment.GetEnvironmentVariable("GC_APERCU_PDF");
        if (dossier != null)
        {
            var i = 0;
            foreach (var image in QuestPDF.Fluent.GenerateExtensions.GenerateImages(DocumentPdf.Composer(await Fabrique().FactureAsync(id), null)))
                File.WriteAllBytes(Path.Combine(dossier, $"facture{i++}.png"), image);
        }
    }
}
