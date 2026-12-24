using System.Net;
using System.Text;
using GestionCommerciale.Data;
using GestionCommerciale.Enums;
using GestionCommerciale.Models;
using GestionCommerciale.Models.Enums;
using GestionCommerciale.Securite;
using GestionCommerciale.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace GestionCommerciale.Tests;

/// <summary>S62 : rapprochement bancaire (lecture du relevé, doublons, correspondances automatiques et manuelles).</summary>
public sealed partial class SecuriteTests
{
    [Theory]
    [InlineData("1 234,567", 1234.567)]
    [InlineData("1.234,567", 1234.567)]
    [InlineData("1,234.567", 1234.567)]
    [InlineData("-12.5", -12.5)]
    [InlineData("(12,500)", -12.5)]
    [InlineData("250,000 DT", 250)]
    public void S62_lecture_des_montants(string texte, double attendu)
    {
        Assert.True(RapprochementService.LireMontant(texte, out var m));
        Assert.Equal((decimal)attendu, m);
    }

    [Fact]
    public void S62_lecture_d_un_releve_csv_avec_debit_et_credit()
    {
        var csv = "Relevé de compte BIAT\nSolde au 01/12/2026;;;;12 000,000\nDate opération;Date valeur;Libellé;Débit;Crédit\n"
                + "03/12/2026;04/12/2026;VIR RECU STE CLIENTE SA;;1 500,000\n05/12/2026;05/12/2026;FRAIS TENUE DE COMPTE;12,500;\nTotal;;;12,500;1 500,000\n";
        var r = RapprochementService.Lire(new MemoryStream(Encoding.UTF8.GetBytes(csv)), "releve.csv");
        Assert.Null(r.Erreur);
        Assert.Equal(2, r.Lignes.Count);
        Assert.Equal((new DateTime(2026, 12, 3), "VIR RECU STE CLIENTE SA", 1500m), (r.Lignes[0].Date, r.Lignes[0].Libelle, r.Lignes[0].Montant));
        Assert.Equal(-12.5m, r.Lignes[1].Montant);
        Assert.Contains("Colonnes introuvables", RapprochementService.Lire(new MemoryStream(Encoding.UTF8.GetBytes("a;b\n1;2\n")), "x.csv").Erreur);
        Assert.Contains("Format non pris en charge", RapprochementService.Lire(new MemoryStream([1, 2]), "x.pdf").Erreur);
    }

    private async Task<(int virement, int paiement)> PreparerBanqueAsync()
    {
        using var scope = _app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var client = new Client { Code = "C62", Nom = "Société Cliente" };
        var fournisseur = new Fournisseur { Nom = "Grossiste Fournisseur", EstActif = true };
        db.AddRange(client, fournisseur);
        await db.SaveChangesAsync();
        var f = new Facture { Numero = "FAC-2026-00062", Date = new DateTime(2026, 12, 1), ClientId = client.Id, Statut = StatutFacture.Validee, TotalHt = 2000m, TotalTtc = 2380m };
        db.Factures.Add(f);
        var fa = new FactureAchat { Numero = "FA-2026-00062", ReferenceFournisseur = "F-889", FournisseurId = fournisseur.Id };
        db.Add(fa);
        await db.SaveChangesAsync();
        var virement = new Reglement { FactureId = f.Id, DateReglement = new DateTime(2026, 12, 2), Montant = 1500m, Mode = ModeReglement.Virement };
        db.Reglements.AddRange(virement,
            new Reglement { FactureId = f.Id, DateReglement = new DateTime(2026, 12, 3), Montant = 300m, Mode = ModeReglement.Cheque, Reference = "1111111", NumeroRemise = "REM-2026-00007", DateRemise = new DateTime(2026, 12, 6), Etat = EtatEffet.Remis },
            new Reglement { FactureId = f.Id, DateReglement = new DateTime(2026, 12, 3), Montant = 200m, Mode = ModeReglement.Cheque, Reference = "2222222", NumeroRemise = "REM-2026-00007", DateRemise = new DateTime(2026, 12, 6), Etat = EtatEffet.Remis },
            // Deux virements identiques : ambigu, jamais rapproché automatiquement.
            new Reglement { FactureId = f.Id, DateReglement = new DateTime(2026, 12, 10), Montant = 90m, Mode = ModeReglement.Virement },
            new Reglement { FactureId = f.Id, DateReglement = new DateTime(2026, 12, 11), Montant = 90m, Mode = ModeReglement.Virement });
        var paiement = new PaiementFournisseur { FactureAchatId = fa.Id, DatePaiement = new DateTime(2026, 12, 4), Montant = 800m, Mode = ModeReglement.Virement, Reference = "VIR-889" };
        db.PaiementsFournisseur.Add(paiement);
        await db.SaveChangesAsync();
        return (virement.Id, paiement.Id);
    }

    [Fact]
    public async Task S62_import_sans_doublon_et_rapprochement_automatique()
    {
        var (virement, paiement) = await PreparerBanqueAsync();
        var lignes = new List<LigneLue>
        {
            new(new DateTime(2026, 12, 4), "VIR RECU SOCIETE CLIENTE", null, 1500m),
            new(new DateTime(2026, 12, 8), "REMISE CHEQUES REM-2026-00007", null, 500m),
            new(new DateTime(2026, 12, 5), "VIREMENT EMIS VIR-889", null, -800m),
            new(new DateTime(2026, 12, 12), "VIR RECU", null, 90m),
            new(new DateTime(2026, 12, 9), "FRAIS TENUE DE COMPTE", null, -12.5m),
            new(new DateTime(2026, 12, 9), "FRAIS TENUE DE COMPTE", null, -12.5m)   // deux frais identiques le même jour : deux lignes
        };
        using var scope = _app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var service = new RapprochementService(db);
        var r = await service.ImporterAsync("BIAT courant", lignes, "admin");
        Assert.Equal((6, 0, 3), (r.Ajoutees, r.Doublons, r.RapprocheesAuto));
        Assert.Equal((0, 6), ((await service.ImporterAsync("BIAT courant", lignes, "admin")).Ajoutees, (await db.LignesBanque.CountAsync())));

        var toutes = await db.LignesBanque.AsNoTracking().ToListAsync();
        Assert.Equal(virement, toutes.Single(l => l.Montant == 1500m).ReglementId);
        Assert.Equal("REM-2026-00007", toutes.Single(l => l.Montant == 500m).NumeroRemise);
        Assert.Equal(paiement, toutes.Single(l => l.Montant == -800m).PaiementFournisseurId);
        var ambigu = toutes.Single(l => l.Montant == 90m);
        Assert.Equal(StatutLigneBanque.ARapprocher, ambigu.Statut);
        Assert.Equal(2, (await service.CandidatsAsync(ambigu)).Count);

        // Pointage manuel, puis la pièce n'est plus proposée ailleurs ; défaire la rend de nouveau disponible.
        var cle = (await service.CandidatsAsync(ambigu))[0].Cle;
        Assert.Null(await service.RapprocherAsync(ambigu.Id, cle, "admin"));
        Assert.Equal("Cette ligne est déjà traitée.", await service.RapprocherAsync(ambigu.Id, cle, "admin"));
        var frais = toutes.Where(l => l.Montant == -12.5m).ToList();
        Assert.Contains("Indiquez", await service.SansPieceAsync(frais[0].Id, " ", "admin"));
        Assert.Null(await service.SansPieceAsync(frais[0].Id, "Frais bancaires", "admin"));
        Assert.Null(await service.DefaireAsync(ambigu.Id));
        Assert.Equal(2, (await service.CandidatsAsync(await db.LignesBanque.AsNoTracking().SingleAsync(l => l.Id == ambigu.Id))).Count);

        // Pièces non vues : le second virement de 90 DT n'est passé sur aucun relevé.
        var nonVues = await service.PiecesNonVuesAsync(new DateTime(2027, 1, 31));
        Assert.Equal(2, nonVues.Count(p => p.Montant == 90m));
    }

    [Fact]
    public async Task S62_page_reservee_a_l_administrateur_et_import_par_formulaire()
    {
        await PreparerBanqueAsync();
        var admin = await ConnecteAsync("admin-s62@test.tn", Roles.Admin);
        var page = await admin.GetAsync("/Banque");
        Assert.Equal(HttpStatusCode.OK, page.StatusCode);
        var html = await page.Content.ReadAsStringAsync();
        var jeton = System.Text.RegularExpressions.Regex.Match(html, "name=\"__RequestVerificationToken\" type=\"hidden\" value=\"([^\"]+)\"").Groups[1].Value;
        using var contenu = new MultipartFormDataContent
        {
            { new StringContent(jeton), "__RequestVerificationToken" },
            { new StringContent("BIAT courant"), "compteImport" },
            { new ByteArrayContent(Encoding.UTF8.GetBytes("Date;Libellé;Montant\n04/12/2026;VIR RECU SOCIETE CLIENTE;1500,000\n")), "fichier", "releve.csv" }
        };
        var r = await admin.PostAsync("/Banque?handler=Importer", contenu);
        Assert.Equal(HttpStatusCode.Redirect, r.StatusCode);
        var suite = WebUtility.HtmlDecode(await admin.GetStringAsync(r.Headers.Location!.ToString()));
        Assert.Contains("1 opération ajoutée. 1 rapprochée automatiquement.", suite);

        var vente = await ConnecteAsync("vente-s62@test.tn", Roles.Vente);
        Assert.Contains("AccesRefuse", (await vente.GetAsync("/Banque")).Headers.Location!.ToString());
    }
}
