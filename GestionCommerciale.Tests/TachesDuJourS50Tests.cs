using GestionCommerciale.Enums;
using GestionCommerciale.Models;
using GestionCommerciale.Models.Enums;
using GestionCommerciale.Services;

namespace GestionCommerciale.Tests;

/// <summary>S50 : « À faire aujourd'hui » : une ligne par action, seulement s'il y a quelque chose à faire et selon le profil.</summary>
public class TachesDuJourS50Tests : ArticleTestBase
{
    private static readonly DateTime Jour = new(2026, 12, 23);
    private static readonly ProfilTaches Tout = new(true, true, true, true);

    private TachesDuJourService Service() => new(Db, new ReapprovisionnementService(Db,
        new AchatService(Db, new StockService(Db), new NumerotationService(Db), new RetenueSourceService(Db))));

    [Fact]
    public async Task Base_vide_rien_a_faire()
    {
        Assert.Empty(await Service().ListerAsync(Jour, Tout));
    }

    [Fact]
    public async Task Chaque_situation_donne_sa_ligne_urgent_d_abord()
    {
        var c = new Client { Code = "CLI-S50", Nom = "Client S50" };
        var fo = new Fournisseur { Nom = "Fournisseur S50" };
        var a = new Article { Reference = "S50", Libelle = "Sucre", Quantite = 3, StockMin = 10, PrixVenteHT = 2m, TauxTVA = 19, EstActif = true };
        Db.AddRange(c, fo, a);
        await Db.SaveChangesAsync();
        var cmd = new CommandeClient { NumeroCommande = "CC-S50", ClientId = c.Id, Statut = StatutCommande.EnAttente, Origine = OrigineCommande.Terrain, MontantTTC = 59.5m,
                                       LignesCommande = { new LigneCommandeClient { ArticleId = a.ID, Quantite = 5, PrixUnitaire = 2m } } };
        var f = new Facture { Numero = "FAC-S50", ClientId = c.Id, Statut = StatutFacture.Validee, Date = Jour.AddDays(-50), DateEcheance = Jour.AddDays(-40), TotalTtc = 100m, MontantRegle = 40m };
        Db.AddRange(cmd, f);
        Db.Devis.Add(new Devis { Numero = "DEV-S50", ClientId = c.Id, Statut = StatutDevis.Envoye, DateValidite = Jour.AddDays(2) });
        await Db.SaveChangesAsync();
        Db.Reglements.Add(new Reglement { FactureId = f.Id, Montant = 40m, Mode = ModeReglement.Cheque, Reference = "C1", DateEcheance = Jour.AddDays(1), Etat = EtatEffet.EnPortefeuille });
        Db.BonsLivraison.Add(new BonLivraison { Numero = "BL-S50", ClientId = c.Id, Statut = StatutBonLivraison.Valide, StatutLivraison = StatutLivraison.Echec });
        Db.FacturesAchat.Add(new FactureAchat { Numero = "FF-S50", ReferenceFournisseur = "R", FournisseurId = fo.Id, DateFacture = Jour, DateEcheance = Jour.AddDays(3), NetAPayer = 300m, Statut = StatutFactureAchat.Enregistree });
        await Db.SaveChangesAsync();

        var t = await Service().ListerAsync(Jour, Tout);
        Assert.Equal(new[]
        {
            "Confirmer 1 commande client", "Relancer 1 client", "Replanifier 1 livraison", "Commander 1 article manquant",
            "Rappeler pour 1 devis", "Remettre en banque 1 chèque ou traite", "Réapprovisionner 1 article", "Payer 1 facture fournisseur"
        }, t.Select(x => x.Titre));
        Assert.All(t.Take(4), x => Assert.Equal(UrgenceTache.Urgent, x.Urgence));
        Assert.Equal("dont 1 des commerciaux ou du portail", t[0].Detail);
        Assert.Equal(59.5m, t[0].Montant);
        Assert.Equal(60m, t[1].Montant);                                  // 100 − 40 de chèque déjà reçu
        Assert.Equal("/Factures/Relances", t[1].Lien);
        Assert.Equal(300m, t.Single(x => x.Titre.StartsWith("Payer")).Montant);
    }

    [Fact]
    public async Task Le_profil_filtre_les_lignes()
    {
        var c = new Client { Code = "CLI-S50B", Nom = "B" };
        var a = new Article { Reference = "S50B", Libelle = "Farine", Quantite = 0, StockMin = 5, EstActif = true };
        Db.AddRange(c, a);
        await Db.SaveChangesAsync();
        Db.CommandesClient.Add(new CommandeClient { NumeroCommande = "CC-S50B", ClientId = c.Id, Statut = StatutCommande.EnAttente });
        await Db.SaveChangesAsync();
        var vente = await Service().ListerAsync(Jour, new ProfilTaches(true, false, true, false));
        Assert.Contains(vente, x => x.Domaine == DomaineTache.Ventes);
        Assert.DoesNotContain(vente, x => x.Domaine == DomaineTache.Achats);
        var stock = await Service().ListerAsync(Jour, new ProfilTaches(false, true, true, false));
        Assert.DoesNotContain(stock, x => x.Domaine == DomaineTache.Ventes);
        Assert.Contains(stock, x => x.Titre == "Réapprovisionner 1 article");
    }
}
