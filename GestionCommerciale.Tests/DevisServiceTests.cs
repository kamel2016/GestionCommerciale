using GestionCommerciale.Enums;
using GestionCommerciale.Models;
using GestionCommerciale.Models.Enums;
using GestionCommerciale.Services;
using Microsoft.EntityFrameworkCore;

namespace GestionCommerciale.Tests;

/// <summary>
/// S27 : devis. Numéro DEV attribué à la création, totaux selon la règle unique (TVA arrondie par taux), cycle Brouillon → Envoyé →
/// Accepté → commande client, nouvelle version, expiration, PDF. Sous SQLite.
/// </summary>
public class DevisServiceTests : ArticleTestBase
{
    private DevisService Devis() => new(Db, new NumerotationSqlite(Db));

    private async Task<int> ArticleAsync(decimal prix, decimal tva, int stock = 50)
    {
        var a = new Article { Reference = "DV-" + Guid.NewGuid().ToString("N")[..8], Libelle = "Article " + prix, Quantite = stock, PrixVenteHT = prix, TauxTVA = tva };
        Db.Articles.Add(a);
        await Db.SaveChangesAsync();
        Db.ChangeTracker.Clear();
        return a.ID;
    }

    private async Task<int> ClientAsync(bool actif = true)
    {
        var c = new Client { Code = "CLI-" + Guid.NewGuid().ToString("N")[..8], Nom = "Client devis", ModeFacturation = ModeFacturation.EnCompte, EstActif = actif };
        Db.Clients.Add(c);
        await Db.SaveChangesAsync();
        Db.ChangeTracker.Clear();
        return c.Id;
    }

    private static LigneDevis Ligne(int article, int qte, decimal pu, decimal tva, decimal remise = 0)
        => new() { ArticleId = article, Designation = "Ligne", Quantite = qte, PrixUnitaireHT = pu, TauxTVA = tva, TauxRemise = remise };

    private async Task<Devis> CreerAsync(int? client, params LigneDevis[] lignes)
    {
        var d = await Devis().CreerAsync(new Devis
        {
            ClientId = client,
            NomProspect = client == null ? "Prospect SARL" : null,
            AdresseProspect = client == null ? "Sousse" : null,
            DateDevis = DateTime.Today,
            DateValidite = DateTime.Today.AddDays(30),
            Lignes = lignes.ToList()
        }, "vente@test.tn");
        Db.ChangeTracker.Clear();
        return d;
    }

    private async Task<Devis> LireAsync(int id)
    {
        using var s = AutreSession();
        return await s.Devis.AsNoTracking().Include(d => d.Lignes).SingleAsync(d => d.Id == id);
    }

    [Fact]
    public async Task La_creation_attribue_un_numero_DEV_et_laisse_le_devis_en_brouillon()
    {
        var a = await ArticleAsync(10m, 19m);
        var d = await CreerAsync(await ClientAsync(), Ligne(a, 2, 10m, 19m));

        Assert.Equal($"DEV-{DateTime.Today.Year}-00001", d.Numero);
        Assert.Equal(StatutDevis.Brouillon, d.Statut);
        Assert.Equal(1, d.Version);
        Assert.Equal("vente@test.tn", d.CreatedBy);
    }

    [Fact]
    public async Task La_TVA_du_devis_est_arrondie_par_taux_comme_sur_une_commande()
    {
        // Par ligne : 2 × arrondi(1,005 × 7 %) = 2 × 0,070 = 0,140. Par taux (règle de l'application) : arrondi(2,010 × 7 %) = 0,141.
        var a = await ArticleAsync(1.005m, 7m);
        var b = await ArticleAsync(1.005m, 7m);
        var d = await LireAsync((await CreerAsync(await ClientAsync(), Ligne(a, 1, 1.005m, 7m), Ligne(b, 1, 1.005m, 7m))).Id);

        Assert.Equal(2.010m, d.MontantHT);
        Assert.Equal(0.141m, d.MontantTVA);
        Assert.Equal(2.151m, d.MontantTTC);
    }

    [Fact]
    public async Task La_remise_de_ligne_est_deduite_du_HT()
    {
        var a = await ArticleAsync(10m, 19m);
        var d = await LireAsync((await CreerAsync(await ClientAsync(), Ligne(a, 3, 10m, 19m, remise: 10m))).Id);

        Assert.Equal(30.000m, d.MontantBrutHT);
        Assert.Equal(3.000m, d.MontantRemise);
        Assert.Equal(27.000m, d.MontantHT);
        Assert.Equal(5.130m, d.MontantTVA);
        Assert.Equal(32.130m, d.MontantTTC);
    }

    [Fact]
    public async Task Un_devis_sans_ligne_ou_avec_une_quantite_nulle_est_refuse()
    {
        var client = await ClientAsync();
        var a = await ArticleAsync(10m, 19m);
        await Assert.ThrowsAsync<InvalidOperationException>(() => CreerAsync(client));
        await Assert.ThrowsAsync<InvalidOperationException>(() => CreerAsync(client, Ligne(a, 0, 10m, 19m)));
        await Assert.ThrowsAsync<InvalidOperationException>(() => CreerAsync(client, Ligne(a, 1, 10m, 19m, remise: 120m)));
        // Constaté au parcours navigateur : deux lignes du même article empêchaient la commande (une ligne par article).
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => CreerAsync(client, Ligne(a, 1, 10m, 19m), Ligne(a, 2, 9m, 19m)));
        Assert.Equal(DevisService.MessageArticleEnDouble, ex.Message);
    }

    [Fact]
    public async Task Un_devis_accepte_devient_une_commande_avec_la_TVA_et_les_totaux_du_devis()
    {
        var a7 = await ArticleAsync(12.5m, 7m);
        var a19 = await ArticleAsync(100m, 19m);
        var client = await ClientAsync();
        var d = await CreerAsync(client, Ligne(a7, 4, 12.5m, 7m), Ligne(a19, 2, 100m, 19m));
        await Devis().EnvoyerAsync(d.Id);
        await Devis().AccepterAsync(d.Id);
        Db.ChangeTracker.Clear();

        var c = await Devis().TransformerEnCommandeAsync(d.Id, null, "vente@test.tn");

        using var s = AutreSession();
        var commande = await s.CommandesClient.AsNoTracking().Include(x => x.LignesCommande).SingleAsync(x => x.Id == c.Id);
        var devis = await s.Devis.AsNoTracking().SingleAsync(x => x.Id == d.Id);
        Assert.Equal(StatutCommande.EnAttente, commande.Statut);
        Assert.StartsWith($"CC-{DateTime.Today.Year}-", commande.NumeroCommande);
        Assert.Equal(new[] { 7m, 19m }, commande.LignesCommande.OrderBy(l => l.TauxTVA).Select(l => l.TauxTVA));   // avant S27 : 0 %
        Assert.Equal(devis.MontantHT, commande.MontantHT);
        Assert.Equal(devis.MontantTVA, commande.MontantTVA);
        Assert.Equal(devis.MontantTTC, commande.MontantTTC);
        Assert.Equal(StatutDevis.Transforme, devis.Statut);
        Assert.Equal(commande.Id, devis.CommandeClientId);
    }

    [Fact]
    public async Task La_remise_du_devis_est_reportee_dans_le_prix_unitaire_de_la_commande()
    {
        var a = await ArticleAsync(10m, 19m);
        var d = await CreerAsync(await ClientAsync(), Ligne(a, 3, 10m, 19m, remise: 10m));
        await Devis().AccepterAsync(d.Id);
        Db.ChangeTracker.Clear();

        var c = await Devis().TransformerEnCommandeAsync(d.Id, null, "x");

        using var s = AutreSession();
        var ligne = await s.LignesCommandeClient.AsNoTracking().SingleAsync(l => l.CommandeClientId == c.Id);
        Assert.Equal(9.000m, ligne.PrixUnitaire);
        Assert.Equal(27.000m, ligne.MontantLigne);
    }

    [Fact]
    public async Task Un_prospect_doit_etre_rattache_a_une_fiche_client_existante_aucune_fiche_n_est_creee_seule()
    {
        var a = await ArticleAsync(10m, 19m);
        var d = await CreerAsync(null, Ligne(a, 1, 10m, 19m));
        await Devis().AccepterAsync(d.Id);
        Db.ChangeTracker.Clear();
        var clientsAvant = await Db.Clients.CountAsync();

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => Devis().TransformerEnCommandeAsync(d.Id, null, "x"));
        Assert.Contains("client", ex.Message);
        Assert.Equal(clientsAvant, await Db.Clients.CountAsync());

        Db.ChangeTracker.Clear();
        var inactif = await ClientAsync(actif: false);
        await Assert.ThrowsAsync<InvalidOperationException>(() => Devis().TransformerEnCommandeAsync(d.Id, inactif, "x"));

        Db.ChangeTracker.Clear();
        var client = await ClientAsync();
        var c = await Devis().TransformerEnCommandeAsync(d.Id, client, "x");
        Assert.Equal(client, c.ClientId);
        Assert.Equal(client, (await LireAsync(d.Id)).ClientId);
    }

    [Fact]
    public async Task Seul_un_devis_accepte_se_transforme_et_un_devis_expire_ne_peut_pas_etre_accepte()
    {
        var a = await ArticleAsync(10m, 19m);
        var client = await ClientAsync();
        var d = await CreerAsync(client, Ligne(a, 1, 10m, 19m));
        await Assert.ThrowsAsync<InvalidOperationException>(() => Devis().TransformerEnCommandeAsync(d.Id, null, "x"));

        Db.ChangeTracker.Clear();
        var devis = await Db.Devis.SingleAsync(x => x.Id == d.Id);
        devis.DateDevis = DateTime.Today.AddDays(-40);
        devis.DateValidite = DateTime.Today.AddDays(-1);
        await Db.SaveChangesAsync();
        Db.ChangeTracker.Clear();
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => Devis().AccepterAsync(d.Id));
        Assert.Contains("expiré", ex.Message);
    }

    [Fact]
    public async Task Un_devis_envoye_dont_la_validite_est_passee_devient_expire()
    {
        var a = await ArticleAsync(10m, 19m);
        var d = await CreerAsync(await ClientAsync(), Ligne(a, 1, 10m, 19m));
        await Devis().EnvoyerAsync(d.Id);
        Db.ChangeTracker.Clear();
        var devis = await Db.Devis.SingleAsync(x => x.Id == d.Id);
        devis.DateDevis = DateTime.Today.AddDays(-40);
        devis.DateValidite = DateTime.Today.AddDays(-1);
        await Db.SaveChangesAsync();
        Db.ChangeTracker.Clear();

        Assert.Equal(1, await Devis().MarquerExpiresAsync());
        Assert.Equal(StatutDevis.Expire, (await LireAsync(d.Id)).Statut);
        Db.ChangeTracker.Clear();
        Assert.Equal(0, await Devis().MarquerExpiresAsync());
    }

    [Fact]
    public async Task Une_nouvelle_version_garde_le_numero_reprend_les_lignes_et_remplace_l_ancienne()
    {
        var a = await ArticleAsync(10m, 19m);
        var d = await CreerAsync(await ClientAsync(), Ligne(a, 3, 9.5m, 19m, remise: 5m));
        await Devis().EnvoyerAsync(d.Id);
        Db.ChangeTracker.Clear();

        var v2 = await Devis().NouvelleVersionAsync(d.Id, "x");
        Db.ChangeTracker.Clear();

        var lue = await LireAsync(v2.Id);
        Assert.Equal(d.Numero, lue.Numero);
        Assert.Equal(2, lue.Version);
        Assert.Equal($"{d.Numero}-V2", lue.NumeroComplet);
        Assert.Equal(StatutDevis.Brouillon, lue.Statut);
        Assert.Equal(9.5m, lue.Lignes.Single().PrixUnitaireHT);
        Assert.Equal(5m, lue.Lignes.Single().TauxRemise);
        Assert.Equal(StatutDevis.Remplace, (await LireAsync(d.Id)).Statut);
    }

    [Fact]
    public async Task Seul_un_brouillon_est_modifiable()
    {
        var a = await ArticleAsync(10m, 19m);
        var d = await CreerAsync(await ClientAsync(), Ligne(a, 1, 10m, 19m));

        await Devis().MettreAJourAsync(new Devis { Id = d.Id, ClientId = d.ClientId, DateDevis = DateTime.Today, DateValidite = DateTime.Today.AddDays(15), Lignes = { Ligne(a, 5, 10m, 19m) } });
        Db.ChangeTracker.Clear();
        Assert.Equal(50.000m, (await LireAsync(d.Id)).MontantHT);

        await Devis().EnvoyerAsync(d.Id);
        Db.ChangeTracker.Clear();
        await Assert.ThrowsAsync<InvalidOperationException>(() => Devis().MettreAJourAsync(new Devis { Id = d.Id, ClientId = d.ClientId, DateDevis = DateTime.Today, DateValidite = DateTime.Today, Lignes = { Ligne(a, 1, 10m, 19m) } }));
    }

    [Fact]
    public async Task Le_devis_imprime_porte_le_prospect_la_validite_et_la_mention_FODEC()
    {
        QuestPDF.Settings.License = QuestPDF.Infrastructure.LicenseType.Community;
        Db.ParametresSociete.Add(new ParametresSociete { RaisonSociale = "Société test", MatriculeFiscale = "1234567/A/B/M/000", Adresse = "Tunis" });
        await Db.SaveChangesAsync();
        var a = await ArticleAsync(10m, 19m);
        var d = await CreerAsync(null, Ligne(a, 2, 10m, 19m));

        var doc = await new DocumentImprimableFactory(Db).DevisAsync(d.Id);

        Assert.Equal("DEVIS", doc.Titre);
        Assert.Equal("Prospect SARL", doc.ClientNom);
        Assert.Equal("Valable jusqu'au", doc.LibelleEcheance);
        Assert.Equal("TOTAL TTC", doc.LibelleTotalFinal);
        Assert.Equal(23.800m, doc.TotalTtc);
        Assert.Contains(doc.Mentions, m => m.Contains("FODEC"));
        Assert.Single(doc.RecapTva);
        var pdf = await new FacturePdfService(Db).GenererDevisAsync(d.Id);
        Assert.Equal("%PDF", System.Text.Encoding.ASCII.GetString(pdf, 0, 4));
    }
}
