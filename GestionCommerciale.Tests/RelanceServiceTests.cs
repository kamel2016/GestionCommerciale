using GestionCommerciale.Enums;
using GestionCommerciale.Models;
using GestionCommerciale.Models.Enums;
using GestionCommerciale.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;

namespace GestionCommerciale.Tests;

/// <summary>S29 : relances des factures en retard (même règle que l'échéancier), notées au journal, lettre PDF, e-mail.</summary>
public class RelanceServiceTests : ArticleTestBase
{
    private readonly EnvoiCourrielFactice _envoi = new();
    private static readonly DateTime Jour = new(2026, 12, 23);

    private RelanceService Service()
    {
        QuestPDF.Settings.License = QuestPDF.Infrastructure.LicenseType.Community;
        return new RelanceService(Db, new EcheancierService(Db), new Securite.Journal(Db, new HttpContextAccessor()), _envoi, new FacturePdfService(Db));
    }

    private async Task<int> ClientAsync(string nom, string? email = "client@exemple.tn")
    {
        if (!await Db.ParametresSociete.AnyAsync())
            Db.ParametresSociete.Add(new ParametresSociete { RaisonSociale = "PME Test SARL", MatriculeFiscale = "1234567/A/B/M/000", Adresse = "Tunis", TimbreFiscal = 1m });
        var c = new Client { Code = "CLI-" + Guid.NewGuid().ToString("N")[..8], Nom = nom, Email = email, ModeFacturation = ModeFacturation.Passager };
        Db.Clients.Add(c);
        await Db.SaveChangesAsync();
        Db.ChangeTracker.Clear();
        return c.Id;
    }

    /// <summary>Facture validée de 100 DT HT (reste dû 120) dont l'échéance est fixée à <paramref name="echeance"/>.</summary>
    private async Task<int> FactureAsync(int client, DateTime echeance)
    {
        var a = new Article { Reference = "RL-" + Guid.NewGuid().ToString("N")[..8], Libelle = "Article", Quantite = 50, PrixVenteHT = 100m, TauxTVA = 19m };
        Db.Articles.Add(a);
        await Db.SaveChangesAsync();
        var service = new FactureService(Db, new NumerotationSqlite(Db));
        var f = await service.CreerDirecteAsync(client, new[] { (a.ID, 1) });
        Db.ChangeTracker.Clear();
        var (ok, erreur) = await service.ValiderAsync(f.Id);
        Assert.True(ok, erreur);
        Db.ChangeTracker.Clear();
        var facture = await Db.Factures.SingleAsync(x => x.Id == f.Id);
        facture.DateEcheance = echeance;
        await Db.SaveChangesAsync();
        Db.ChangeTracker.Clear();
        return f.Id;
    }

    [Fact]
    public async Task Seuls_les_clients_ayant_une_facture_echue_sont_a_relancer_du_plus_ancien_retard_au_plus_recent()
    {
        var a = await ClientAsync("Client A");
        var b = await ClientAsync("Client B");
        var c = await ClientAsync("Client C");
        await FactureAsync(a, Jour.AddDays(-10));
        await FactureAsync(a, Jour.AddDays(-45));
        await FactureAsync(b, Jour.AddDays(-90));
        await FactureAsync(c, Jour);              // échéance aujourd'hui : pas encore en retard

        var liste = await Service().ListerAsync(Jour);

        Assert.Equal(new[] { "Client B", "Client A" }, liste.Select(x => x.Nom));
        var clientA = liste.Single(x => x.ClientId == a);
        Assert.Equal(2, clientA.NbFactures);
        Assert.Equal(45, clientA.RetardMax);
        Assert.Equal(2 * 120m, clientA.ResteEnRetard);   // reste dû calculé comme l'échéancier
        Assert.Null(clientA.DerniereRelance);
    }

    [Fact]
    public async Task Une_relance_notee_au_journal_donne_la_date_de_derniere_relance_du_seul_client_concerne()
    {
        var a = await ClientAsync("Client A");
        var b = await ClientAsync("Client B");
        await FactureAsync(a, Jour.AddDays(-5));
        await FactureAsync(b, Jour.AddDays(-5));

        var dossier = await Service().DossierAsync(a, Jour);
        await Service().NoterAsync(dossier!, "appel téléphonique : promet de payer");

        var liste = await Service().ListerAsync(Jour);
        Assert.NotNull(liste.Single(x => x.ClientId == a).DerniereRelance);
        Assert.Equal(1, liste.Single(x => x.ClientId == a).NbRelances);
        Assert.Null(liste.Single(x => x.ClientId == b).DerniereRelance);
        var historique = (await Service().DossierAsync(a, Jour))!.Historique;
        Assert.Contains("promet de payer", Assert.Single(historique).Detail);
    }

    [Fact]
    public async Task L_e_mail_de_relance_joint_la_lettre_et_chaque_facture_en_retard()
    {
        var a = await ClientAsync("Client A");
        await FactureAsync(a, Jour.AddDays(-20));
        await FactureAsync(a, Jour.AddDays(-3));
        var dossier = await Service().DossierAsync(a, Jour);

        var texte = RelanceService.TexteParDefaut(dossier!);
        Assert.Contains("240,000 DT", texte);
        var message = await Service().EnvoyerAsync(dossier!, "client@exemple.tn", null, "Relance", texte);

        var envoye = Assert.Single(_envoi.Envoyes);
        Assert.Equal(3, envoye.Pieces.Count);
        Assert.StartsWith("Relance-", envoye.Pieces[0].Nom);
        Assert.All(envoye.Pieces, p => Assert.Equal("%PDF", System.Text.Encoding.ASCII.GetString(p.Contenu, 0, 4)));
        Assert.Contains("2 facture(s) jointe(s)", message);
        Assert.Equal(1, (await Service().ListerAsync(Jour)).Single().NbRelances);
    }

    [Fact]
    public async Task Sans_reglages_d_envoi_l_e_mail_est_refuse_mais_la_lettre_PDF_reste_possible()
    {
        var a = await ClientAsync("Client A");
        await FactureAsync(a, Jour.AddDays(-20));
        var dossier = await Service().DossierAsync(a, Jour);
        _envoi.EstConfigure = false;

        await Assert.ThrowsAsync<InvalidOperationException>(() => Service().EnvoyerAsync(dossier!, "client@exemple.tn", null, "Relance", "Texte"));
        var pdf = RelanceService.LettrePdf(dossier!, "Texte de la lettre");
        Assert.Equal("%PDF", System.Text.Encoding.ASCII.GetString(pdf, 0, 4));
        Assert.Equal(0, (await Service().ListerAsync(Jour)).Single().NbRelances);
    }
}
