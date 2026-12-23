using GestionCommerciale.Models;
using GestionCommerciale.Enums;
using GestionCommerciale.Models.Enums;
using GestionCommerciale.Services;
using Microsoft.EntityFrameworkCore;

namespace GestionCommerciale.Tests;

/// <summary>
/// S47 : remises par quantité en %, par catégorie ou pour tous les articles, seuil en pièces ou en cartons. Traduites en prix
/// dégressifs par article ; un article qui a ses propres prix dégressifs garde ceux-là ; la règle d'une catégorie remplace celle
/// de « tous les articles » ; rien ne change tant que les prix dégressifs sont désactivés.
/// </summary>
public class RemisesQuantiteS47Tests : ArticleTestBase
{
    private async Task ParametresAsync(bool degressifs = true, bool grilles = false)
    {
        var p = await Db.ParametresSociete.FirstOrDefaultAsync();
        if (p == null) { p = new ParametresSociete { RaisonSociale = "Test", MatriculeFiscale = "1234567/A/B/M/000", Adresse = "Tunis" }; Db.ParametresSociete.Add(p); }
        p.PrixDegressifsActifs = degressifs; p.GrillesTarifairesActives = grilles; p.RemiseClientAutomatique = false;
        await Db.SaveChangesAsync();
        Db.ChangeTracker.Clear();
    }

    private async Task<(int Boisson, int Boisson2, int Biscuit, int Propre, int SansCategorie)> DonneesAsync()
    {
        var boissons = new Category { Code = "BOI", Name = "Boissons" };
        var biscuits = new Category { Code = "BIS", Name = "Biscuits" };
        Db.AddRange(boissons, biscuits);
        await Db.SaveChangesAsync();
        var eau = new Article { Reference = "EAU", Libelle = "Eau 1,5 L", PrixVenteHT = 1m, TauxTVA = 19, Quantite = 999, CategoryId = boissons.Id, PiecesParCarton = 6 };
        var jus = new Article { Reference = "JUS", Libelle = "Jus 1 L", PrixVenteHT = 2.5m, TauxTVA = 19, Quantite = 999, CategoryId = boissons.Id };
        var bis = new Article { Reference = "BIS", Libelle = "Biscuit", PrixVenteHT = 0.8m, TauxTVA = 19, Quantite = 999, CategoryId = biscuits.Id, PiecesParCarton = 24 };
        var soda = new Article { Reference = "SODA", Libelle = "Soda", PrixVenteHT = 1.2m, TauxTVA = 19, Quantite = 999, CategoryId = boissons.Id, PiecesParCarton = 12 };
        var divers = new Article { Reference = "DIV", Libelle = "Divers", PrixVenteHT = 10m, TauxTVA = 19, Quantite = 999 };
        Db.AddRange(eau, jus, bis, soda, divers);
        await Db.SaveChangesAsync();
        Db.PrixDegressifs.Add(new PrixDegressif { ArticleId = soda.ID, QuantiteMin = 24, PrixHT = 1m });       // prix propre : garde le sien
        Db.RemisesQuantite.AddRange(
            new RemiseQuantite { CategoryId = boissons.Id, Seuil = 5, EnCartons = true, RemisePourcent = 3m },
            new RemiseQuantite { CategoryId = boissons.Id, Seuil = 10, EnCartons = true, RemisePourcent = 5m },
            new RemiseQuantite { CategoryId = null, Seuil = 100, EnCartons = false, RemisePourcent = 2m });
        await Db.SaveChangesAsync();
        Db.ChangeTracker.Clear();
        return (eau.ID, jus.ID, bis.ID, soda.ID, divers.ID);
    }

    private TarifService Tarifs() => new(Db);

    [Fact]
    public async Task Les_cartons_se_traduisent_en_pieces_et_la_remise_s_applique_au_bon_palier()
    {
        await ParametresAsync();
        var d = await DonneesAsync();
        var t = await Tarifs().TarifAsync(null);
        Assert.Equal(1m, TarifService.Prix(t, d.Boisson, 29).PrixHT);                 // 4 cartons + 5 pièces : rien
        Assert.Equal(0.97m, TarifService.Prix(t, d.Boisson, 30).PrixHT);              // 5 cartons de 6 = 30 pièces : −3 %
        Assert.Equal("Prix dégressif dès 30 pièces", TarifService.Prix(t, d.Boisson, 30).Origine);
        Assert.Equal(0.95m, TarifService.Prix(t, d.Boisson, 60).PrixHT);              // 10 cartons : −5 %
    }

    [Fact]
    public async Task Regle_en_cartons_ignoree_sans_pieces_par_carton_et_categorie_prioritaire_sur_tous()
    {
        await ParametresAsync();
        var d = await DonneesAsync();
        var t = await Tarifs().TarifAsync(null);
        Assert.False(t.Paliers.ContainsKey(d.Boisson2));                                  // jus : pas de pièces par carton, règles « Boissons » en cartons seulement
        Assert.Equal(2.5m, TarifService.Prix(t, d.Boisson2, 500).PrixHT);                 // et la règle « tous » ne s'applique pas : sa catégorie a des règles
        Assert.Equal(0.784m, TarifService.Prix(t, d.Biscuit, 100).PrixHT);                // biscuits : pas de règle propre → « tous » −2 % dès 100
        Assert.Equal(9.8m, TarifService.Prix(t, d.SansCategorie, 100).PrixHT);            // sans catégorie → « tous »
        Assert.Equal(10m, TarifService.Prix(t, d.SansCategorie, 99).PrixHT);
    }

    [Fact]
    public async Task Le_prix_degressif_propre_d_un_article_l_emporte()
    {
        await ParametresAsync();
        var d = await DonneesAsync();
        var t = await Tarifs().TarifAsync(null);
        Assert.Equal(new List<(int, decimal)> { (24, 1m) }, t.Paliers[d.Propre]);
        Assert.Equal(1m, TarifService.Prix(t, d.Propre, 60).PrixHT);
    }

    [Fact]
    public async Task Desactive_aucun_prix_ne_change()
    {
        await ParametresAsync(degressifs: false);
        var d = await DonneesAsync();
        var t = await Tarifs().TarifAsync(null);
        Assert.Empty(t.Paliers);
        Assert.Equal(1m, TarifService.Prix(t, d.Boisson, 600).PrixHT);
    }

    [Fact]
    public async Task La_remise_s_applique_au_prix_de_grille_du_client()
    {
        await ParametresAsync(grilles: true);
        var d = await DonneesAsync();
        var grille = new GrilleTarifaire { Nom = "Revendeurs", RemisePourcent = 10m };
        Db.GrillesTarifaires.Add(grille);
        await Db.SaveChangesAsync();
        var c = new Client { Code = "CLI-S47", Nom = "Superette", ModeFacturation = ModeFacturation.EnCompte, GrilleTarifaireId = grille.Id };
        Db.Clients.Add(c);
        await Db.SaveChangesAsync();
        Db.ChangeTracker.Clear();
        var t = await Tarifs().TarifAsync(c.Id, new[] { d.Boisson });
        Assert.Equal(0.9m, TarifService.Prix(t, d.Boisson, 6).PrixHT);                 // grille −10 %
        Assert.Equal(0.873m, TarifService.Prix(t, d.Boisson, 30).PrixHT);              // puis −3 % sur 0,900
    }
}
