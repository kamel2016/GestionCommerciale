using GestionCommerciale.Enums;
using GestionCommerciale.Models;
using GestionCommerciale.Services;
using Microsoft.EntityFrameworkCore;

namespace GestionCommerciale.Tests;

/// <summary>S51 : réapprovisionnement selon les ventes récentes, le délai du fournisseur et l'arrondi au carton.</summary>
public class ReapproVentesS51Tests : ArticleTestBase
{
    private static readonly DateTime Jour = new(2026, 12, 23);

    private ReapprovisionnementService Service() => new(Db, new AchatService(Db, new StockService(Db), new NumerotationService(Db), new RetenueSourceService(Db)));

    private async Task<Article> ArticleAsync(string reference, int stock, int stockMin = 0, int? carton = null, int delai = 5)
    {
        var f = new Fournisseur { Nom = "F " + reference, DelaiLivraison = delai };
        var a = new Article { Reference = reference, Libelle = "Article " + reference, Quantite = stock, StockMin = stockMin, PiecesParCarton = carton, EstActif = true, PrixAchatHT = 1m, Fournisseur = f };
        Db.Add(a);
        await Db.SaveChangesAsync();
        return a;
    }

    private async Task VenteAsync(Article a, int quantite, int ilYaJours, TypeMouvementStock type = TypeMouvementStock.SortieLivraison)
    {
        Db.MouvementsStock.Add(new MouvementStock { ArticleId = a.ID, Type = type, Quantite = quantite, Date = Jour.AddDays(-ilYaJours) });
        await Db.SaveChangesAsync();
    }

    [Fact]
    public async Task Article_sans_minimum_propose_quand_il_va_manquer_avant_la_livraison()
    {
        var a = await ArticleAsync("V1", stock: 30);                    // 60 j de ventes : 120 − 0 → 2 / jour
        await VenteAsync(a, 100, 10);
        await VenteAsync(a, 30, 40, TypeMouvementStock.SortieFacture);
        await VenteAsync(a, 10, 5, TypeMouvementStock.RetourClient);
        // point de commande = 2 × (5 + 7) = 24 ≤ 30 : pas encore. On baisse le stock.
        Assert.Empty(await Service().SuggestionsAsync(Jour));
        a.Quantite = 20; await Db.SaveChangesAsync();
        var s = Assert.Single(await Service().SuggestionsAsync(Jour));
        Assert.Equal(2m, s.VentesParJour);
        Assert.Equal(10, s.JoursDeStock);
        Assert.Equal(2 * (5 + 7 + 30) - 20, s.Quantite);               // 64
        Assert.Equal("Rupture prévue dans 10 j, livraison en 5 j", s.Raison);
    }

    [Fact]
    public async Task Ventes_trop_anciennes_ne_comptent_pas()
    {
        var a = await ArticleAsync("V2", stock: 0);
        await VenteAsync(a, 500, 90);                                    // hors des 60 jours
        Assert.Empty(await Service().SuggestionsAsync(Jour));
    }

    [Fact]
    public async Task Arrondi_au_carton_et_reglage_desactive()
    {
        var a = await ArticleAsync("V3", stock: 0, carton: 12);
        await VenteAsync(a, 60, 3);                                      // 1 / jour → 42, arrondi 48
        Assert.Equal(48, Assert.Single(await Service().SuggestionsAsync(Jour)).Quantite);

        Db.ParametresSociete.Add(new ParametresSociete { RaisonSociale = "X", ReapproArrondiCarton = false });
        await Db.SaveChangesAsync();
        Assert.Equal(42, Assert.Single(await Service().SuggestionsAsync(Jour)).Quantite);

        (await Db.ParametresSociete.SingleAsync()).ReapproSelonVentes = false;
        await Db.SaveChangesAsync();
        Assert.Empty(await Service().SuggestionsAsync(Jour));          // plus de stock minimum : rien
    }

    [Fact]
    public async Task La_plus_grande_des_deux_regles_l_emporte()
    {
        var a = await ArticleAsync("V4", stock: 5, stockMin: 10);        // minimum : cible 20 → 15
        await VenteAsync(a, 120, 1);                                     // 2 / jour : cible 84 → 79
        var s = Assert.Single(await Service().SuggestionsAsync(Jour));
        Assert.Equal(79, s.Quantite);
    }
}
