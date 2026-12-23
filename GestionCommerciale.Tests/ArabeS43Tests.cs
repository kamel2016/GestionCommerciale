using GestionCommerciale.Enums;
using GestionCommerciale.Models;
using GestionCommerciale.Services;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using QuestPDF.Fluent;

namespace GestionCommerciale.Tests;

/// <summary>S43 : documents bilingues, langue du client, messages WhatsApp en arabe, dictionnaire.</summary>
public sealed class ArabeS43Tests : ArticleTestBase
{
    public ArabeS43Tests() => QuestPDF.Settings.License = QuestPDF.Infrastructure.LicenseType.Community;

    private static DocumentImprimable Exemple(bool bilingue) => new()
    {
        Titre = "FACTURE", Numero = "FAC-2026-00042", Date = new DateTime(2026, 12, 23), Echeance = new DateTime(2027, 1, 22),
        Bilingue = bilingue,
        Societe = new ParametresSociete { RaisonSociale = "Grossiste Nour", MatriculeFiscale = "1234567A/A/M/000", Adresse = "Route de Tunis, Sfax" },
        ClientNom = "مغازة السلام", ClientAdresse = "Sfax", ClientMatricule = "7654321B/A/M/000",
        Lignes = { new LigneImprimee("Huile d'olive 1 L", 12, 9.5m, 0, 19, 114m) },
        RecapTva = { new GestionCommerciale.Helpers.LigneTVA(19, 114m, 21.66m) },
        TotalHt = 114m, TotalTva = 21.66m, Timbre = 1m, TotalTtc = 136.66m
    };

    private static string TextePdf(byte[] pdf) => System.Text.Encoding.Latin1.GetString(pdf);

    [Fact]
    public void Un_document_bilingue_embarque_la_police_arabe_et_pas_un_document_francais()
    {
        var bilingue = DocumentPdf.Composer(Exemple(true), null).GeneratePdf();
        var francais = DocumentPdf.Composer(Exemple(false), null).GeneratePdf();
        Assert.StartsWith("%PDF", TextePdf(bilingue));
        Assert.Contains("IBMPlexSansArabic", TextePdf(bilingue));
        var dossier = Environment.GetEnvironmentVariable("GC_PDF_SORTIE");
        if (dossier != null) File.WriteAllBytes(Path.Combine(dossier, "facture-bilingue.pdf"), bilingue);
        Assert.True(bilingue.Length > francais.Length);
    }

    /// <summary>Chaque texte passé à Lg.T("…") dans une page a sa traduction (sinon il resterait en français).</summary>
    [Fact]
    public void Chaque_texte_des_pages_traduites_a_sa_traduction()
    {
        var racine = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../GestionCommerciale/Pages"));
        var manquants = Directory.EnumerateFiles(racine, "*.cshtml", SearchOption.AllDirectories)
            .Concat(Directory.EnumerateFiles(racine, "*.cshtml.cs", SearchOption.AllDirectories))
            .SelectMany(f => System.Text.RegularExpressions.Regex.Matches(File.ReadAllText(f), @"(?:Lg|_lg)\.T\(""((?:[^""\\]|\\.)*)""")
                .Select(m => (Fichier: Path.GetFileName(f), Texte: m.Groups[1].Value.Replace("\\\"", "\""))))
            .Where(x => !Traductions.Existe(x.Texte))
            .ToList();
        Assert.True(manquants.Count == 0, string.Join("\n", manquants.Select(m => $"{m.Fichier} : {m.Texte}")));
        Assert.Equal("المتبقي للدفع", Traductions.Arabe("Reste à payer"));
        Assert.Equal("Texte inconnu", Traductions.Arabe("Texte inconnu"));
    }

    private async Task<(Client Client, Facture Facture)> FactureAsync(LangueClient langue, bool bilingueSociete = false)
    {
        Db.ParametresSociete.Add(new ParametresSociete { RaisonSociale = "Grossiste Nour", MatriculeFiscale = "MF", Adresse = "Sfax", TimbreFiscal = 1m, DocumentsBilingues = bilingueSociete });
        var client = new Client { Code = "CLI-AR", Nom = "مغازة السلام", Mobile = "22 333 444", Langue = langue, ModeFacturation = ModeFacturation.Passager };
        var article = new Article { Reference = "AR-1", Libelle = "Article", Quantite = 50, PrixVenteHT = 10m, TauxTVA = 19m };
        Db.Clients.Add(client); Db.Articles.Add(article);
        await Db.SaveChangesAsync();
        var factures = new FactureService(Db, new NumerotationSqlite(Db));
        var f = await factures.CreerDirecteAsync(client.Id, new[] { (article.ID, 2) });
        var (ok, err) = await factures.ValiderAsync(f.Id); Assert.True(ok, err);
        Db.ChangeTracker.Clear();
        return (client, await Db.Factures.AsNoTracking().SingleAsync(x => x.Id == f.Id));
    }

    [Theory]
    [InlineData(LangueClient.Francais, false, false)]
    [InlineData(LangueClient.Arabe, false, true)]
    [InlineData(LangueClient.Francais, true, true)]
    public async Task Le_document_est_bilingue_pour_un_client_arabe_ou_si_la_societe_le_demande(LangueClient langue, bool societe, bool attendu)
    {
        var (_, f) = await FactureAsync(langue, societe);
        Assert.Equal(attendu, (await new DocumentImprimableFactory(Db).FactureAsync(f.Id)).Bilingue);
    }

    [Fact]
    public async Task Le_message_whatsapp_d_un_client_arabe_est_en_arabe()
    {
        var (_, f) = await FactureAsync(LangueClient.Arabe);
        var service = new WhatsAppService(Db, new EphemeralDataProtectionProvider());
        var b = await service.PreparerAsync(DocumentWhatsApp.Facture, f.Id, "https://gc.example", DateTime.Today);
        Assert.StartsWith("مرحبا،", b!.Texte);
        Assert.Contains($"فاتورتنا {f.Numero}", b.Texte);
        Assert.Contains("د.ت", b.Texte);
        Assert.Contains("/Partage/Document?t=", b.Texte);
        Assert.EndsWith("Grossiste Nour", b.Texte);
    }
}
