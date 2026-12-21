using GestionCommerciale.Enums;
using GestionCommerciale.Models;
using GestionCommerciale.Models.Enums;
using GestionCommerciale.Services;
using Microsoft.EntityFrameworkCore;

namespace GestionCommerciale.Tests;

/// <summary>
/// S11 : règlements. La retenue à la source est SAISIE sur le règlement (montant du certificat) et n'est jamais déduite du total de la
/// facture ; une facture est soldée quand encaissé + retenue reçue = TTC. Un règlement ne s'enregistre que sur une facture VALIDÉE, jamais
/// au-delà du reste dû, et met à jour la facture dans le même enregistrement. Sous SQLite : ne prouve pas SQL Server.
/// </summary>
public class ReglementServiceTests : ArticleTestBase
{
    private ReglementService Service() => new(Db);

    private async Task<int> FactureAsync(decimal ttc = 100.000m, StatutFacture statut = StatutFacture.Validee, decimal retenuePrevue = 0m)
    {
        var client = new Client { Code = "CLI-" + Guid.NewGuid().ToString("N")[..8], Nom = "Client règlement" };
        Db.Clients.Add(client);
        await Db.SaveChangesAsync();
        var f = new Facture
        {
            ClientId = client.Id, Statut = statut, RegleCalcul = 2, TotalHt = ttc, TotalTtc = ttc, NetAPayer = ttc - retenuePrevue,
            MontantRetenueSource = retenuePrevue, RetenueSourceApplicable = retenuePrevue > 0, Numero = statut == StatutFacture.Validee ? "FAC-2026-" + Guid.NewGuid().ToString("N")[..5] : null
        };
        Db.Factures.Add(f);
        await Db.SaveChangesAsync();
        Db.ChangeTracker.Clear();
        return f.Id;
    }

    private static Reglement Nouveau(int factureId, decimal montant, decimal retenue = 0m, string? certificat = null)
        => new() { FactureId = factureId, Montant = montant, MontantRetenueSource = retenue, ReferenceCertificat = certificat, Mode = ModeReglement.Virement };

    private async Task<Facture> LireAsync(int id)
    {
        using var lecture = AutreSession();
        return await lecture.Factures.AsNoTracking().SingleAsync(f => f.Id == id);
    }

    // ------------------------------------------------------------------ cas simples

    [Fact]
    public async Task Deux_reglements_soldent_la_facture_et_le_statut_suit()
    {
        var id = await FactureAsync(100.000m);

        await Service().AjouterAsync(Nouveau(id, 40.000m));
        var apres1 = await LireAsync(id);
        Assert.Equal((40.000m, 0m, StatutPaiement.PartiellementPayee, 60.000m), (apres1.MontantRegle, apres1.RetenueRecue, apres1.StatutPaiement, apres1.ResteAPayer));

        Db.ChangeTracker.Clear();
        await Service().AjouterAsync(Nouveau(id, 60.000m));
        var apres2 = await LireAsync(id);
        Assert.Equal((100.000m, StatutPaiement.Payee, 0m), (apres2.MontantRegle, apres2.StatutPaiement, apres2.ResteAPayer));
    }

    [Fact]
    public async Task Un_reglement_avec_retenue_solde_la_facture_sans_deduire_la_retenue_deux_fois()
    {
        var id = await FactureAsync(110.000m, retenuePrevue: 10.000m);

        await Service().AjouterAsync(Nouveau(id, 100.000m, retenue: 10.000m, certificat: "TEJ-2026-0042"));

        var f = await LireAsync(id);
        Assert.Equal((100.000m, 10.000m, StatutPaiement.Payee, 0m), (f.MontantRegle, f.RetenueRecue, f.StatutPaiement, f.ResteAPayer));
        using var lecture = AutreSession();
        var r = await lecture.Reglements.AsNoTracking().SingleAsync();
        Assert.Equal((100.000m, 10.000m, "TEJ-2026-0042"), (r.Montant, r.MontantRetenueSource, r.ReferenceCertificat));
    }

    [Fact]
    public async Task La_retenue_peut_etre_saisie_en_plusieurs_fois_et_differer_de_la_retenue_prevue()
    {
        var id = await FactureAsync(110.000m, retenuePrevue: 10.000m);      // prévue 10 ; le certificat remis dira 11 au total

        await Service().AjouterAsync(Nouveau(id, 55.000m, retenue: 5.000m));
        Db.ChangeTracker.Clear();
        await Service().AjouterAsync(Nouveau(id, 44.000m, retenue: 6.000m));

        var f = await LireAsync(id);
        Assert.Equal((99.000m, 11.000m, StatutPaiement.Payee, 0m), (f.MontantRegle, f.RetenueRecue, f.StatutPaiement, f.ResteAPayer));   // le montant du certificat prime
    }

    [Fact]
    public async Task Un_reglement_qui_ne_porte_que_sur_la_retenue_est_accepte()
    {
        var id = await FactureAsync(110.000m, retenuePrevue: 10.000m);
        await Service().AjouterAsync(Nouveau(id, 100.000m));

        await Service().AjouterAsync(Nouveau(id, 0m, retenue: 10.000m, certificat: "TEJ-1"));     // le certificat arrive plus tard

        var f = await LireAsync(id);
        Assert.Equal((StatutPaiement.Payee, 0m), (f.StatutPaiement, f.ResteAPayer));
    }

    // ------------------------------------------------------------------ refus

    [Fact]
    public async Task Le_total_encaisse_plus_retenue_ne_peut_pas_depasser_le_reste_du()
    {
        var id = await FactureAsync(100.000m);
        await Service().AjouterAsync(Nouveau(id, 30.000m));
        Db.ChangeTracker.Clear();

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => Service().AjouterAsync(Nouveau(id, 60.000m, retenue: 10.001m)));

        Assert.Contains("reste", ex.Message);
        Assert.Contains("70,000", ex.Message);
        var f = await LireAsync(id);
        Assert.Equal((30.000m, 0m), (f.MontantRegle, f.RetenueRecue));
        using var lecture = AutreSession();
        Assert.Equal(1, await lecture.Reglements.CountAsync());
    }

    [Fact]
    public async Task Une_facture_deja_soldee_refuse_tout_nouveau_reglement()
    {
        var id = await FactureAsync(50.000m);
        await Service().AjouterAsync(Nouveau(id, 50.000m));
        Db.ChangeTracker.Clear();

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => Service().AjouterAsync(Nouveau(id, 1.000m)));

        Assert.Contains("entièrement réglée", ex.Message);
    }

    [Theory]
    [InlineData(StatutFacture.Brouillon, "validée")]
    [InlineData(StatutFacture.Annulee, "annulée")]
    public async Task Un_reglement_n_est_possible_que_sur_une_facture_validee(StatutFacture statut, string mot)
    {
        var id = await FactureAsync(100.000m, statut);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => Service().AjouterAsync(Nouveau(id, 10.000m)));

        Assert.Contains(mot, ex.Message);
        using var lecture = AutreSession();
        Assert.Equal(0, await lecture.Reglements.CountAsync());
    }

    [Theory]
    [InlineData(-1.000, 0.000)]
    [InlineData(10.000, -1.000)]
    [InlineData(0.000, 0.000)]
    [InlineData(10.0005, 0.000)]
    public async Task Les_montants_negatifs_nuls_ou_a_plus_de_trois_decimales_sont_refuses(double montant, double retenue)
    {
        var id = await FactureAsync(100.000m);

        await Assert.ThrowsAsync<InvalidOperationException>(() => Service().AjouterAsync(Nouveau(id, (decimal)montant, (decimal)retenue)));

        using var lecture = AutreSession();
        Assert.Equal(0, await lecture.Reglements.CountAsync());
    }

    [Fact]
    public async Task Une_facture_introuvable_est_signalee()
    {
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => Service().AjouterAsync(Nouveau(9999, 1.000m)));
        Assert.Contains("introuvable", ex.Message);
    }

    // ------------------------------------------------------------------ suppression

    // ------------------------------------------------------------------ alerte espèces (cumul des règlements en espèces de la facture)

    private async Task SeuilAsync(decimal seuil)
    {
        Db.ParametresSociete.Add(new ParametresSociete { RaisonSociale = "Société test", MatriculeFiscale = "MF-TEST", Adresse = "Adresse de test", SeuilAlerteEspeces = seuil });
        await Db.SaveChangesAsync();
        Db.ChangeTracker.Clear();
    }

    private static Reglement Especes(int factureId, decimal montant, bool confirme = false)
        => new() { FactureId = factureId, Montant = montant, Mode = ModeReglement.Especes, DepassementEspecesConfirme = confirme };

    [Fact]
    public async Task Un_reglement_en_especes_au_dessus_du_seuil_demande_une_confirmation_et_rien_n_est_enregistre()
    {
        await SeuilAsync(5000.000m);
        var id = await FactureAsync(20000.000m);

        var ex = await Assert.ThrowsAsync<ConfirmationEspecesRequiseException>(() => Service().AjouterAsync(Especes(id, 5000.001m)));

        Assert.Contains("5", ex.Message);
        Assert.Contains("espèces", ex.Message);
        using var lecture = AutreSession();
        Assert.Equal(0, await lecture.Reglements.CountAsync());
        Assert.Equal(0m, (await LireAsync(id)).MontantRegle);
    }

    [Fact]
    public async Task Exactement_le_seuil_ne_declenche_pas_l_alerte()
    {
        await SeuilAsync(5000.000m);
        var id = await FactureAsync(20000.000m);

        await Service().AjouterAsync(Especes(id, 5000.000m));

        Assert.Equal(5000.000m, (await LireAsync(id)).MontantRegle);
    }

    [Fact]
    public async Task Le_cumul_des_reglements_en_especes_de_la_facture_compte_pas_le_virement()
    {
        await SeuilAsync(5000.000m);
        var id = await FactureAsync(20000.000m);
        await Service().AjouterAsync(Especes(id, 3000.000m));
        Db.ChangeTracker.Clear();
        await Service().AjouterAsync(Nouveau(id, 9000.000m));                    // virement : jamais concerné
        Db.ChangeTracker.Clear();

        await Assert.ThrowsAsync<ConfirmationEspecesRequiseException>(() => Service().AjouterAsync(Especes(id, 2000.001m)));   // 3000 + 2000,001 > 5000
        Db.ChangeTracker.Clear();
        await Service().AjouterAsync(Especes(id, 2000.000m));                                                                 // 3000 + 2000 = 5000 : accepté

        Assert.Equal(14000.000m, (await LireAsync(id)).MontantRegle);
    }

    [Fact]
    public async Task Une_confirmation_permet_l_enregistrement_et_elle_est_conservee_sur_le_reglement()
    {
        await SeuilAsync(5000.000m);
        var id = await FactureAsync(20000.000m);

        await Service().AjouterAsync(Especes(id, 6000.000m, confirme: true));

        using var lecture = AutreSession();
        var r = await lecture.Reglements.AsNoTracking().SingleAsync();
        Assert.Equal((6000.000m, true), (r.Montant, r.DepassementEspecesConfirme));
    }

    [Fact]
    public async Task Un_reglement_en_especes_annule_ne_compte_plus_dans_le_cumul()
    {
        await SeuilAsync(5000.000m);
        var id = await FactureAsync(20000.000m);
        var premier = await Service().AjouterAsync(Especes(id, 4000.000m));
        Db.ChangeTracker.Clear();
        await Service().AnnulerAsync(premier.Id, "Erreur");
        Db.ChangeTracker.Clear();

        await Service().AjouterAsync(Especes(id, 4000.000m));                    // 4000 seulement : sous le seuil

        Assert.Equal(4000.000m, (await LireAsync(id)).MontantRegle);
    }

    [Theory]
    [InlineData(0.000)]       // 0 désactive l'alerte
    public async Task Un_seuil_a_zero_desactive_l_alerte(double seuil)
    {
        await SeuilAsync((decimal)seuil);
        var id = await FactureAsync(20000.000m);

        await Service().AjouterAsync(Especes(id, 15000.000m));

        Assert.Equal(15000.000m, (await LireAsync(id)).MontantRegle);
    }

    [Fact]
    public async Task Sans_parametres_le_seuil_par_defaut_est_5000_et_un_seuil_personnalise_est_respecte()
    {
        var id = await FactureAsync(20000.000m);                                  // aucune ligne de paramètres
        await Assert.ThrowsAsync<ConfirmationEspecesRequiseException>(() => Service().AjouterAsync(Especes(id, 5000.001m)));

        await SeuilAsync(1000.000m);
        await Assert.ThrowsAsync<ConfirmationEspecesRequiseException>(() => Service().AjouterAsync(Especes(id, 1000.001m)));
        await Service().AjouterAsync(Especes(id, 1000.000m));
    }

    // ------------------------------------------------------------------ chèque / traite impayé

    private static Reglement Par(int factureId, decimal montant, ModeReglement mode)
        => new() { FactureId = factureId, Montant = montant, Mode = mode, Reference = "REF-1" };

    [Theory]
    [InlineData(ModeReglement.Cheque)]
    [InlineData(ModeReglement.Traite)]
    public async Task Un_impaye_rouvre_la_creance_et_marque_le_reglement_sans_l_effacer(ModeReglement mode)
    {
        var id = await FactureAsync(100.000m);
        var r = await Service().AjouterAsync(Par(id, 100.000m, mode));
        Db.ChangeTracker.Clear();
        Assert.Equal(StatutPaiement.Payee, (await LireAsync(id)).StatutPaiement);

        await Service().DeclarerImpayeAsync(r.Id, "  Sans provision ");

        var f = await LireAsync(id);
        Assert.Equal((0m, StatutPaiement.Impayee, 100.000m), (f.MontantRegle, f.StatutPaiement, f.ResteAPayer));
        using var lecture = AutreSession();
        var ligne = await lecture.Reglements.AsNoTracking().SingleAsync();
        Assert.Equal((true, true, "Sans provision", 100.000m), (ligne.Annule, ligne.Impaye, ligne.MotifAnnulation, ligne.Montant));
        Assert.NotNull(ligne.DateAnnulation);
    }

    [Fact]
    public async Task Le_motif_d_un_impaye_est_facultatif_et_vaut_impaye_par_defaut()
    {
        var id = await FactureAsync(100.000m);
        var r = await Service().AjouterAsync(Par(id, 40.000m, ModeReglement.Cheque));
        Db.ChangeTracker.Clear();

        await Service().DeclarerImpayeAsync(r.Id, null);

        using var lecture = AutreSession();
        Assert.Equal("Impayé", (await lecture.Reglements.AsNoTracking().SingleAsync()).MotifAnnulation);
    }

    [Theory]
    [InlineData(ModeReglement.Especes)]
    [InlineData(ModeReglement.Virement)]
    [InlineData(ModeReglement.Carte)]
    public async Task Seuls_les_cheques_et_les_traites_peuvent_etre_declares_impayes(ModeReglement mode)
    {
        var id = await FactureAsync(100.000m);
        var r = await Service().AjouterAsync(Par(id, 100.000m, mode));
        Db.ChangeTracker.Clear();

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => Service().DeclarerImpayeAsync(r.Id, "x"));

        Assert.Contains("chèque ou une traite", ex.Message);
        Assert.Equal(StatutPaiement.Payee, (await LireAsync(id)).StatutPaiement);
        using var lecture = AutreSession();
        Assert.False((await lecture.Reglements.AsNoTracking().SingleAsync()).Impaye);
    }

    [Fact]
    public async Task Un_reglement_deja_annule_ou_introuvable_ne_peut_pas_etre_declare_impaye()
    {
        var id = await FactureAsync(100.000m);
        var r = await Service().AjouterAsync(Par(id, 100.000m, ModeReglement.Cheque));
        Db.ChangeTracker.Clear();
        await Service().AnnulerAsync(r.Id, "Erreur de saisie");
        Db.ChangeTracker.Clear();

        var deja = await Assert.ThrowsAsync<InvalidOperationException>(() => Service().DeclarerImpayeAsync(r.Id, "x"));
        var inconnu = await Assert.ThrowsAsync<InvalidOperationException>(() => Service().DeclarerImpayeAsync(9999, "x"));

        Assert.Contains("déjà annulé", deja.Message);
        Assert.Contains("introuvable", inconnu.Message);
    }

    [Fact]
    public async Task Apres_un_impaye_le_client_peut_repayer_et_un_simple_annule_n_est_pas_un_impaye()
    {
        var id = await FactureAsync(100.000m);
        var cheque = await Service().AjouterAsync(Par(id, 60.000m, ModeReglement.Cheque));
        Db.ChangeTracker.Clear();
        var autre = await Service().AjouterAsync(Par(id, 40.000m, ModeReglement.Cheque));
        Db.ChangeTracker.Clear();
        await Service().DeclarerImpayeAsync(cheque.Id, "Sans provision");
        Db.ChangeTracker.Clear();
        await Service().AnnulerAsync(autre.Id, "Mauvaise facture");
        Db.ChangeTracker.Clear();

        await Service().AjouterAsync(Par(id, 100.000m, ModeReglement.Virement));

        var f = await LireAsync(id);
        Assert.Equal((100.000m, StatutPaiement.Payee), (f.MontantRegle, f.StatutPaiement));
        using var lecture = AutreSession();
        var lignes = await lecture.Reglements.AsNoTracking().OrderBy(x => x.Id).ToListAsync();
        Assert.Equal(new[] { true, false, false }, lignes.Select(x => x.Impaye));
    }

    // ------------------------------------------------------------------ annulation (remplace la suppression : rien n'est effacé)

    [Fact]
    public async Task Annuler_un_reglement_recalcule_l_encaisse_la_retenue_et_le_statut_et_garde_la_trace()
    {
        var id = await FactureAsync(110.000m, retenuePrevue: 10.000m);
        var service = Service();
        await service.AjouterAsync(Nouveau(id, 60.000m, retenue: 10.000m));
        Db.ChangeTracker.Clear();
        var second = await service.AjouterAsync(Nouveau(id, 40.000m));
        Db.ChangeTracker.Clear();
        Assert.Equal(StatutPaiement.Payee, (await LireAsync(id)).StatutPaiement);

        await service.AnnulerAsync(second.Id, "  Erreur de saisie : mauvais montant ");

        var f = await LireAsync(id);
        Assert.Equal((60.000m, 10.000m, StatutPaiement.PartiellementPayee, 40.000m), (f.MontantRegle, f.RetenueRecue, f.StatutPaiement, f.ResteAPayer));
        using var lecture = AutreSession();
        var r = await lecture.Reglements.AsNoTracking().SingleAsync(x => x.Id == second.Id);   // la ligne existe toujours
        Assert.Equal((true, "Erreur de saisie : mauvais montant", 40.000m), (r.Annule, r.MotifAnnulation, r.Montant));
        Assert.NotNull(r.DateAnnulation);
        Assert.Equal(2, await lecture.Reglements.CountAsync());
    }

    [Fact]
    public async Task Annuler_le_seul_reglement_d_une_facture_soldee_la_remet_impayee()
    {
        var id = await FactureAsync(100.000m);
        var service = Service();
        var r = await service.AjouterAsync(Nouveau(id, 100.000m));
        Db.ChangeTracker.Clear();

        await service.AnnulerAsync(r.Id, "Chèque refusé");

        var f = await LireAsync(id);
        Assert.Equal((0m, 0m, StatutPaiement.Impayee, 100.000m), (f.MontantRegle, f.RetenueRecue, f.StatutPaiement, f.ResteAPayer));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public async Task L_annulation_exige_un_motif_et_ne_change_rien_sans_lui(string? motif)
    {
        var id = await FactureAsync(100.000m);
        var r = await Service().AjouterAsync(Nouveau(id, 100.000m));
        Db.ChangeTracker.Clear();

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => Service().AnnulerAsync(r.Id, motif));

        Assert.Contains("motif", ex.Message);
        Assert.Equal(StatutPaiement.Payee, (await LireAsync(id)).StatutPaiement);
        using var lecture = AutreSession();
        Assert.False((await lecture.Reglements.AsNoTracking().SingleAsync()).Annule);
    }

    [Fact]
    public async Task Un_reglement_deja_annule_ou_introuvable_est_refuse()
    {
        var id = await FactureAsync(100.000m);
        var r = await Service().AjouterAsync(Nouveau(id, 50.000m));
        Db.ChangeTracker.Clear();
        await Service().AnnulerAsync(r.Id, "Erreur");
        Db.ChangeTracker.Clear();

        var deja = await Assert.ThrowsAsync<InvalidOperationException>(() => Service().AnnulerAsync(r.Id, "Encore"));
        var inconnu = await Assert.ThrowsAsync<InvalidOperationException>(() => Service().AnnulerAsync(9999, "Erreur"));

        Assert.Contains("déjà annulé", deja.Message);
        Assert.Contains("introuvable", inconnu.Message);
    }

    [Fact]
    public async Task Apres_annulation_le_reste_peut_etre_encaisse_de_nouveau_et_le_total_ne_depasse_pas_le_ttc()
    {
        var id = await FactureAsync(100.000m);
        var r = await Service().AjouterAsync(Nouveau(id, 100.000m));
        Db.ChangeTracker.Clear();
        await Service().AnnulerAsync(r.Id, "Erreur de mode");
        Db.ChangeTracker.Clear();

        await Service().AjouterAsync(Nouveau(id, 100.000m));      // le règlement annulé ne compte plus dans le reste
        Db.ChangeTracker.Clear();
        await Assert.ThrowsAsync<InvalidOperationException>(() => Service().AjouterAsync(Nouveau(id, 1.000m)));

        var f = await LireAsync(id);
        Assert.Equal((100.000m, StatutPaiement.Payee), (f.MontantRegle, f.StatutPaiement));
    }
}
