using GestionCommerciale.Enums;
using GestionCommerciale.Models;
using GestionCommerciale.Models.Enums;
using GestionCommerciale.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using static GestionCommerciale.Services.AchatService;

namespace GestionCommerciale.Tests;

/// <summary>S36 : coût de revient et CMUP, factures et paiements fournisseurs, réapprovisionnement.</summary>
public sealed class AchatsS36Tests : ArticleTestBase
{
    private readonly AchatService _achats;
    private readonly FactureAchatService _factures;

    public AchatsS36Tests()
    {
        _achats = new AchatService(Db, new StockService(Db), new NumerotationService(Db), new RetenueSourceService(Db));
        _factures = new FactureAchatService(Db, new NumerotationService(Db), new Securite.Journal(Db, new HttpContextAccessor()));
    }

    private async Task<Fournisseur> FournisseurAsync(int delai = 30, decimal? retenue = null)
    {
        var f = new Fournisseur { Nom = "Fournisseur " + Guid.NewGuid().ToString("N")[..6], EstActif = true, DelaiPaiement = delai,
                                  SoumisRetenueSource = retenue != null, TauxRetenueSource = retenue };
        Db.Fournisseurs.Add(f);
        if (!await Db.ParametresSociete.AnyAsync())
            Db.ParametresSociete.Add(new ParametresSociete { RaisonSociale = "Test", MatriculeFiscale = "1234567/A/B/M/000", Adresse = "Tunis", TimbreFiscal = 1m });
        await Db.SaveChangesAsync();
        return f;
    }

    private async Task<Article> ArticleAsync(string reference, decimal prixAchat, int stock, int stockMin = 0, int? stockMax = null, int? fournisseur = null)
    {
        var a = new Article { Reference = reference, Libelle = "Article " + reference, TauxTVA = 19m, PrixAchatHT = prixAchat, Quantite = stock,
                              StockMin = stockMin, StockMax = stockMax, FournisseurId = fournisseur, EstActif = true };
        Db.Articles.Add(a);
        await Db.SaveChangesAsync();
        return a;
    }

    /// <summary>Commande confirmée puis bon de réception validé (tout reçu).</summary>
    private async Task<BonReception> ReceptionAsync(int fournisseur, decimal frais, params LigneCommandeSaisie[] lignes)
    {
        var (c, e1) = await _achats.CreerCommandeAsync(fournisseur, null, null, lignes);
        Assert.Null(e1);
        await _achats.ConfirmerCommandeAsync(c!.Id);
        var lc = await Db.LignesCommandeFournisseur.AsNoTracking().Where(l => l.CommandeFournisseurId == c.Id).ToListAsync();
        var (bon, e2) = await _achats.CreerReceptionAsync(c.Id, DateTime.Today, "BL-F", null, lc.Select(l => new LigneReceptionSaisie(l.Id, l.Quantite)).ToList(), "test");
        Assert.Null(e2);
        Assert.Equal((true, (string?)null), await _achats.ValiderReceptionAsync(bon!.Id, frais));
        Db.ChangeTracker.Clear();
        return await Db.BonsReception.Include(b => b.Lignes).SingleAsync(b => b.Id == bon.Id);
    }

    [Fact]
    public void Les_frais_d_approche_sont_repartis_au_prorata_du_montant_HT()
    {
        var l1 = new LigneBonReception { Quantite = 10, PrixUnitaireHT = 5m };
        var l2 = new LigneBonReception { Quantite = 20, PrixUnitaireHT = 2.5m };
        var l3 = new LigneBonReception { Quantite = 3, PrixUnitaireHT = 0m };
        var c = CoutsDeRevient(new[] { l1, l2, l3 }, 10m);
        Assert.Equal(5.5m, c[l1]);
        Assert.Equal(2.75m, c[l2]);
        Assert.Equal(0m, c[l3]);
        var g = new LigneBonReception { Quantite = 4, PrixUnitaireHT = 0m };
        Assert.Equal(2.5m, CoutsDeRevient(new[] { g }, 10m)[g]);   // lignes gratuites : prorata des quantités
    }

    [Fact]
    public async Task La_reception_calcule_le_cout_de_revient_et_le_cout_moyen_pondere()
    {
        var f = await FournisseurAsync();
        var a = await ArticleAsync("CMP", prixAchat: 4m, stock: 10);   // jamais valorisé : part du prix d'achat 4
        var bon = await ReceptionAsync(f.Id, 10m, new LigneCommandeSaisie(a.ID, 10, 5m));   // 5 + 10/10 = 6

        Assert.Equal(10m, bon.FraisApproche);
        Assert.Equal(6m, bon.Lignes.Single().CoutRevientUnitaire);
        var art = await Db.Articles.AsNoTracking().SingleAsync(x => x.ID == a.ID);
        Assert.Equal(5m, art.CMUP);              // (10 × 4 + 10 × 6) / 20
        Assert.Equal(4m, art.PrixAchatHT);       // réglage désactivé : la fiche ne change pas
        Assert.Equal(50m, bon.MontantHT);        // les frais ne changent pas le montant dû au fournisseur
        var mvt = await Db.MouvementsStock.AsNoTracking().SingleAsync(m => m.ArticleId == a.ID);
        Assert.Equal(6m, mvt.CoutUnitaire);

        var p = await Db.ParametresSociete.SingleAsync(); p.PrixAchatSuitDerniereReception = true; await Db.SaveChangesAsync(); Db.ChangeTracker.Clear();
        await ReceptionAsync(f.Id, 0m, new LigneCommandeSaisie(a.ID, 20, 8m));
        art = await Db.Articles.AsNoTracking().SingleAsync(x => x.ID == a.ID);
        Assert.Equal(6.5m, art.CMUP);            // (20 × 5 + 20 × 8) / 40
        Assert.Equal(8m, art.PrixAchatHT);
    }

    [Fact]
    public async Task Une_facture_fournisseur_reprend_ses_bons_et_se_paie_en_plusieurs_fois()
    {
        var f = await FournisseurAsync(delai: 45);
        var a = await ArticleAsync("FF", 10m, 0);
        var b1 = await ReceptionAsync(f.Id, 0m, new LigneCommandeSaisie(a.ID, 10, 10m));   // 100 HT, 119 TTC
        var b2 = await ReceptionAsync(f.Id, 0m, new LigneCommandeSaisie(a.ID, 5, 10m));    // 50 HT, 59,5 TTC
        Assert.Equal(2, (await _factures.BonsAFacturerAsync(f.Id)).Count);

        var date = DateTime.Today.AddDays(-2);
        var (fa, err) = await _factures.CreerAsync(new SaisieFactureAchat(f.Id, " F-778 ", date, null, new[] { b1.Id, b2.Id }, 180m, true, null));
        Assert.Null(err);
        Assert.Matches(@"^FF-\d{4}-\d{5}$", fa!.Numero);
        Assert.Equal(150m, fa.MontantHT);
        Assert.Equal(179.5m, fa.MontantTTC);       // 178,5 + timbre 1
        Assert.Equal(0.5m, fa.Ecart);
        Assert.Equal(date.AddDays(45), fa.DateEcheance);
        Db.ChangeTracker.Clear();
        Assert.All(await Db.BonsReception.Where(b => b.FournisseurId == f.Id).ToListAsync(), b => Assert.Equal(StatutBonReception.Liquide, b.Statut));
        Assert.Empty(await _factures.BonsAFacturerAsync(f.Id));
        Assert.Equal((false, "Ce bon de réception est liquidé : il ne peut plus être annulé."), await _achats.AnnulerReceptionAsync(b1.Id));

        // même numéro chez le même fournisseur : refusé
        var b3 = await ReceptionAsync(f.Id, 0m, new LigneCommandeSaisie(a.ID, 1, 10m));
        Assert.Equal("La facture n° F-778 de ce fournisseur est déjà enregistrée.",
            (await _factures.CreerAsync(new SaisieFactureAchat(f.Id, "F-778", DateTime.Today, null, new[] { b3.Id }, null, false, null))).Erreur);

        Assert.Null(await _factures.PayerAsync(new PaiementFournisseur { FactureAchatId = fa.Id, Montant = 100m, Mode = ModeReglement.Virement }));
        Assert.Equal("Le montant dépasse le reste à payer (79,500 DT).",
            (await _factures.PayerAsync(new PaiementFournisseur { FactureAchatId = fa.Id, Montant = 80m, Mode = ModeReglement.Cheque }))!.Replace('\u202F', ' ').Replace('\u00A0', ' '));
        Assert.Null(await _factures.PayerAsync(new PaiementFournisseur { FactureAchatId = fa.Id, Montant = 79.5m, Mode = ModeReglement.Traite, DateEcheance = DateTime.Today.AddDays(30) }));
        Db.ChangeTracker.Clear();
        Assert.Equal(0m, (await Db.FacturesAchat.SingleAsync(x => x.Id == fa.Id)).ResteAPayer);
        Assert.DoesNotContain(await _factures.DettesAsync(), d => d.Id == fa.Id);

        Assert.Equal("Annulez d'abord les paiements de cette facture.", await _factures.AnnulerAsync(fa.Id, "erreur"));
        foreach (var p in await Db.PaiementsFournisseur.Where(p => p.FactureAchatId == fa.Id).Select(p => p.Id).ToListAsync())
        {
            Assert.Null(await _factures.AnnulerPaiementAsync(p, "erreur de saisie"));
            Db.ChangeTracker.Clear();
        }
        Assert.Contains(await _factures.DettesAsync(), d => d.Id == fa.Id && d.Reste == 179.5m);
        Assert.Null(await _factures.AnnulerAsync(fa.Id, "facture remplacée"));
        Db.ChangeTracker.Clear();
        Assert.Equal(StatutBonReception.Valide, (await Db.BonsReception.SingleAsync(b => b.Id == b1.Id)).Statut);
        Assert.Equal(3, (await _factures.BonsAFacturerAsync(f.Id)).Count);
        Assert.True(await Db.Journal.CountAsync(j => j.Action.StartsWith("Facture fournisseur") || j.Action.StartsWith("Paiement fournisseur")) >= 6);
    }

    [Fact]
    public async Task La_facture_retient_la_retenue_a_la_source_des_bons()
    {
        var f = await FournisseurAsync(retenue: 1.5m);
        var a = await ArticleAsync("RS", 10m, 0);
        var b = await ReceptionAsync(f.Id, 0m, new LigneCommandeSaisie(a.ID, 100, 10m));
        var (fa, err) = await _factures.CreerAsync(new SaisieFactureAchat(f.Id, "R-1", DateTime.Today, DateTime.Today.AddDays(10), new[] { b.Id }, null, false, null));
        Assert.Null(err);
        Assert.Equal(b.MontantRetenueSource, fa!.MontantRetenueSource);
        Assert.True(fa.MontantRetenueSource > 0);
        Assert.Equal(fa.MontantTTC - fa.MontantRetenueSource, fa.NetAPayer);
    }

    [Fact]
    public async Task Le_reapprovisionnement_propose_les_quantites_et_cree_une_commande_par_fournisseur()
    {
        var f1 = await FournisseurAsync();
        var f2 = await FournisseurAsync();
        var a = await ArticleAsync("R-A", 3m, stock: 2, stockMin: 5, stockMax: 20, fournisseur: f1.Id);
        var b = await ArticleAsync("R-B", 3m, stock: 1, stockMin: 4, fournisseur: f2.Id);       // cible 2 × 4 = 8
        var c = await ArticleAsync("R-C", 3m, stock: 9, stockMin: 5, fournisseur: f1.Id);       // au-dessus du seuil
        var d = await ArticleAsync("R-D", 3m, stock: 0, stockMin: 2);                             // sans fournisseur
        Db.ArticleFournisseurs.Add(new ArticleFournisseur { ArticleId = a.ID, FournisseurId = f1.Id, PrixGrosHT = 2.75m });
        await Db.SaveChangesAsync();

        var service = new ReapprovisionnementService(Db, _achats);
        var s = (await service.SuggestionsAsync()).ToDictionary(x => x.ArticleId);
        Assert.Equal(new[] { a.ID, b.ID, d.ID }.OrderBy(x => x), s.Keys.OrderBy(x => x));
        Assert.Equal(18, s[a.ID].Quantite);
        Assert.Equal(2.75m, s[a.ID].PrixHT);
        Assert.Equal(7, s[b.ID].Quantite);

        Assert.StartsWith("L'article « Article R-D » n'a pas de fournisseur habituel", (await service.CreerCommandesAsync(new Dictionary<int, int> { [d.ID] = 2 })).Erreur);
        var (numeros, erreur) = await service.CreerCommandesAsync(new Dictionary<int, int> { [a.ID] = 15, [b.ID] = 7 });
        Assert.Null(erreur);
        Assert.Equal(2, numeros.Count);
        var ligneA = await Db.LignesCommandeFournisseur.AsNoTracking().SingleAsync(l => l.ArticleId == a.ID);
        Assert.Equal(15, ligneA.Quantite);
        Assert.Equal(2.75m, ligneA.PrixUnitaire);

        // déjà commandé : a (2 + 15 > 5) ne figure plus
        Assert.DoesNotContain(await service.SuggestionsAsync(), x => x.ArticleId == a.ID);
    }
}
