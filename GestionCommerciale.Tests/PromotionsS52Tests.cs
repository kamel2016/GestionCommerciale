using GestionCommerciale.Models;
using GestionCommerciale.Services;
using Microsoft.EntityFrameworkCore;

namespace GestionCommerciale.Tests;

/// <summary>
/// S52 : promotions datées. Valables du premier au dernier jour inclus ; article, catégorie ou tous ; la plus avantageuse
/// l'emporte ; pas de cumul avec les prix dégressifs (le plus bas des deux) ; sans effet si désactivées ou arrêtées.
/// </summary>
public class PromotionsS52Tests : ArticleTestBase
{
    private static DateTime J => DateTime.Today;

    private async Task<(int Eau, int Jus, int Divers)> DonneesAsync(bool promotions = true, bool degressifs = false)
    {
        Db.ParametresSociete.Add(new ParametresSociete { RaisonSociale = "Test", PromotionsActives = promotions, PrixDegressifsActifs = degressifs });
        var boissons = new Category { Code = "BOI", Name = "Boissons" };
        Db.Add(boissons);
        await Db.SaveChangesAsync();
        var eau = new Article { Reference = "EAU", Libelle = "Eau", PrixVenteHT = 1m, TauxTVA = 19, Quantite = 99, CategoryId = boissons.Id };
        var jus = new Article { Reference = "JUS", Libelle = "Jus", PrixVenteHT = 2m, TauxTVA = 19, Quantite = 99, CategoryId = boissons.Id };
        var divers = new Article { Reference = "DIV", Libelle = "Divers", PrixVenteHT = 10m, TauxTVA = 19, Quantite = 99 };
        Db.AddRange(eau, jus, divers);
        await Db.SaveChangesAsync();
        Db.Promotions.AddRange(
            new Promotion { Nom = "Été boissons", DateDebut = J.AddDays(-2), DateFin = J, CategoryId = boissons.Id, RemisePourcent = 10m },
            new Promotion { Nom = "Eau choc", DateDebut = J, DateFin = J.AddDays(5), ArticleId = eau.ID, PrixHT = 0.8m },
            new Promotion { Nom = "Future", DateDebut = J.AddDays(1), DateFin = J.AddDays(9), RemisePourcent = 50m },
            new Promotion { Nom = "Finie", DateDebut = J.AddDays(-9), DateFin = J.AddDays(-1), RemisePourcent = 50m },
            new Promotion { Nom = "Arrêtée", DateDebut = J.AddDays(-1), DateFin = J.AddDays(9), RemisePourcent = 40m, EstArretee = true });
        await Db.SaveChangesAsync();
        Db.ChangeTracker.Clear();
        return (eau.ID, jus.ID, divers.ID);
    }

    [Fact]
    public async Task La_promotion_en_cours_la_plus_avantageuse_s_applique()
    {
        var d = await DonneesAsync();
        var t = await new TarifService(Db).TarifAsync(null);
        var eau = TarifService.Prix(t, d.Eau, 1);
        Assert.Equal(0.8m, eau.PrixHT);                                               // 0,80 fixe < 0,90 (−10 %)
        Assert.StartsWith("Promotion « Eau choc » jusqu'au", eau.Origine);
        Assert.Equal(1.8m, TarifService.Prix(t, d.Jus, 1).PrixHT);                    // catégorie, dernier jour inclus
        Assert.Equal(10m, TarifService.Prix(t, d.Divers, 1).PrixHT);                  // future, finie, arrêtée : rien
        Assert.Equal("Prix de vente", TarifService.Prix(t, d.Divers, 1).Origine);
    }

    [Fact]
    public async Task Desactivees_dans_les_parametres_rien_ne_change()
    {
        var d = await DonneesAsync(promotions: false);
        var t = await new TarifService(Db).TarifAsync(null);
        Assert.Equal(1m, TarifService.Prix(t, d.Eau, 1).PrixHT);
        Assert.Equal(2m, TarifService.Prix(t, d.Jus, 1).PrixHT);
    }

    [Fact]
    public async Task Pas_de_cumul_avec_les_prix_degressifs_le_plus_bas_gagne()
    {
        var d = await DonneesAsync(degressifs: true);
        Db.PrixDegressifs.AddRange(new PrixDegressif { ArticleId = d.Jus, QuantiteMin = 10, PrixHT = 1.9m }, new PrixDegressif { ArticleId = d.Jus, QuantiteMin = 50, PrixHT = 1.6m });
        await Db.SaveChangesAsync();
        var t = await new TarifService(Db).TarifAsync(null);
        Assert.Equal(1.8m, TarifService.Prix(t, d.Jus, 10).PrixHT);                   // promo 1,80 < palier 1,90
        Assert.StartsWith("Promotion", TarifService.Prix(t, d.Jus, 10).Origine);
        Assert.Equal(1.6m, TarifService.Prix(t, d.Jus, 50).PrixHT);                   // palier 1,60 < promo : pas 1,60 − 10 %
    }

    [Fact]
    public async Task Avec_une_grille_le_plus_bas_de_la_grille_et_de_la_promotion()
    {
        var d = await DonneesAsync();
        var p = await Db.ParametresSociete.SingleAsync(); p.GrillesTarifairesActives = true;
        var g = new GrilleTarifaire { Nom = "Revendeurs", RemisePourcent = 25m };
        Db.Add(g);
        await Db.SaveChangesAsync();
        var c = new Client { Code = "C52", Nom = "C52", GrilleTarifaireId = g.Id };
        Db.Add(c);
        await Db.SaveChangesAsync();
        var t = await new TarifService(Db).TarifAsync(c.Id);
        Assert.Equal(0.75m, TarifService.Prix(t, d.Eau, 1).PrixHT);                   // grille −25 % < promo 0,80
        Assert.Equal(1.5m, TarifService.Prix(t, d.Jus, 1).PrixHT);
    }
}
