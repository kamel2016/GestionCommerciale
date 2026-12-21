using GestionCommerciale.Enums;
using GestionCommerciale.Models;
using GestionCommerciale.Models.Enums;
using GestionCommerciale.Services;
using Microsoft.EntityFrameworkCore;

namespace GestionCommerciale.Tests;

/// <summary>
/// S13 : avoirs. Un avoir corrige une facture VALIDÉE sans la modifier : lignes et quantités choisies (jamais plus que le facturé, avoirs
/// déjà faits compris), prix / remise / TVA / FODEC repris de la facture, remise globale de la facture, pas de timbre. Numéro « AV »
/// attribué à la validation seulement. Retour en stock au choix par ligne. L'avoir diminue le reste dû de la facture et est refusé s'il le
/// dépasse. Sous SQLite : ne prouve pas SQL Server.
/// </summary>
public class AvoirServiceTests : ArticleTestBase
{
    private NumerotationSqlite? _numerotation;

    private AvoirService Avoirs()
    {
        _numerotation = new NumerotationSqlite(Db);
        return new AvoirService(Db, _numerotation);
    }

    private FactureService Factures() => new(Db, new NumerotationSqlite(Db));

    private async Task ParametresAsync(decimal tauxFodec = 1m)
    {
        var p = await Db.ParametresSociete.FirstOrDefaultAsync();
        if (p == null) { p = new ParametresSociete { RaisonSociale = "Société test", MatriculeFiscale = "MF-TEST", Adresse = "Adresse de test" }; Db.ParametresSociete.Add(p); }
        p.TauxFodec = tauxFodec; p.BaseTvaInclutFodec = false; p.TimbreFiscal = 1.000m; p.RetenueActive = false;
        await Db.SaveChangesAsync();
        Db.ChangeTracker.Clear();
    }

    private async Task<int> ArticleAsync(decimal prix, decimal tva, int stock = 100, bool fodec = false)
    {
        var a = new Article { Reference = "AV-" + Guid.NewGuid().ToString("N")[..8], Libelle = "Article " + prix, Quantite = stock, PrixVenteHT = prix, TauxTVA = tva, Fodec = fodec };
        Db.Articles.Add(a);
        await Db.SaveChangesAsync();
        Db.ChangeTracker.Clear();
        return a.ID;
    }

    /// <summary>Facture directe VALIDÉE (stock déjà sorti). Retourne l'id de la facture.</summary>
    private async Task<int> FactureValideeAsync(params (int ArticleId, int Quantite)[] lignes)
    {
        var client = new Client { Code = "CLI-" + Guid.NewGuid().ToString("N")[..8], Nom = "Client avoir", ModeFacturation = ModeFacturation.Passager };
        Db.Clients.Add(client);
        await Db.SaveChangesAsync();
        var f = await Factures().CreerDirecteAsync(client.Id, lignes);
        Db.ChangeTracker.Clear();
        var (ok, erreur) = await Factures().ValiderAsync(f.Id);
        Assert.True(ok, erreur);
        Db.ChangeTracker.Clear();
        return f.Id;
    }

    private async Task<List<LigneFacture>> LignesFactureAsync(int factureId)
    {
        using var s = AutreSession();
        return await s.LignesFacture.AsNoTracking().Where(l => l.FactureId == factureId).OrderBy(l => l.Id).ToListAsync();
    }

    private async Task<Facture> FactureAsync(int id)
    {
        using var s = AutreSession();
        return await s.Factures.AsNoTracking().SingleAsync(f => f.Id == id);
    }

    private async Task<Avoir> LireAsync(int id)
    {
        using var s = AutreSession();
        return await s.Avoirs.AsNoTracking().Include(a => a.Lignes).SingleAsync(a => a.Id == id);
    }

    private async Task<int> StockAsync(int articleId)
    {
        using var s = AutreSession();
        return (await s.Articles.AsNoTracking().SingleAsync(a => a.ID == articleId)).Quantite;
    }

    // ------------------------------------------------------------------ création

    [Fact]
    public async Task Un_avoir_partiel_est_un_brouillon_sans_numero_ni_timbre_aux_prix_de_la_facture()
    {
        await ParametresAsync();
        var article = await ArticleAsync(100.000m, 19m);
        var facture = await FactureValideeAsync((article, 10));             // HT 1000, TVA 190, timbre 1, TTC 1191
        var lignes = await LignesFactureAsync(facture);
        using (var s = AutreSession()) { var a = await s.Articles.SingleAsync(); a.PrixVenteHT = 999m; await s.SaveChangesAsync(); }   // le prix de l'article change après coup

        var avoir = await Avoirs().CreerAsync(facture, "  Retour de 3 articles ", new[] { (lignes[0].Id, 3, true) });

        var lu = await LireAsync(avoir.Id);
        Assert.Equal((StatutAvoir.Brouillon, (string?)null, "Retour de 3 articles", facture), (lu.Statut, lu.Numero, lu.Motif, lu.FactureId));
        Assert.Equal((300.000m, 57.000m, 357.000m), (lu.TotalHt, lu.TotalTva, lu.TotalTtc));        // prix de la FACTURE (100), pas celui de l'article (999) ; aucun timbre
        var l = Assert.Single(lu.Lignes);
        Assert.Equal((lignes[0].Id, 3m, 100.000m, 19m, true), (l.LigneFactureId, l.Quantite, l.PrixUnitaireHt, l.TauxTva, l.RetourStock));
    }

    [Fact]
    public async Task La_remise_globale_de_la_facture_et_le_fodec_sont_repris_dans_l_avoir()
    {
        await ParametresAsync(tauxFodec: 1m);
        var article = await ArticleAsync(100.000m, 19m, fodec: true);
        var facture = await FactureValideeAsync((article, 10));
        using (var s = AutreSession()) { var f = await s.Factures.SingleAsync(); Assert.Equal(0m, f.RemiseGlobalePourcent); }
        var lignes = await LignesFactureAsync(facture);

        var avoir = await Avoirs().CreerAsync(facture, "Retour", new[] { (lignes[0].Id, 10, false) });   // tout le facturé

        var lu = await LireAsync(avoir.Id);
        var f0 = await FactureAsync(facture);
        Assert.Equal((f0.TotalHt, f0.MontantFodec, f0.TotalTva), (lu.TotalHt, lu.MontantFodec, lu.TotalTva));   // même calcul que la facture
        Assert.Equal(f0.TotalTtc - f0.TimbreFiscal, lu.TotalTtc);                                                // tout sauf le timbre
    }

    [Fact]
    public async Task Une_facture_non_validee_ou_inconnue_est_refusee()
    {
        await ParametresAsync();
        var article = await ArticleAsync(10m, 19m);
        var client = new Client { Code = "CLI-BR", Nom = "Client brouillon", ModeFacturation = ModeFacturation.Passager };
        Db.Clients.Add(client); await Db.SaveChangesAsync();
        var brouillon = await Factures().CreerDirecteAsync(client.Id, new[] { (article, 1) });
        Db.ChangeTracker.Clear();
        var lignes = await LignesFactureAsync(brouillon.Id);

        var ex1 = await Assert.ThrowsAsync<InvalidOperationException>(() => Avoirs().CreerAsync(brouillon.Id, "x", new[] { (lignes[0].Id, 1, false) }));
        var ex2 = await Assert.ThrowsAsync<InvalidOperationException>(() => Avoirs().CreerAsync(9999, "x", new[] { (1, 1, false) }));

        Assert.Contains("validée", ex1.Message);
        Assert.Contains("introuvable", ex2.Message);
        using var lecture = AutreSession();
        Assert.Equal(0, await lecture.Avoirs.CountAsync());
    }

    [Theory]
    [InlineData(null, 1)]
    [InlineData("   ", 1)]
    [InlineData("Motif", 0)]
    [InlineData("Motif", -2)]
    [InlineData("Motif", 11)]       // plus que les 10 facturés
    public async Task Motif_vide_quantite_nulle_negative_ou_superieure_au_facture_sont_refuses_et_rien_n_est_enregistre(string? motif, int quantite)
    {
        await ParametresAsync();
        var article = await ArticleAsync(10m, 19m);
        var facture = await FactureValideeAsync((article, 10));
        var lignes = await LignesFactureAsync(facture);

        await Assert.ThrowsAsync<InvalidOperationException>(() => Avoirs().CreerAsync(facture, motif, new[] { (lignes[0].Id, quantite, false) }));

        using var lecture = AutreSession();
        Assert.Equal(0, await lecture.Avoirs.CountAsync());
    }

    [Fact]
    public async Task Aucune_ligne_ou_une_ligne_d_une_autre_facture_est_refusee()
    {
        await ParametresAsync();
        var article = await ArticleAsync(10m, 19m);
        var f1 = await FactureValideeAsync((article, 5));
        var f2 = await FactureValideeAsync((article, 5));
        var lignesF2 = await LignesFactureAsync(f2);

        var vide = await Assert.ThrowsAsync<InvalidOperationException>(() => Avoirs().CreerAsync(f1, "x", Array.Empty<(int, int, bool)>()));
        var autre = await Assert.ThrowsAsync<InvalidOperationException>(() => Avoirs().CreerAsync(f1, "x", new[] { (lignesF2[0].Id, 1, false) }));

        Assert.Contains("aucune ligne", vide.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("n'appartient pas", autre.Message);
    }

    [Fact]
    public async Task Les_avoirs_deja_faits_comptent_dans_la_quantite_creditable_brouillons_compris()
    {
        await ParametresAsync();
        var article = await ArticleAsync(10m, 19m);
        var facture = await FactureValideeAsync((article, 10));
        var lignes = await LignesFactureAsync(facture);
        await Avoirs().CreerAsync(facture, "Premier", new[] { (lignes[0].Id, 6, false) });          // brouillon

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => Avoirs().CreerAsync(facture, "Second", new[] { (lignes[0].Id, 5, false) }));   // 6 + 5 > 10
        await Avoirs().CreerAsync(facture, "Second", new[] { (lignes[0].Id, 4, false) });            // 6 + 4 = 10 : accepté

        Assert.Contains("déjà", ex.Message);
        Assert.Contains("4", ex.Message);                                                              // il reste 4 à créditer
    }

    [Fact]
    public async Task Une_ancienne_facture_de_regle_1_est_refusee_avec_un_message_clair()
    {
        await ParametresAsync();
        var article = await ArticleAsync(10m, 19m);
        var facture = await FactureValideeAsync((article, 2));
        var lignes = await LignesFactureAsync(facture);
        using (var s = AutreSession()) { var f = await s.Factures.SingleAsync(); f.RegleCalcul = 1; await s.SaveChangesAsync(); }

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => Avoirs().CreerAsync(facture, "x", new[] { (lignes[0].Id, 1, false) }));

        Assert.Contains("ancienne", ex.Message);
    }

    // ------------------------------------------------------------------ validation

    [Fact]
    public async Task La_validation_donne_un_numero_AV_consecutif_diminue_le_reste_du_et_remet_en_stock_les_lignes_cochees_seulement()
    {
        await ParametresAsync();
        var a1 = await ArticleAsync(100.000m, 19m, stock: 50);
        var a2 = await ArticleAsync(20.000m, 19m, stock: 50);
        var facture = await FactureValideeAsync((a1, 10), (a2, 10));           // stock après facture : 40 et 40
        var lignes = await LignesFactureAsync(facture);
        var avoir = await Avoirs().CreerAsync(facture, "Retour partiel", new[] { (lignes[0].Id, 3, true), (lignes[1].Id, 2, false) });
        var avantReste = (await FactureAsync(facture)).ResteAPayer;
        Db.ChangeTracker.Clear();

        var (ok, erreur) = await Avoirs().ValiderAsync(avoir.Id);

        Assert.True(ok, erreur);
        var lu = await LireAsync(avoir.Id);
        Assert.Equal(StatutAvoir.Valide, lu.Statut);
        Assert.Matches(@"^AV-\d{4}-00001$", lu.Numero);
        Assert.Equal((43, 40), (await StockAsync(a1), await StockAsync(a2)));                          // +3 seulement pour la ligne cochée
        var f = await FactureAsync(facture);
        Assert.Equal(lu.TotalTtc, f.TotalAvoirs);
        Assert.Equal(avantReste - lu.TotalTtc, f.ResteAPayer);
        using var s = AutreSession();
        var mouvement = Assert.Single(await s.MouvementsStock.AsNoTracking().Where(m => m.ArticleId == a1 && m.Type == TypeMouvementStock.RetourClient).ToListAsync());
        Assert.Equal((3, lu.Numero), (mouvement.Quantite, mouvement.Reference));
    }

    [Fact]
    public async Task Deux_avoirs_valides_ont_des_numeros_consecutifs_et_le_total_des_avoirs_les_cumule()
    {
        await ParametresAsync();
        var article = await ArticleAsync(10m, 19m);
        var facture = await FactureValideeAsync((article, 10));
        var lignes = await LignesFactureAsync(facture);
        var a = await Avoirs().CreerAsync(facture, "A", new[] { (lignes[0].Id, 2, false) });
        var b = await Avoirs().CreerAsync(facture, "B", new[] { (lignes[0].Id, 3, false) });
        Db.ChangeTracker.Clear();

        await Avoirs().ValiderAsync(a.Id); Db.ChangeTracker.Clear();
        await Avoirs().ValiderAsync(b.Id);

        var (la, lb) = (await LireAsync(a.Id), await LireAsync(b.Id));
        Assert.EndsWith("-00001", la.Numero); Assert.EndsWith("-00002", lb.Numero);
        Assert.Equal(la.TotalTtc + lb.TotalTtc, (await FactureAsync(facture)).TotalAvoirs);
    }

    [Fact]
    public async Task Un_avoir_plus_grand_que_le_reste_du_est_refuse_a_la_validation_et_rien_ne_change()
    {
        await ParametresAsync();
        var article = await ArticleAsync(100.000m, 19m, stock: 50);
        var facture = await FactureValideeAsync((article, 10));                // TTC 1191
        using (var s = AutreSession())                                         // le client a tout payé
        {
            var f = await s.Factures.SingleAsync(); f.MontantRegle = f.TotalTtc; f.StatutPaiement = StatutPaiement.Payee; await s.SaveChangesAsync();
        }
        var lignes = await LignesFactureAsync(facture);
        var avoir = await Avoirs().CreerAsync(facture, "Retour", new[] { (lignes[0].Id, 3, true) });
        Db.ChangeTracker.Clear();

        var (ok, erreur) = await Avoirs().ValiderAsync(avoir.Id);

        Assert.False(ok);
        Assert.Contains("reste", erreur);
        var lu = await LireAsync(avoir.Id);
        Assert.Equal((StatutAvoir.Brouillon, (string?)null), (lu.Statut, lu.Numero));
        Assert.Equal(40, await StockAsync(article));                           // inchangé (50 - 10)
        Assert.Equal(0m, (await FactureAsync(facture)).TotalAvoirs);
    }

    [Fact]
    public async Task Un_avoir_deja_valide_ne_peut_pas_etre_valide_deux_fois()
    {
        await ParametresAsync();
        var article = await ArticleAsync(10m, 19m, stock: 50);
        var facture = await FactureValideeAsync((article, 10));
        var lignes = await LignesFactureAsync(facture);
        var avoir = await Avoirs().CreerAsync(facture, "x", new[] { (lignes[0].Id, 1, true) });
        Db.ChangeTracker.Clear();
        await Avoirs().ValiderAsync(avoir.Id);
        Db.ChangeTracker.Clear();

        var (ok, erreur) = await Avoirs().ValiderAsync(avoir.Id);

        Assert.False(ok);
        Assert.Contains("déjà", erreur);
        Assert.Equal(41, await StockAsync(article));                           // un seul retour en stock
    }

    [Fact]
    public async Task Un_avoir_ne_peut_pas_etre_valide_si_la_facture_a_ete_annulee_entre_temps()
    {
        await ParametresAsync();
        var article = await ArticleAsync(10m, 19m, stock: 50);
        var facture = await FactureValideeAsync((article, 10));
        var lignes = await LignesFactureAsync(facture);
        var avoir = await Avoirs().CreerAsync(facture, "x", new[] { (lignes[0].Id, 1, false) });
        using (var s = AutreSession()) { var f = await s.Factures.SingleAsync(); f.Statut = StatutFacture.Annulee; await s.SaveChangesAsync(); }
        Db.ChangeTracker.Clear();

        var (ok, erreur) = await Avoirs().ValiderAsync(avoir.Id);

        Assert.False(ok);
        Assert.Contains("validée", erreur);
    }

    [Fact]
    public async Task La_validation_reverifie_les_quantites_meme_si_deux_brouillons_ont_ete_crees_en_meme_temps()
    {
        await ParametresAsync();
        var article = await ArticleAsync(10m, 19m, stock: 50);
        var facture = await FactureValideeAsync((article, 10));
        var lignes = await LignesFactureAsync(facture);
        var premier = await Avoirs().CreerAsync(facture, "A", new[] { (lignes[0].Id, 6, true) });
        var second = await Avoirs().CreerAsync(facture, "B", new[] { (lignes[0].Id, 4, true) });
        using (var s = AutreSession())                       // simule la course : le second brouillon porte en réalité sur 6 (6 + 6 > 10)
        {
            var l = await s.LignesAvoir.SingleAsync(x => x.AvoirId == second.Id);
            l.Quantite = 6; await s.SaveChangesAsync();
        }
        Db.ChangeTracker.Clear();
        await Avoirs().ValiderAsync(premier.Id);
        Db.ChangeTracker.Clear();

        var (ok, erreur) = await Avoirs().ValiderAsync(second.Id);

        Assert.False(ok);
        Assert.Contains("quantité", erreur);
        Assert.Equal(46, await StockAsync(article));         // 50 - 10 + 6 : le second n'a rien remis
    }

    // ------------------------------------------------------------------ brouillon abandonné

    [Fact]
    public async Task Un_brouillon_peut_etre_annule_un_avoir_valide_non()
    {
        await ParametresAsync();
        var article = await ArticleAsync(10m, 19m, stock: 50);
        var facture = await FactureValideeAsync((article, 10));
        var lignes = await LignesFactureAsync(facture);
        var brouillon = await Avoirs().CreerAsync(facture, "x", new[] { (lignes[0].Id, 1, false) });
        var valide = await Avoirs().CreerAsync(facture, "y", new[] { (lignes[0].Id, 1, false) });
        Db.ChangeTracker.Clear();
        await Avoirs().ValiderAsync(valide.Id);
        Db.ChangeTracker.Clear();

        await Avoirs().AnnulerBrouillonAsync(brouillon.Id);
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => Avoirs().AnnulerBrouillonAsync(valide.Id));

        Assert.Equal(StatutAvoir.Annule, (await LireAsync(brouillon.Id)).Statut);
        Assert.Equal(StatutAvoir.Valide, (await LireAsync(valide.Id)).Statut);
        Assert.Contains("brouillon", ex.Message);
        // la quantité d'un brouillon annulé redevient créditable : 10 - 1 (validé) = 9
        await Avoirs().CreerAsync(facture, "z", new[] { (lignes[0].Id, 9, false) });
    }

    // ------------------------------------------------------------------ effet sur règlements et échéancier

    [Fact]
    public async Task Les_reglements_et_l_echeancier_tiennent_compte_des_avoirs_valides()
    {
        await ParametresAsync();
        var article = await ArticleAsync(100.000m, 19m, stock: 50);
        var facture = await FactureValideeAsync((article, 10));                // TTC 1191
        var lignes = await LignesFactureAsync(facture);
        var avoir = await Avoirs().CreerAsync(facture, "Retour", new[] { (lignes[0].Id, 4, false) });   // TTC 476
        Db.ChangeTracker.Clear();
        await Avoirs().ValiderAsync(avoir.Id);
        Db.ChangeTracker.Clear();
        var attendu = 1191.000m - 476.000m;                                    // 715

        var echeance = await new EcheancierService(Db).ListerAsync(DateTime.Today.AddDays(10));
        Assert.Equal(attendu, echeance.Lignes.Single(l => l.FactureId == facture).Reste);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            new ReglementService(Db).AjouterAsync(new Reglement { FactureId = facture, Montant = attendu + 0.001m, Mode = ModeReglement.Virement }));
        Assert.Contains("715,000", ex.Message);
        Db.ChangeTracker.Clear();

        await new ReglementService(Db).AjouterAsync(new Reglement { FactureId = facture, Montant = attendu, Mode = ModeReglement.Virement });

        var f = await FactureAsync(facture);
        Assert.Equal((StatutPaiement.Payee, 0m), (f.StatutPaiement, f.ResteAPayer));
    }
}
