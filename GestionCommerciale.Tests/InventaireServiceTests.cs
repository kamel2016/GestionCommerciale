using GestionCommerciale.Enums;
using GestionCommerciale.Models;
using GestionCommerciale.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;

namespace GestionCommerciale.Tests;

/// <summary>S30 : inventaire physique : écarts transformés en ajustements numérotés, articles non comptés intacts, stock changé = refus.</summary>
public class InventaireServiceTests : ArticleTestBase
{
    private InventaireService Service() => new(Db, new StockService(Db), new NumerotationSqlite(Db), new Securite.Journal(Db, new HttpContextAccessor()));

    private async Task<int> ArticleAsync(string reference, int stock, decimal prixAchat = 10m, bool actif = true)
    {
        var a = new Article { Reference = reference, Libelle = "Article " + reference, Quantite = stock, PrixVenteHT = 20m, PrixAchatHT = prixAchat, TauxTVA = 19m, EstActif = actif };
        Db.Articles.Add(a);
        await Db.SaveChangesAsync();
        Db.ChangeTracker.Clear();
        return a.ID;
    }

    [Fact]
    public async Task La_feuille_ne_reprend_que_les_articles_actifs()
    {
        await ArticleAsync("INV-A", 5);
        await ArticleAsync("INV-B", 3, actif: false);
        var feuille = await Service().FeuilleAsync();
        Assert.Equal(new[] { "INV-A" }, feuille.Select(l => l.Reference));
        Assert.Equal(5, feuille[0].StockTheorique);
    }

    [Fact]
    public async Task Les_ecarts_deviennent_des_ajustements_numerotes_et_le_stock_prend_la_quantite_comptee()
    {
        var a = await ArticleAsync("INV-A", 10, prixAchat: 2.5m);
        var b = await ArticleAsync("INV-B", 4);
        var c = await ArticleAsync("INV-C", 7);   // compté juste
        var d = await ArticleAsync("INV-D", 9);   // non compté

        var r = await Service().ValiderAsync(new[] { new Comptage(a, 10, 12), new Comptage(b, 4, 1), new Comptage(c, 7, 7) }, "annuel", new DateTime(2026, 12, 31));

        Assert.True(r.Succes, r.Erreur);
        Assert.Equal("INV-2026-00001", r.Numero);
        Assert.Equal(2, r.Ecarts.Count);
        Assert.Equal(2 * 2.5m - 3 * 10m, r.Ecarts.Sum(e => e.Valeur));

        using var s = AutreSession();
        var stocks = await s.Articles.ToDictionaryAsync(x => x.ID, x => x.Quantite);
        Assert.Equal(12, stocks[a]); Assert.Equal(1, stocks[b]); Assert.Equal(7, stocks[c]); Assert.Equal(9, stocks[d]);
        var mvts = await s.MouvementsStock.Where(m => m.SourceType == "Inventaire").OrderBy(m => m.ArticleId).ToListAsync();
        Assert.Equal(2, mvts.Count);
        Assert.Equal(TypeMouvementStock.AjustementPositif, mvts[0].Type); Assert.Equal(2, mvts[0].Quantite);
        Assert.Equal(TypeMouvementStock.AjustementNegatif, mvts[1].Type); Assert.Equal(3, mvts[1].Quantite);
        Assert.All(mvts, m => Assert.Equal("INV-2026-00001", m.Reference));
        Assert.Contains("compté 1, théorique 4 – annuel", mvts[1].Commentaire);
        Assert.Contains(await s.Journal.ToListAsync(), j => j.Action == "Inventaire" && j.Detail.StartsWith("INV-2026-00001"));

        var historique = Assert.Single(await Service().HistoriqueAsync());
        Assert.Equal((2, 2, 3), (historique.NbArticles, historique.Entrees, historique.Sorties));
        var detail = await Service().DetailAsync("INV-2026-00001");
        Assert.Equal(new[] { (10, 12), (4, 1) }, detail.Select(e => (e.Theorique, e.Compte)));
    }

    [Fact]
    public async Task Si_un_stock_a_bouge_depuis_le_comptage_rien_n_est_valide()
    {
        var a = await ArticleAsync("INV-A", 10);
        var b = await ArticleAsync("INV-B", 4);
        var r = await Service().ValiderAsync(new[] { new Comptage(a, 10, 8), new Comptage(b, 6, 5) }, null, DateTime.Today);

        Assert.False(r.Succes);
        Assert.Equal(("INV-B", 6, 4), Assert.Single(r.StocksChanges));
        using var s = AutreSession();
        Assert.Equal(10, (await s.Articles.SingleAsync(x => x.ID == a)).Quantite);
        Assert.Empty(await s.MouvementsStock.ToListAsync());
    }

    [Fact]
    public async Task Sans_ecart_le_stock_n_est_pas_touche_et_aucun_numero_n_est_consomme()
    {
        var a = await ArticleAsync("INV-A", 10);
        var r = await Service().ValiderAsync(new[] { new Comptage(a, 10, 10) }, null, DateTime.Today);
        Assert.True(r.Succes);
        Assert.Null(r.Numero);
        using var s = AutreSession();
        Assert.Empty(await s.MouvementsStock.ToListAsync());
        Assert.Contains(await s.Journal.ToListAsync(), j => j.Action == "Inventaire" && j.Detail.Contains("aucun écart"));
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(10_000_000)]
    public async Task Une_quantite_negative_ou_demesuree_est_refusee(int compte)
    {
        var a = await ArticleAsync("INV-A", 10);
        var r = await Service().ValiderAsync(new[] { new Comptage(a, 10, compte) }, null, DateTime.Today);
        Assert.NotNull(r.Erreur);
    }

    [Fact]
    public async Task Rien_a_valider_ou_article_compte_deux_fois_est_refuse()
    {
        var a = await ArticleAsync("INV-A", 10);
        Assert.NotNull((await Service().ValiderAsync(Array.Empty<Comptage>(), null, DateTime.Today)).Erreur);
        Assert.NotNull((await Service().ValiderAsync(new[] { new Comptage(a, 10, 1), new Comptage(a, 10, 2) }, null, DateTime.Today)).Erreur);
    }

    [Fact]
    public void La_feuille_de_comptage_est_un_PDF()
    {
        QuestPDF.Settings.License = QuestPDF.Infrastructure.LicenseType.Community;
        var pdf = InventaireService.FeuillePdf(new[] { new LigneFeuille(1, "A", "Article", "619", "Câbles", 3, 1m) }, "PME", "Feuille", true);
        Assert.Equal("%PDF", System.Text.Encoding.ASCII.GetString(pdf, 0, 4));
    }
}
