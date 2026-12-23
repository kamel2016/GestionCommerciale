using GestionCommerciale.Enums;
using GestionCommerciale.Models;
using GestionCommerciale.Models.Enums;
using GestionCommerciale.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;

namespace GestionCommerciale.Tests;

/// <summary>S38 : tournées de livraison, résultats, clôture, bons à livrer, documents.</summary>
public sealed class LivraisonsS38Tests : ArticleTestBase
{
    private readonly TourneeService _tournees;
    private Client _client = null!;
    private Article _article = null!;

    public LivraisonsS38Tests()
    {
        _tournees = new TourneeService(Db, new NumerotationService(Db), new Securite.Journal(Db, new HttpContextAccessor()));
    }

    private async Task<int> LivreurAsync(string nom = "Sami", string? compte = null)
    {
        Assert.Null(await _tournees.EnregistrerLivreurAsync(null, nom, "98 000 000", "Isuzu 123 TU 4567", compte, true));
        return (await Db.Livreurs.SingleAsync(l => l.Nom == nom)).Id;
    }

    private async Task<int> BlAsync(StatutLivraison? suivi = StatutLivraison.AFaire, StatutBonLivraison statut = StatutBonLivraison.Valide)
    {
        if (_client == null)
        {
            _client = new Client { Nom = "Épicerie Centrale", Adresse = "Rue de Marseille", Ville = "Tunis", Telephone = "71 000 000" };
            _article = new Article { Reference = "L" + Guid.NewGuid().ToString("N")[..5], Libelle = "Eau 1,5 L", TauxTVA = 7m, PrixAchatHT = 1m, Quantite = 100, PiecesParCarton = 6, Emplacement = "B-02", EstActif = true };
            Db.AddRange(_client, _article);
            await Db.SaveChangesAsync();
        }
        var bl = new BonLivraison { Numero = "BL-" + Guid.NewGuid().ToString("N")[..6], ClientId = _client.Id, Statut = statut, StatutLivraison = suivi,
                                    Lignes = { new LigneBonLivraison { ArticleId = _article.ID, Quantite = 14, PrixUnitaire = 0.5m } } };
        Db.BonsLivraison.Add(bl);
        await Db.SaveChangesAsync();
        Db.ChangeTracker.Clear();
        return bl.ID;
    }

    [Fact]
    public async Task Seuls_les_bl_valides_suivis_et_non_livres_sont_a_livrer()
    {
        var aFaire = await BlAsync();
        var ancien = await BlAsync(suivi: null);                                  // BL d'avant S38 : non suivi
        var brouillon = await BlAsync(suivi: null, statut: StatutBonLivraison.Brouillon);
        var annule = await BlAsync(statut: StatutBonLivraison.Annule);
        var ids = (await _tournees.BonsALivrerAsync()).Select(b => b.ID).ToList();
        Assert.Contains(aFaire, ids);
        Assert.DoesNotContain(ancien, ids);
        Assert.DoesNotContain(brouillon, ids);
        Assert.DoesNotContain(annule, ids);
    }

    [Fact]
    public async Task Un_bl_valide_devient_a_livrer()
    {
        var a = new Article { Reference = "LV1", Libelle = "Article", TauxTVA = 19m, Quantite = 10, EstActif = true };
        var c = new Client { Nom = "Client BL" };
        Db.AddRange(a, c);
        await Db.SaveChangesAsync();
        var bl = new BonLivraison { Numero = "BL-T1", ClientId = c.Id, Lignes = { new LigneBonLivraison { ArticleId = a.ID, Quantite = 2, PrixUnitaire = 1m } } };
        Db.BonsLivraison.Add(bl);
        await Db.SaveChangesAsync();
        var (ok, erreur) = await new BonLivraisonService(Db, new StockService(Db)).ValiderAsync(bl.ID);
        Assert.True(ok, erreur);
        Db.ChangeTracker.Clear();
        Assert.Equal(StatutLivraison.AFaire, (await Db.BonsLivraison.SingleAsync(b => b.ID == bl.ID)).StatutLivraison);
    }

    [Fact]
    public async Task Une_tournee_se_cree_s_ordonne_se_livre_et_se_termine()
    {
        var livreur = await LivreurAsync();
        var bl1 = await BlAsync(); var bl2 = await BlAsync(); var bl3 = await BlAsync();
        var (t, e) = await _tournees.CreerAsync(DateTime.Today, livreur, null, "Tunis centre", new[] { bl1, bl2, bl3 });
        Assert.Null(e);
        Assert.StartsWith("TOU-", t!.Numero);
        Assert.Equal("Isuzu 123 TU 4567", t.Vehicule);                           // véhicule habituel repris
        Assert.Empty(await _tournees.BonsALivrerAsync());                           // plus à livrer : dans la tournée

        Assert.Null(await _tournees.DeplacerAsync(t.Id, bl3, -1));
        Db.ChangeTracker.Clear();
        Assert.Equal(new[] { bl1, bl3, bl2 }, (await Db.BonsLivraison.Where(b => b.TourneeId == t.Id).OrderBy(b => b.OrdreTournee).Select(b => b.ID).ToListAsync()));

        Assert.Null(await _tournees.DemarrerAsync(t.Id));
        Assert.Null(await _tournees.NoterLivraisonAsync(new SaisieLivraison(bl1, true, "Mohamed", null, 7m, ModeReglement.Especes)));
        Assert.Equal("Indiquez pourquoi la livraison n'a pas pu se faire.", await _tournees.NoterLivraisonAsync(new SaisieLivraison(bl3, false, null, " ", null, null)));
        Assert.Null(await _tournees.NoterLivraisonAsync(new SaisieLivraison(bl3, false, null, "Magasin fermé", null, null)));
        Assert.Contains("Il reste 1 bon", await _tournees.TerminerAsync(t.Id));
        Assert.Equal("Indiquez le mode de paiement de la somme encaissée.", await _tournees.NoterLivraisonAsync(new SaisieLivraison(bl2, true, null, null, 7m, null)));
        Assert.Null(await _tournees.NoterLivraisonAsync(new SaisieLivraison(bl2, true, null, null, null, null)));
        Assert.Null(await _tournees.TerminerAsync(t.Id));

        Db.ChangeTracker.Clear();
        var b1 = await Db.BonsLivraison.SingleAsync(b => b.ID == bl1);
        Assert.Equal(StatutLivraison.Livree, b1.StatutLivraison);
        Assert.Equal("Mohamed", b1.Receptionnaire);
        Assert.Equal(7m, b1.MontantEncaisse);
        Assert.Equal(StatutTournee.Terminee, (await Db.Tournees.SingleAsync(x => x.Id == t.Id)).Statut);
        // le non-livré redevient à livrer pour une prochaine tournée
        Assert.Equal(new[] { bl3 }, (await _tournees.BonsALivrerAsync()).Select(b => b.ID).ToArray());
        Assert.Equal("Cette tournée est close.", await _tournees.NoterLivraisonAsync(new SaisieLivraison(bl1, false, null, "x", null, null)));
    }

    [Fact]
    public async Task Un_bon_deja_dans_une_tournee_ne_peut_pas_etre_mis_dans_une_autre_et_l_annulation_le_libere()
    {
        var livreur = await LivreurAsync();
        var bl = await BlAsync();
        var (t, _) = await _tournees.CreerAsync(DateTime.Today, livreur, null, null, new[] { bl });
        var (_, e) = await _tournees.CreerAsync(DateTime.Today, livreur, null, null, new[] { bl });
        Assert.Contains("n'est plus à livrer", e);
        Assert.Equal(1, await Db.Tournees.CountAsync());                             // rien créé
        Assert.Null(await _tournees.AnnulerAsync(t!.Id));
        Assert.Contains(bl, (await _tournees.BonsALivrerAsync()).Select(b => b.ID));
        Assert.Contains("pas encore partie", await _tournees.AnnulerAsync(t.Id));
    }

    [Fact]
    public async Task Un_livreur_ne_note_que_ses_propres_tournees()
    {
        var sami = await LivreurAsync("Sami", "compte-sami");
        await LivreurAsync("Ali", "compte-ali");
        var bl = await BlAsync();
        await _tournees.CreerAsync(DateTime.Today, sami, null, null, new[] { bl });
        Assert.Equal("Cette tournée n'est pas la vôtre.", await _tournees.NoterLivraisonAsync(new SaisieLivraison(bl, true, null, null, null, null), "compte-ali"));
        Assert.Null(await _tournees.NoterLivraisonAsync(new SaisieLivraison(bl, true, null, null, null, null), "compte-sami"));
        Assert.Contains("déjà relié", await _tournees.EnregistrerLivreurAsync(null, "Autre", null, null, "compte-sami", true));
    }

    [Fact]
    public async Task Un_bl_dans_une_tournee_ouverte_ne_peut_pas_etre_annule()
    {
        var livreur = await LivreurAsync();
        var bl = await BlAsync();
        await _tournees.CreerAsync(DateTime.Today, livreur, null, null, new[] { bl });
        var (ok, erreur) = await new BonLivraisonService(Db, new StockService(Db)).AnnulerAsync(bl);
        Assert.False(ok);
        Assert.Contains("retirez-le d'abord", erreur);
    }

    [Fact]
    public async Task Les_documents_de_tournee_sont_des_pdf_et_le_chargement_additionne_les_articles()
    {
        QuestPDF.Settings.License = QuestPDF.Infrastructure.LicenseType.Community;
        var livreur = await LivreurAsync();
        var (t, _) = await _tournees.CreerAsync(DateTime.Today, livreur, null, null, new[] { await BlAsync(), await BlAsync() });
        Db.ChangeTracker.Clear();
        var tournee = (await _tournees.ChargerAsync(t!.Id))!;
        var chargement = TourneeService.Chargement(tournee.Bons);
        var ligne = Assert.Single(chargement);
        Assert.Equal(28, ligne.Quantite);
        Assert.Equal("4 cartons + 4 pièces", ConditionnementService.EnCartons(ligne.Quantite, ligne.PiecesParCarton));
        foreach (var pdf in new[] { TourneeService.ChargementPdf(tournee, "Test"), TourneeService.FeuilleDeRoutePdf(tournee, "Test"), TourneeService.BonPreparationPdf(tournee.Bons[0], "Test") })
            Assert.Equal("%PDF", System.Text.Encoding.ASCII.GetString(pdf, 0, 4));
    }
}
