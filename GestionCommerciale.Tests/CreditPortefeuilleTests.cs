using System.Security.Claims;
using System.Text.Json;
using GestionCommerciale.Enums;
using GestionCommerciale.Models;
using GestionCommerciale.Models.Enums;
using GestionCommerciale.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using CreerCommande = GestionCommerciale.Pages.Commande_Client.CreateModel;

namespace GestionCommerciale.Tests;

/// <summary>S35 : encours client, plafond de crédit (avertir / bloquer), portefeuille des chèques et traites.</summary>
public class CreditPortefeuilleTests : ArticleTestBase
{
    private sealed class FauxTempData : ITempDataProvider
    {
        public IDictionary<string, object> LoadTempData(HttpContext context) => new Dictionary<string, object>();
        public void SaveTempData(HttpContext context, IDictionary<string, object> values) { }
    }

    private async Task ParametresAsync(ControlePlafond controle, bool effets = true)
    {
        var p = await Db.ParametresSociete.FirstOrDefaultAsync();
        if (p == null) { p = new ParametresSociete { RaisonSociale = "Test", MatriculeFiscale = "1234567/A/B/M/000", Adresse = "Tunis" }; Db.ParametresSociete.Add(p); }
        p.ControlePlafondCredit = controle; p.EncoursInclutEffets = effets;
        await Db.SaveChangesAsync();
        Db.ChangeTracker.Clear();
    }

    private async Task<(int Client, int Facture)> ClientAvecFactureAsync(decimal plafond, decimal ttc = 1000m)
    {
        var c = new Client { Code = "CLI-CRD", Nom = "Client crédit", PlafondCredit = plafond };
        Db.Clients.Add(c);
        await Db.SaveChangesAsync();
        var f = new Facture { Numero = "FAC-2026-09001", ClientId = c.Id, Statut = StatutFacture.Validee, TotalTtc = ttc, NetAPayer = ttc };
        Db.Factures.Add(f);
        await Db.SaveChangesAsync();
        Db.ChangeTracker.Clear();
        return (c.Id, f.Id);
    }

    private PortefeuilleService Portefeuille() => new(Db, new NumerotationSqlite(Db), new Securite.Journal(Db, new HttpContextAccessor()));

    [Fact]
    public async Task L_encours_compte_le_reste_du_et_les_cheques_non_encaisses_selon_le_parametre()
    {
        await ParametresAsync(ControlePlafond.Alerte);
        var (client, facture) = await ClientAvecFactureAsync(plafond: 2000m);
        await new ReglementService(Db).AjouterAsync(new Reglement { FactureId = facture, Montant = 300m, Mode = ModeReglement.Cheque, Reference = "CH-1" });
        Db.ChangeTracker.Clear();

        var e = await new EncoursService(Db).EncoursAsync(client);
        Assert.Equal(700m, e.FacturesNonSoldees);
        Assert.Equal(300m, e.EffetsNonEncaisses);
        Assert.Equal(1000m, e.Total);
        Assert.Equal(1000m, e.Disponible);

        await ParametresAsync(ControlePlafond.Alerte, effets: false);
        Assert.Equal(700m, (await new EncoursService(Db).EncoursAsync(client)).Total);
    }

    [Fact]
    public async Task Les_commandes_en_cours_comptent_pour_leur_reste_a_livrer_selon_le_parametre()
    {
        await ParametresAsync(ControlePlafond.Alerte);
        var (client, _) = await ClientAvecFactureAsync(plafond: 3000m, ttc: 0m);
        var a = new Article { Reference = "CRD-B", Libelle = "Article", Quantite = 100, PrixVenteHT = 100m, TauxTVA = 19m };
        Db.Articles.Add(a); await Db.SaveChangesAsync();
        CommandeClient Cmd(string n, StatutCommande s, int qte, int livree) => new()
        {
            NumeroCommande = n, ClientId = client, Statut = s, TauxRemiseGlobale = 10m,
            LignesCommande = { new LigneCommandeClient { ArticleId = a.ID, Quantite = qte, QuantiteLivree = livree, PrixUnitaire = 100m, TauxTVA = 19m } }
        };
        Db.CommandesClient.AddRange(Cmd("CC-1", StatutCommande.Confirmee, 10, 4), Cmd("CC-2", StatutCommande.Livree, 5, 5), Cmd("CC-3", StatutCommande.Annulee, 5, 0));
        await Db.SaveChangesAsync(); Db.ChangeTracker.Clear();

        // reste 6 × 100 × 0,90 × 1,19 = 642,600
        var e = await new EncoursService(Db).EncoursAsync(client);
        Assert.Equal(642.6m, e.CommandesEnCours);
        Assert.Equal(642.6m, e.Total);

        var p = await Db.ParametresSociete.SingleAsync(); p.EncoursInclutCommandes = false; await Db.SaveChangesAsync(); Db.ChangeTracker.Clear();
        Assert.Equal(0m, (await new EncoursService(Db).EncoursAsync(client)).Total);
    }

    [Fact]
    public async Task Le_controle_avertit_ou_bloque_selon_le_parametre_et_rien_sans_plafond()
    {
        var (client, _) = await ClientAvecFactureAsync(plafond: 1500m);
        await ParametresAsync(ControlePlafond.Alerte);
        var r = await new EncoursService(Db).ControlerAsync(client, 600m);
        Assert.True(r.Depasse); Assert.False(r.Bloquant);
        Assert.Equal("Plafond de crédit dépassé : encours 1 000,000 DT + cette commande 600,000 DT = 1 600,000 DT, pour un plafond de 1 500,000 DT.", r.Message!.Replace('\u202F', ' ').Replace('\u00A0', ' '));
        Assert.False((await new EncoursService(Db).ControlerAsync(client, 500m)).Depasse);

        await ParametresAsync(ControlePlafond.Blocage);
        Assert.True((await new EncoursService(Db).ControlerAsync(client, 600m)).Bloquant);
        await ParametresAsync(ControlePlafond.Aucun);
        Assert.False((await new EncoursService(Db).ControlerAsync(client, 600m)).Depasse);

        var c = await Db.Clients.SingleAsync(x => x.Id == client);
        c.PlafondCredit = 0; await Db.SaveChangesAsync();
        await ParametresAsync(ControlePlafond.Blocage);
        Assert.False((await new EncoursService(Db).ControlerAsync(client, 1_000_000m)).Depasse);
    }

    private CreerCommande Page(int client, int article, bool admin, bool passerOutre)
    {
        var http = new DefaultHttpContext();
        if (admin) http.User = new ClaimsPrincipal(new ClaimsIdentity(new[] { new Claim(ClaimTypes.Role, Securite.Roles.Admin) }, "test"));
        var action = new ActionContext(http, new RouteData(), new Microsoft.AspNetCore.Mvc.Abstractions.ActionDescriptor());
        return new CreerCommande(Db, NullLogger<CreerCommande>.Instance, new NumerotationSqlite(Db))
        {
            PageContext = new PageContext(action), TempData = new TempDataDictionary(http, new FauxTempData()),
            LignesJson = JsonSerializer.Serialize(new[] { new { articleId = article, quantite = 5, prixUnitaire = 0m } }),
            CommandeClient = new CommandeClient { ClientId = client, DateCommande = DateTime.Today },
            PasserOutrePlafond = passerOutre
        };
    }

    [Fact]
    public async Task Une_commande_au_dela_du_plafond_est_bloquee_sauf_administrateur_qui_confirme()
    {
        await ParametresAsync(ControlePlafond.Blocage);
        var (client, _) = await ClientAvecFactureAsync(plafond: 1200m);
        var a = new Article { Reference = "CRD-A", Libelle = "Article", Quantite = 100, PrixVenteHT = 100m, TauxTVA = 0m };
        Db.Articles.Add(a); await Db.SaveChangesAsync();

        var vendeur = Page(client, a.ID, admin: false, passerOutre: true);
        Assert.IsType<PageResult>(await vendeur.OnPostAsync());
        Assert.True(vendeur.PlafondBloquant);
        Assert.Contains("Seul un administrateur peut passer outre", vendeur.ModelState[string.Empty]!.Errors[0].ErrorMessage);

        Assert.IsType<PageResult>(await Page(client, a.ID, admin: true, passerOutre: false).OnPostAsync());
        Assert.IsType<RedirectToPageResult>(await Page(client, a.ID, admin: true, passerOutre: true).OnPostAsync());
        Assert.Equal(1, await Db.CommandesClient.CountAsync());
        Assert.Equal(1, await Db.Journal.CountAsync(j => j.Action == "Plafond dépassé"));

        await ParametresAsync(ControlePlafond.Alerte);
        var alerte = Page(client, a.ID, admin: false, passerOutre: false);
        Assert.IsType<RedirectToPageResult>(await alerte.OnPostAsync());
        Assert.Contains("Attention : Plafond de crédit dépassé", (string)alerte.TempData["Success"]!);
    }

    [Fact]
    public async Task Un_cheque_va_du_portefeuille_a_la_banque_puis_est_encaisse()
    {
        await ParametresAsync(ControlePlafond.Alerte);
        var (client, facture) = await ClientAvecFactureAsync(plafond: 0m);
        var service = new ReglementService(Db);
        var ch = await service.AjouterAsync(new Reglement { FactureId = facture, Montant = 400m, Mode = ModeReglement.Cheque, Reference = "CH-7", DateEcheance = DateTime.Today.AddDays(10) });
        var tr = await service.AjouterAsync(new Reglement { FactureId = facture, Montant = 100m, Mode = ModeReglement.Traite, Reference = "TR-1" });
        var vir = await service.AjouterAsync(new Reglement { FactureId = facture, Montant = 50m, Mode = ModeReglement.Virement });
        Db.ChangeTracker.Clear();

        Assert.Equal(EtatEffet.EnPortefeuille, (await Db.Reglements.FindAsync(ch.Id))!.Etat);
        Assert.Equal(DateTime.Today, (await Db.Reglements.FindAsync(tr.Id))!.DateEcheance);   // échéance par défaut
        Assert.Null((await Db.Reglements.FindAsync(vir.Id))!.Etat);
        Db.ChangeTracker.Clear();

        var p = Portefeuille();
        var aEcheance = await p.ListerAsync(VuePortefeuille.Portefeuille, DateTime.Today);
        Assert.Equal(new[] { "TR-1" }, aEcheance.Select(e => e.Reference));

        var numero = await p.RemettreAsync(new[] { ch.Id, tr.Id }, "BIAT Sfax", DateTime.Today);
        Assert.Matches(@"^REM-\d{4}-\d{5}$", numero);
        Db.ChangeTracker.Clear();
        await Assert.ThrowsAsync<InvalidOperationException>(() => Portefeuille().RemettreAsync(new[] { ch.Id }, "BIAT", DateTime.Today));   // déjà remis
        Db.ChangeTracker.Clear();

        var remis = await Portefeuille().ListerAsync(VuePortefeuille.Remis);
        Assert.Equal(2, remis.Count);
        Assert.All(remis, e => Assert.Equal(numero, e.NumeroRemise));
        QuestPDF.Settings.License = QuestPDF.Infrastructure.LicenseType.Community;   // ce test peut tourner seul
        Assert.True(PortefeuilleService.BordereauPdf(numero, remis, "Test").Length > 1000);

        Assert.Equal(1, await Portefeuille().EncaisserAsync(new[] { ch.Id }, DateTime.Today));
        Db.ChangeTracker.Clear();
        var totaux = await Portefeuille().TotauxAsync(DateTime.Today);
        Assert.Equal(0m, totaux.Portefeuille);
        Assert.Equal(100m, totaux.Remis);
        Assert.Equal(2, await Db.Journal.CountAsync(j => j.Action == "Remise en banque" || j.Action == "Encaissement"));
    }

    [Fact]
    public async Task Une_traite_impayee_rouvre_la_facture_et_sort_de_l_encours_des_effets()
    {
        await ParametresAsync(ControlePlafond.Alerte);
        var (client, facture) = await ClientAvecFactureAsync(plafond: 5000m);
        var tr = await new ReglementService(Db).AjouterAsync(new Reglement { FactureId = facture, Montant = 1000m, Mode = ModeReglement.Traite, Reference = "TR-9" });
        Db.ChangeTracker.Clear();
        Assert.Equal(1000m, (await new EncoursService(Db).EncoursAsync(client)).EffetsNonEncaisses);

        await new ReglementService(Db).DeclarerImpayeAsync(tr.Id, "Provision insuffisante");
        Db.ChangeTracker.Clear();
        var e = await new EncoursService(Db).EncoursAsync(client);
        Assert.Equal(0m, e.EffetsNonEncaisses);
        Assert.Equal(1000m, e.FacturesNonSoldees);
        Assert.Equal(new[] { "TR-9" }, (await Portefeuille().ListerAsync(VuePortefeuille.Impayes)).Select(x => x.Reference));
    }
}
