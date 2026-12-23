using GestionCommerciale.Enums;
using GestionCommerciale.Models;
using GestionCommerciale.Models.Enums;
using GestionCommerciale.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using static GestionCommerciale.Services.AchatService;

namespace GestionCommerciale.Tests;

/// <summary>S37 : stock par dépôt, transferts, inventaire par dépôt, saisie au carton.</summary>
public sealed class DepotsS37Tests : ArticleTestBase
{
    private readonly StockService _stock;
    private readonly DepotService _depots;

    public DepotsS37Tests()
    {
        _stock = new StockService(Db);
        _depots = new DepotService(Db, new NumerotationService(Db), new Securite.Journal(Db, new HttpContextAccessor()));
    }

    private async Task<Article> ArticleAsync(int stock)
    {
        var a = new Article { Reference = "D" + Guid.NewGuid().ToString("N")[..6], Libelle = "Article dépôt", TauxTVA = 19m, PrixAchatHT = 10m, Quantite = stock, EstActif = true };
        Db.Articles.Add(a);
        await Db.SaveChangesAsync();
        return a;
    }

    private async Task<int> DepotAsync(string code)
    {
        Assert.Null(await _depots.EnregistrerAsync(null, code, "Dépôt " + code, null, true));
        return (await Db.Depots.SingleAsync(d => d.Code == code)).Id;
    }

    private async Task<Dictionary<int, int>> RepartitionAsync(int articleId)
    {
        Db.ChangeTracker.Clear();
        return (await _depots.StockArticleAsync(articleId)).ToDictionary(x => x.Depot.Id, x => x.Quantite);
    }

    [Fact]
    public async Task Le_stock_d_avant_les_depots_est_dans_le_depot_principal_et_un_mouvement_sans_depot_y_va()
    {
        var a = await ArticleAsync(12);
        var principal = (await _stock.DepotPrincipalAsync()).Id;
        Assert.Equal(12, (await RepartitionAsync(a.ID))[principal]);

        await _stock.EnregistrerMouvementAsync(a.ID, TypeMouvementStock.SortieFacture, 5, "test", "F1");
        await Db.SaveChangesAsync();
        var mvt = await Db.MouvementsStock.AsNoTracking().SingleAsync(m => m.ArticleId == a.ID);
        Assert.Equal(principal, mvt.DepotId);
        Assert.Equal(7, (await RepartitionAsync(a.ID))[principal]);
        Assert.Equal(7, (await Db.Articles.FindAsync(a.ID))!.Quantite);
    }

    [Fact]
    public async Task Une_sortie_est_refusee_si_le_depot_n_a_pas_assez_meme_si_le_total_suffit()
    {
        var a = await ArticleAsync(10);
        var sfax = await DepotAsync("SFAX");
        await _stock.EnregistrerMouvementAsync(a.ID, TypeMouvementStock.EntreeReception, 3, "test", "BR", depotId: sfax);
        await Db.SaveChangesAsync();

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            _stock.EnregistrerMouvementAsync(a.ID, TypeMouvementStock.SortieLivraison, 4, "test", "BL", depotId: sfax));
        Assert.Contains("Dépôt SFAX", ex.Message);
        Assert.Contains("disponible : 3", ex.Message);
    }

    [Fact]
    public async Task Un_transfert_deplace_le_stock_sans_changer_le_total_et_refuse_un_depot_insuffisant()
    {
        var a = await ArticleAsync(20);
        var principal = (await _stock.DepotPrincipalAsync()).Id;
        var sousse = await DepotAsync("SOUS");

        var (t, e) = await _depots.TransfererAsync(principal, sousse, new[] { new LigneTransfertSaisie(a.ID, 8) }, "camion", "admin");
        Assert.Null(e);
        Assert.StartsWith("TR-", t!.Numero);
        var r = await RepartitionAsync(a.ID);
        Assert.Equal(12, r[principal]);
        Assert.Equal(8, r[sousse]);
        Assert.Equal(20, (await Db.Articles.AsNoTracking().SingleAsync(x => x.ID == a.ID)).Quantite);
        Assert.Equal(20, await Db.StocksDepot.Where(s => s.ArticleId == a.ID).SumAsync(s => s.Quantite));

        var (_, e2) = await _depots.TransfererAsync(sousse, principal, new[] { new LigneTransfertSaisie(a.ID, 9) }, null, "admin");
        Assert.Contains("Stock insuffisant", e2);
        var (_, e3) = await _depots.TransfererAsync(sousse, sousse, new[] { new LigneTransfertSaisie(a.ID, 1) }, null, "admin");
        Assert.Equal("Choisissez deux dépôts différents.", e3);
        Assert.Equal(8, (await RepartitionAsync(a.ID))[sousse]);
    }

    [Fact]
    public async Task L_inventaire_d_un_depot_compare_au_stock_de_ce_depot_et_ajuste_ce_depot()
    {
        var a = await ArticleAsync(15);
        var principal = (await _stock.DepotPrincipalAsync()).Id;
        var bizerte = await DepotAsync("BIZ");
        await _depots.TransfererAsync(principal, bizerte, new[] { new LigneTransfertSaisie(a.ID, 5) }, null, "admin");
        Db.ChangeTracker.Clear();

        var inventaire = new InventaireService(Db, _stock, new NumerotationService(Db), new Securite.Journal(Db, new HttpContextAccessor()));
        var feuille = await inventaire.FeuilleAsync(null, bizerte);
        Assert.Equal(5, feuille.Single(l => l.ArticleId == a.ID).StockTheorique);

        var res = await inventaire.ValiderAsync(new[] { new Comptage(a.ID, 5, 3) }, "comptage", DateTime.Today, bizerte);
        Assert.True(res.Succes, res.Erreur);
        var r = await RepartitionAsync(a.ID);
        Assert.Equal(3, r[bizerte]);
        Assert.Equal(10, r[principal]);
        Assert.Equal(13, (await Db.Articles.AsNoTracking().SingleAsync(x => x.ID == a.ID)).Quantite);
    }

    [Fact]
    public async Task Une_reception_annulee_retire_la_marchandise_du_depot_ou_elle_est_entree()
    {
        var achats = new AchatService(Db, _stock, new NumerotationService(Db), new RetenueSourceService(Db));
        var f = new Fournisseur { Nom = "F dépôt", EstActif = true };
        Db.Fournisseurs.Add(f);
        await Db.SaveChangesAsync();
        var a = await ArticleAsync(0);
        var gabes = await DepotAsync("GAB");
        var (c, _) = await achats.CreerCommandeAsync(f.Id, null, null, new[] { new LigneCommandeSaisie(a.ID, 6, 10m) });
        await achats.ConfirmerCommandeAsync(c!.Id);
        var lc = await Db.LignesCommandeFournisseur.AsNoTracking().Where(l => l.CommandeFournisseurId == c.Id).ToListAsync();
        var (bon, _) = await achats.CreerReceptionAsync(c.Id, DateTime.Today, "X", null, lc.Select(l => new LigneReceptionSaisie(l.Id, 6)).ToList(), "t");
        Assert.Equal((true, (string?)null), await achats.ValiderReceptionAsync(bon!.Id, 0m, gabes));
        Assert.Equal(6, (await RepartitionAsync(a.ID))[gabes]);

        Assert.Equal((true, (string?)null), await achats.AnnulerReceptionAsync(bon.Id));
        var r = await RepartitionAsync(a.ID);
        Assert.Equal(0, r[gabes]);
        Assert.Equal(0, (await Db.Articles.AsNoTracking().SingleAsync(x => x.ID == a.ID)).Quantite);
    }

    [Fact]
    public async Task Un_depot_qui_contient_de_la_marchandise_ou_le_principal_ne_peut_pas_etre_desactive()
    {
        var a = await ArticleAsync(4);
        var principal = await _stock.DepotPrincipalAsync();
        var nabeul = await DepotAsync("NAB");
        await _depots.TransfererAsync(principal.Id, nabeul, new[] { new LigneTransfertSaisie(a.ID, 2) }, null, "admin");
        Db.ChangeTracker.Clear();
        Assert.Contains("encore de la marchandise", await _depots.EnregistrerAsync(nabeul, "NAB", "Nabeul", null, false));
        Assert.Contains("principal", await _depots.EnregistrerAsync(principal.Id, "PRINC", "Dépôt principal", null, false));
        Assert.Contains("déjà utilisé", await _depots.EnregistrerAsync(null, "nab", "Autre", null, true));
    }

    [Theory]
    [InlineData(27, 12, "2 cartons + 3 pièces")]
    [InlineData(24, 12, "2 cartons")]
    [InlineData(5, 12, "")]
    [InlineData(30, null, "")]
    public void Les_quantites_s_affichent_en_cartons(int pieces, int? parCarton, string attendu)
        => Assert.Equal(attendu, ConditionnementService.EnCartons(pieces, parCarton));

    [Fact]
    public async Task La_liste_des_cartons_n_est_fournie_que_si_la_saisie_au_carton_est_activee()
    {
        var a = await ArticleAsync(0);
        a.PiecesParCarton = 24;
        Db.ParametresSociete.Add(new ParametresSociete { RaisonSociale = "T", MatriculeFiscale = "1234567/A/B/M/000", Adresse = "Tunis" });
        await Db.SaveChangesAsync();
        var service = new ConditionnementService(Db);
        Assert.Null(await service.CartonsJsonAsync());
        (await Db.ParametresSociete.FirstAsync()).VenteAuCartonActive = true;
        await Db.SaveChangesAsync();
        Assert.Contains($"\"{a.ID}\":24", await service.CartonsJsonAsync());
    }
}
