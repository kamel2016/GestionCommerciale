using GestionCommerciale.Enums;
using GestionCommerciale.Models;
using GestionCommerciale.Services;
using Microsoft.EntityFrameworkCore;
using static GestionCommerciale.Services.AchatService;

namespace GestionCommerciale.Tests;

/// <summary>S20 : cycle d'achat (commande fournisseur → réception → stock), règles et montants au millime.</summary>
public sealed class AchatServiceTests : ArticleTestBase
{
    private readonly AchatService _achats;

    public AchatServiceTests()
    {
        _achats = new AchatService(Db, new StockService(Db), new NumerotationService(Db), new RetenueSourceService(Db));
    }

    private async Task<int> FournisseurAsync(bool actif = true, decimal? tauxRetenue = null)
    {
        var f = new Fournisseur { Nom = "Fournisseur " + Guid.NewGuid().ToString("N")[..6], EstActif = actif,
                                  SoumisRetenueSource = tauxRetenue != null, TauxRetenueSource = tauxRetenue };
        Db.Fournisseurs.Add(f);
        await Db.SaveChangesAsync();
        return f.Id;
    }

    private async Task<Article> ArticleAsync(string reference, decimal tva = 19m, decimal prixAchat = 10m, int stock = 0)
    {
        var a = new Article { Reference = reference, Libelle = "Article " + reference, TauxTVA = tva, PrixAchatHT = prixAchat, Quantite = stock, EstActif = true };
        Db.Articles.Add(a);
        await Db.SaveChangesAsync();
        return a;
    }

    private async Task<CommandeFournisseur> CommandeConfirmeeAsync(int fournisseurId, params LigneCommandeSaisie[] lignes)
    {
        var (commande, erreur) = await _achats.CreerCommandeAsync(fournisseurId, null, null, lignes);
        Assert.Null(erreur);
        Assert.Equal((true, (string?)null), await _achats.ConfirmerCommandeAsync(commande!.Id));
        return commande;
    }

    private async Task<LigneCommandeFournisseur> LigneAsync(int commandeId, int articleId)
        => await Db.LignesCommandeFournisseur.AsNoTracking().SingleAsync(l => l.CommandeFournisseurId == commandeId && l.ArticleId == articleId);

    [Fact]
    public async Task La_commande_prend_la_TVA_de_chaque_article_et_calcule_au_millime()
    {
        var f = await FournisseurAsync();
        var a19 = await ArticleAsync("A19", 19m);
        var a7 = await ArticleAsync("A7", 7m);

        var (c, erreur) = await _achats.CreerCommandeAsync(f, null, "  urgent  ",
            new[] { new LigneCommandeSaisie(a19.ID, 3, 12.3456m), new LigneCommandeSaisie(a7.ID, 2, 5.5m) });

        Assert.Null(erreur);
        Assert.StartsWith("CF", c!.NumeroCommande);
        Assert.Equal(StatutCommande.EnAttente, c.Statut);
        Assert.Equal("urgent", c.Commentaire);
        var l19 = c.LignesCommande.Single(l => l.ArticleId == a19.ID);
        Assert.Equal(12.346m, l19.PrixUnitaire);            // prix arrondi au millime
        Assert.Equal(37.038m, l19.MontantLigne);            // 3 × 12,346
        Assert.Equal(19m, l19.TauxTVA);
        Assert.Equal(7m, c.LignesCommande.Single(l => l.ArticleId == a7.ID).TauxTVA);
        Assert.Equal(48.038m, c.MontantHT);                 // 37,038 + 11,000
        Assert.Equal(7.807m, c.MontantTVA);                 // 7,037 (19 %) + 0,770 (7 %)
        Assert.Equal(55.845m, c.MontantTTC);
    }

    [Fact]
    public async Task Une_commande_invalide_est_refusee_avec_un_message_clair()
    {
        var f = await FournisseurAsync();
        var inactif = await FournisseurAsync(actif: false);
        var a = await ArticleAsync("A1");

        Assert.Equal("Choisissez un fournisseur.", (await _achats.CreerCommandeAsync(0, null, null, new[] { new LigneCommandeSaisie(a.ID, 1, 1m) })).Erreur);
        Assert.Contains("inactif", (await _achats.CreerCommandeAsync(inactif, null, null, new[] { new LigneCommandeSaisie(a.ID, 1, 1m) })).Erreur);
        Assert.Contains("au moins un article", (await _achats.CreerCommandeAsync(f, null, null, Array.Empty<LigneCommandeSaisie>())).Erreur);
        Assert.Contains("supérieure à zéro", (await _achats.CreerCommandeAsync(f, null, null, new[] { new LigneCommandeSaisie(a.ID, 0, 1m) })).Erreur);
        Assert.Contains("négatif", (await _achats.CreerCommandeAsync(f, null, null, new[] { new LigneCommandeSaisie(a.ID, 1, -1m) })).Erreur);
        Assert.Contains("deux fois", (await _achats.CreerCommandeAsync(f, null, null, new[] { new LigneCommandeSaisie(a.ID, 1, 1m), new LigneCommandeSaisie(a.ID, 2, 1m) })).Erreur);
        Assert.Contains("antérieure", (await _achats.CreerCommandeAsync(f, DateTime.Today.AddDays(-1), null, new[] { new LigneCommandeSaisie(a.ID, 1, 1m) })).Erreur);
        Assert.False(await Db.CommandesFournisseur.AnyAsync());
    }

    [Fact]
    public async Task Un_brouillon_se_modifie_mais_plus_une_commande_confirmee()
    {
        var f = await FournisseurAsync();
        var a = await ArticleAsync("A1");
        var b = await ArticleAsync("B1", 13m);
        var (c, _) = await _achats.CreerCommandeAsync(f, null, null, new[] { new LigneCommandeSaisie(a.ID, 1, 10m) });

        var modif = await _achats.ModifierCommandeAsync(c!.Id, f, DateTime.Today.AddDays(5), "modifiée", new[] { new LigneCommandeSaisie(b.ID, 4, 2.5m) });

        Assert.True(modif.Succes, modif.Erreur);
        Db.ChangeTracker.Clear();
        var relue = await Db.CommandesFournisseur.Include(x => x.LignesCommande).SingleAsync();
        var ligne = Assert.Single(relue.LignesCommande);
        Assert.Equal(b.ID, ligne.ArticleId);
        Assert.Equal(10m, relue.MontantHT);
        Assert.Equal(1.3m, relue.MontantTVA);

        await _achats.ConfirmerCommandeAsync(c.Id);
        var refus = await _achats.ModifierCommandeAsync(c.Id, f, null, null, new[] { new LigneCommandeSaisie(a.ID, 1, 1m) });
        Assert.False(refus.Succes);
        Assert.Contains("Seule une commande", refus.Erreur);
    }

    [Fact]
    public async Task Une_reception_n_est_possible_que_sur_une_commande_confirmee()
    {
        var f = await FournisseurAsync();
        var a = await ArticleAsync("A1");
        var (c, _) = await _achats.CreerCommandeAsync(f, null, null, new[] { new LigneCommandeSaisie(a.ID, 5, 10m) });
        var ligne = await LigneAsync(c!.Id, a.ID);

        var (bon, erreur) = await _achats.CreerReceptionAsync(c.Id, DateTime.Today, null, null, new[] { new LigneReceptionSaisie(ligne.Id, 5) }, "u");

        Assert.Null(bon);
        Assert.Contains("confirmée", erreur);
    }

    [Fact]
    public async Task Le_cycle_complet_fait_entrer_le_stock_et_met_a_jour_la_commande()
    {
        var f = await FournisseurAsync();
        var a = await ArticleAsync("A1", 19m, stock: 2);
        var c = await CommandeConfirmeeAsync(f, new LigneCommandeSaisie(a.ID, 10, 4.125m));
        var ligne = await LigneAsync(c.Id, a.ID);

        // 1re réception partielle : brouillon, aucun effet sur le stock tant qu'il n'est pas validé
        var (bon1, e1) = await _achats.CreerReceptionAsync(c.Id, DateTime.Today, "BL-F-77", null, new[] { new LigneReceptionSaisie(ligne.Id, 4) }, "magasin");
        Assert.Null(e1);
        Assert.StartsWith("BR", bon1!.NumeroInterne);
        Assert.Equal(StatutBonReception.Brouillon, bon1.Statut);
        Assert.Equal(16.5m, bon1.MontantHT);     // 4 × 4,125
        Assert.Equal(3.135m, bon1.MontantTVA);
        Assert.Equal(19.635m, bon1.MontantTTC);
        Assert.Equal(2, (await Db.Articles.AsNoTracking().SingleAsync(x => x.ID == a.ID)).Quantite);
        Assert.Equal(6, (await _achats.ResteAReceptionnerAsync(c.Id))[ligne.Id]);   // le brouillon réserve sa quantité

        Assert.Equal((true, (string?)null), await _achats.ValiderReceptionAsync(bon1.Id));
        Db.ChangeTracker.Clear();
        Assert.Equal(6, (await Db.Articles.SingleAsync(x => x.ID == a.ID)).Quantite);
        Assert.Equal(4, (await LigneAsync(c.Id, a.ID)).QuantiteRecue);
        Assert.Equal(StatutCommande.EnPreparation, (await Db.CommandesFournisseur.SingleAsync()).Statut);   // « Partiellement reçue »
        var mouvement = await Db.MouvementsStock.SingleAsync();
        Assert.Equal(TypeMouvementStock.EntreeReception, mouvement.Type);
        Assert.Equal((2, 6, AchatService.SourceBonReception, bon1.Id), (mouvement.QuantiteAvant, mouvement.QuantiteApres, mouvement.SourceType, mouvement.SourceId));

        // 2e réception : le solde ; la commande passe « Reçue »
        var (bon2, e2) = await _achats.CreerReceptionAsync(c.Id, DateTime.Today, null, null, new[] { new LigneReceptionSaisie(ligne.Id, 6) }, "magasin");
        Assert.Null(e2);
        Assert.True((await _achats.ValiderReceptionAsync(bon2!.Id)).Succes);
        Db.ChangeTracker.Clear();
        var commande = await Db.CommandesFournisseur.SingleAsync();
        Assert.Equal(StatutCommande.Livree, commande.Statut);
        Assert.Equal(DateTime.Today, commande.DateLivraisonReelle);
        Assert.Equal(12, (await Db.Articles.SingleAsync(x => x.ID == a.ID)).Quantite);
    }

    [Fact]
    public async Task On_ne_peut_pas_recevoir_plus_que_le_reste_meme_avec_un_autre_brouillon()
    {
        var f = await FournisseurAsync();
        var a = await ArticleAsync("A1");
        var c = await CommandeConfirmeeAsync(f, new LigneCommandeSaisie(a.ID, 5, 1m));
        var ligne = await LigneAsync(c.Id, a.ID);

        var trop = await _achats.CreerReceptionAsync(c.Id, DateTime.Today, null, null, new[] { new LigneReceptionSaisie(ligne.Id, 6) }, "u");
        Assert.Contains("reste à recevoir 5", trop.Erreur);

        Assert.Null((await _achats.CreerReceptionAsync(c.Id, DateTime.Today, null, null, new[] { new LigneReceptionSaisie(ligne.Id, 3) }, "u")).Erreur);
        var deuxieme = await _achats.CreerReceptionAsync(c.Id, DateTime.Today, null, null, new[] { new LigneReceptionSaisie(ligne.Id, 3) }, "u");
        Assert.Contains("reste à recevoir 2", deuxieme.Erreur);
    }

    [Fact]
    public async Task Une_date_de_reception_future_ou_une_ligne_etrangere_sont_refusees()
    {
        var f = await FournisseurAsync();
        var a = await ArticleAsync("A1");
        var c1 = await CommandeConfirmeeAsync(f, new LigneCommandeSaisie(a.ID, 5, 1m));
        var c2 = await CommandeConfirmeeAsync(f, new LigneCommandeSaisie(a.ID, 5, 1m));
        var ligneC2 = await LigneAsync(c2.Id, a.ID);
        var ligneC1 = await LigneAsync(c1.Id, a.ID);

        Assert.Contains("futur", (await _achats.CreerReceptionAsync(c1.Id, DateTime.Today.AddDays(1), null, null, new[] { new LigneReceptionSaisie(ligneC1.Id, 1) }, "u")).Erreur);
        Assert.Contains("n'appartient pas", (await _achats.CreerReceptionAsync(c1.Id, DateTime.Today, null, null, new[] { new LigneReceptionSaisie(ligneC2.Id, 1) }, "u")).Erreur);
        Assert.Contains("au moins une ligne", (await _achats.CreerReceptionAsync(c1.Id, DateTime.Today, null, null, new[] { new LigneReceptionSaisie(ligneC1.Id, 0) }, "u")).Erreur);
    }

    [Fact]
    public async Task Annuler_une_reception_validee_ressort_le_stock_et_rouvre_la_commande()
    {
        var f = await FournisseurAsync();
        var a = await ArticleAsync("A1");
        var c = await CommandeConfirmeeAsync(f, new LigneCommandeSaisie(a.ID, 5, 2m));
        var ligne = await LigneAsync(c.Id, a.ID);
        var (bon, _) = await _achats.CreerReceptionAsync(c.Id, DateTime.Today, null, null, new[] { new LigneReceptionSaisie(ligne.Id, 5) }, "u");
        await _achats.ValiderReceptionAsync(bon!.Id);

        Assert.Equal((true, (string?)null), await _achats.AnnulerReceptionAsync(bon.Id));

        Db.ChangeTracker.Clear();
        Assert.Equal(0, (await Db.Articles.SingleAsync()).Quantite);
        Assert.Equal(0, (await LigneAsync(c.Id, a.ID)).QuantiteRecue);
        var commande = await Db.CommandesFournisseur.SingleAsync();
        Assert.Equal(StatutCommande.Confirmee, commande.Statut);
        Assert.Null(commande.DateLivraisonReelle);
        Assert.Equal(StatutBonReception.Annule, (await Db.BonsReception.SingleAsync()).Statut);
        Assert.Contains(await Db.MouvementsStock.ToListAsync(), m => m.Type == TypeMouvementStock.SortieAnnulationReception && m.Quantite == 5);
        Assert.Contains("déjà annulé", (await _achats.AnnulerReceptionAsync(bon.Id)).Erreur);
    }

    [Fact]
    public async Task Annuler_une_reception_dont_la_marchandise_est_vendue_est_refuse_sans_rien_modifier()
    {
        var f = await FournisseurAsync();
        var a = await ArticleAsync("A1");
        var c = await CommandeConfirmeeAsync(f, new LigneCommandeSaisie(a.ID, 5, 2m));
        var ligne = await LigneAsync(c.Id, a.ID);
        var (bon, _) = await _achats.CreerReceptionAsync(c.Id, DateTime.Today, null, null, new[] { new LigneReceptionSaisie(ligne.Id, 5) }, "u");
        await _achats.ValiderReceptionAsync(bon!.Id);
        await Db.Articles.ExecuteUpdateAsync(s => s.SetProperty(x => x.Quantite, 3));   // 2 pièces vendues entre-temps
        Db.ChangeTracker.Clear();

        var r = await _achats.AnnulerReceptionAsync(bon.Id);

        Assert.False(r.Succes);
        Assert.Contains("déjà été vendue", r.Erreur);
        Db.ChangeTracker.Clear();
        Assert.Equal(StatutBonReception.Valide, (await Db.BonsReception.SingleAsync()).Statut);
        Assert.Equal(5, (await LigneAsync(c.Id, a.ID)).QuantiteRecue);
    }

    [Fact]
    public async Task Une_commande_s_annule_seulement_tant_que_rien_n_est_recu()
    {
        var f = await FournisseurAsync();
        var a = await ArticleAsync("A1");
        var c = await CommandeConfirmeeAsync(f, new LigneCommandeSaisie(a.ID, 5, 2m));
        var ligne = await LigneAsync(c.Id, a.ID);
        var (bon, _) = await _achats.CreerReceptionAsync(c.Id, DateTime.Today, null, null, new[] { new LigneReceptionSaisie(ligne.Id, 1) }, "u");

        Assert.Contains("annulez-le d'abord", (await _achats.AnnulerCommandeAsync(c.Id)).Erreur);   // brouillon en cours
        await _achats.ValiderReceptionAsync(bon!.Id);
        Assert.Contains("déjà été reçue", (await _achats.AnnulerCommandeAsync(c.Id)).Erreur);
        await _achats.AnnulerReceptionAsync(bon.Id);

        Assert.True((await _achats.AnnulerCommandeAsync(c.Id)).Succes);
        Assert.Contains("confirmée", (await _achats.CreerReceptionAsync(c.Id, DateTime.Today, null, null, new[] { new LigneReceptionSaisie(ligne.Id, 1) }, "u")).Erreur);
    }

    [Fact]
    public async Task La_retenue_a_la_source_du_fournisseur_est_calculee_sur_le_HT_de_la_reception()
    {
        var f = await FournisseurAsync(tauxRetenue: 1.5m);
        var a = await ArticleAsync("A1", 19m);
        var c = await CommandeConfirmeeAsync(f, new LigneCommandeSaisie(a.ID, 3, 333.333m));
        var ligne = await LigneAsync(c.Id, a.ID);

        var (bon, _) = await _achats.CreerReceptionAsync(c.Id, DateTime.Today, null, null, new[] { new LigneReceptionSaisie(ligne.Id, 3) }, "u");

        Assert.Equal(999.999m, bon!.MontantHT);
        Assert.Equal(1.5m, bon.TauxRetenueSource);
        Assert.Equal(15m, bon.MontantRetenueSource);   // 999,999 × 1,5 % = 14,999985 → 15,000
    }
}
