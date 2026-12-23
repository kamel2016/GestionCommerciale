using GestionCommerciale.Enums;
using GestionCommerciale.Models;
using GestionCommerciale.Models.Enums;
using GestionCommerciale.Services;

namespace GestionCommerciale.Tests;

/// <summary>
/// S48 : trésorerie prévisionnelle. Semaines du lundi au dimanche ; factures clients au reste dû et à l'échéance ; chèques et
/// traites reçus non encaissés à leur échéance (tout de suite si échue) ; factures fournisseurs au reste à payer ; effets remis
/// aux fournisseurs à leur échéance ; retards à part, comptés la première semaine sur demande.
/// </summary>
public class TresorerieS48Tests : ArticleTestBase
{
    private static readonly DateTime Mercredi = new(2026, 12, 23);

    [Fact]
    public void Les_semaines_commencent_le_lundi()
    {
        Assert.Equal(new DateTime(2026, 12, 21), TresorerieService.Lundi(Mercredi));
        Assert.Equal(new DateTime(2026, 12, 21), TresorerieService.Lundi(new DateTime(2026, 12, 27)));   // dimanche
        Assert.Equal(new DateTime(2026, 12, 28), TresorerieService.Lundi(new DateTime(2026, 12, 28)));
    }

    [Fact]
    public void Calcul_par_semaine_solde_cumule_et_retards()
    {
        var flux = new List<FluxPrevu>
        {
            new(Mercredi.AddDays(-10), SensFlux.Entree, NatureFlux.FactureClient, 300m, "A", "F1", null, true),       // en retard
            new(Mercredi, SensFlux.Entree, NatureFlux.EffetClient, 100m, "B", "Chèque", null, false),
            new(Mercredi.AddDays(6), SensFlux.Sortie, NatureFlux.FactureFournisseur, 250m, "F", "FF1", null, false),  // mardi semaine 2
            new(Mercredi.AddDays(13), SensFlux.Sortie, NatureFlux.EffetFournisseur, 80m, "F", "Traite", null, false), // semaine 3
            new(Mercredi.AddDays(60), SensFlux.Entree, NatureFlux.FactureClient, 999m, "C", "F2", null, false),       // après l'horizon
        };
        var p = TresorerieService.Calculer(flux, Mercredi, 200m, 4, compterRetards: false);
        Assert.Equal(4, p.Semaines.Count);
        Assert.Equal(new[] { 300m, 50m, -30m, -30m }, p.Semaines.Select(s => s.Solde));
        Assert.Equal(new DateTime(2026, 12, 28), p.PremiereSemaineNegative!.Debut.AddDays(-7));
        Assert.Equal(300m, p.RetardsClients);
        Assert.Equal(999m, p.EntreesApres);

        var avec = TresorerieService.Calculer(flux, Mercredi, 200m, 4, compterRetards: true);
        Assert.Equal(new[] { 600m, 350m, 270m, 270m }, avec.Semaines.Select(s => s.Solde));
        Assert.Null(avec.PremiereSemaineNegative);
    }

    [Fact]
    public async Task Les_flux_viennent_des_factures_effets_et_achats()
    {
        var c = new Client { Code = "CLI-S48", Nom = "Client S48", ModeFacturation = ModeFacturation.EnCompte };
        var fo = new Fournisseur { Nom = "Fournisseur S48" };
        Db.AddRange(c, fo);
        await Db.SaveChangesAsync();
        var aJour = new Facture { Numero = "FAC-S48-1", ClientId = c.Id, Statut = StatutFacture.Validee, Date = Mercredi.AddDays(-5), DateEcheance = Mercredi.AddDays(9), TotalTtc = 500m, MontantRegle = 200m, TotalAvoirs = 50m };
        var retard = new Facture { Numero = "FAC-S48-2", ClientId = c.Id, Statut = StatutFacture.Validee, Date = Mercredi.AddDays(-40), DateEcheance = Mercredi.AddDays(-10), TotalTtc = 120m };
        var soldee = new Facture { Numero = "FAC-S48-3", ClientId = c.Id, Statut = StatutFacture.Validee, Date = Mercredi, TotalTtc = 80m, MontantRegle = 80m };
        var brouillon = new Facture { ClientId = c.Id, Statut = StatutFacture.Brouillon, Date = Mercredi, TotalTtc = 1000m };
        Db.Factures.AddRange(aJour, retard, soldee, brouillon);
        await Db.SaveChangesAsync();
        Db.Reglements.AddRange(
            new Reglement { FactureId = aJour.Id, Montant = 200m, Mode = ModeReglement.Traite, Reference = "T1", DateReglement = Mercredi, DateEcheance = Mercredi.AddDays(30), Etat = EtatEffet.EnPortefeuille },
            new Reglement { FactureId = soldee.Id, Montant = 80m, Mode = ModeReglement.Cheque, Reference = "C1", DateReglement = Mercredi, DateEcheance = Mercredi.AddDays(-2), Etat = EtatEffet.Remis },
            new Reglement { FactureId = soldee.Id, Montant = 70m, Mode = ModeReglement.Cheque, Reference = "C2", DateReglement = Mercredi, Etat = EtatEffet.Encaisse },
            new Reglement { FactureId = soldee.Id, Montant = 60m, Mode = ModeReglement.Especes, DateReglement = Mercredi });
        var achat = new FactureAchat { Numero = "FF-S48", ReferenceFournisseur = "A-77", FournisseurId = fo.Id, DateFacture = Mercredi, DateEcheance = Mercredi.AddDays(20), NetAPayer = 900m, MontantPaye = 400m, Statut = StatutFactureAchat.Enregistree };
        var annulee = new FactureAchat { Numero = "FF-S48-X", ReferenceFournisseur = "X", FournisseurId = fo.Id, DateFacture = Mercredi, DateEcheance = Mercredi, NetAPayer = 50m, Statut = StatutFactureAchat.Annulee };
        Db.FacturesAchat.AddRange(achat, annulee);
        await Db.SaveChangesAsync();
        Db.PaiementsFournisseur.AddRange(
            new PaiementFournisseur { FactureAchatId = achat.Id, Montant = 400m, Mode = ModeReglement.Cheque, Reference = "CE1", DatePaiement = Mercredi, DateEcheance = Mercredi.AddDays(5) },
            new PaiementFournisseur { FactureAchatId = achat.Id, Montant = 10m, Mode = ModeReglement.Traite, Reference = "TE0", DatePaiement = Mercredi, DateEcheance = Mercredi.AddDays(-1) });   // déjà débitée
        await Db.SaveChangesAsync();

        var flux = await new TresorerieService(Db).FluxAsync(Mercredi);
        Assert.Collection(flux.Where(f => f.Nature == NatureFlux.FactureClient).OrderBy(f => f.Date),
            f => { Assert.Equal(120m, f.Montant); Assert.True(f.EnRetard); },
            f => { Assert.Equal(250m, f.Montant); Assert.Equal(Mercredi.AddDays(9), f.Date); Assert.False(f.EnRetard); Assert.Equal("Client S48", f.Tiers); });
        var effets = flux.Where(f => f.Nature == NatureFlux.EffetClient).OrderBy(f => f.Date).ToList();
        Assert.Equal(new[] { 80m, 200m }, effets.Select(e => e.Montant));
        Assert.Equal(Mercredi, effets[0].Date);                    // chèque échu remis en banque : attendu tout de suite
        var sortie = Assert.Single(flux, f => f.Nature == NatureFlux.FactureFournisseur);
        Assert.Equal(500m, sortie.Montant);
        Assert.Equal("Facture A-77", sortie.Libelle);
        Assert.Equal($"/Achats/Facture/{achat.Id}", sortie.Lien);
        Assert.Equal(400m, Assert.Single(flux, f => f.Nature == NatureFlux.EffetFournisseur).Montant);
    }
}
