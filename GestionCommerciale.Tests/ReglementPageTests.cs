using GestionCommerciale.Enums;
using GestionCommerciale.Models;
using GestionCommerciale.Models.Enums;
using GestionCommerciale.Pages.Factures;
using GestionCommerciale.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;

namespace GestionCommerciale.Tests;

/// <summary>S11 : la page des règlements propose une retenue modifiable, enregistre vraiment montant, retenue et certificat, et affiche les refus.</summary>
public class ReglementPageTests : ArticleTestBase
{
    private sealed class FauxTempData : ITempDataProvider
    {
        public IDictionary<string, object> LoadTempData(HttpContext context) => new Dictionary<string, object>();
        public void SaveTempData(HttpContext context, IDictionary<string, object> values) { }
    }

    private ReglementsModel Page()
    {
        var httpContext = new DefaultHttpContext();
        var actionContext = new ActionContext(httpContext, new RouteData(), new Microsoft.AspNetCore.Mvc.Abstractions.ActionDescriptor());
        return new ReglementsModel(Db, new ReglementService(Db))
        {
            PageContext = new PageContext(actionContext),
            TempData = new TempDataDictionary(httpContext, new FauxTempData())
        };
    }

    private async Task<int> FactureAsync(decimal ttc, decimal retenuePrevue)
    {
        var client = new Client { Code = "CLI-RP", Nom = "Client page règlement" };
        Db.Clients.Add(client);
        await Db.SaveChangesAsync();
        var f = new Facture
        {
            ClientId = client.Id, Statut = StatutFacture.Validee, Numero = "FAC-2026-00001", RegleCalcul = 2, TotalTtc = ttc, TotalHt = ttc,
            NetAPayer = ttc - retenuePrevue, MontantRetenueSource = retenuePrevue, RetenueSourceApplicable = retenuePrevue > 0, TauxRetenueSource = retenuePrevue > 0 ? 1.5m : 0m
        };
        Db.Factures.Add(f);
        await Db.SaveChangesAsync();
        Db.ChangeTracker.Clear();
        return f.Id;
    }

    [Fact]
    public async Task L_ouverture_propose_la_retenue_prevue_et_le_reste_a_encaisser_modifiables()
    {
        var id = await FactureAsync(110.000m, retenuePrevue: 10.000m);
        var page = Page();

        await page.OnGetAsync(id);

        Assert.Equal((100.000m, 10.000m), (page.Nouveau.Montant, page.Nouveau.MontantRetenueSource));
    }

    [Fact]
    public async Task Sans_retenue_prevue_tout_le_reste_est_a_encaisser()
    {
        var id = await FactureAsync(80.000m, retenuePrevue: 0m);
        var page = Page();

        await page.OnGetAsync(id);

        Assert.Equal((80.000m, 0m), (page.Nouveau.Montant, page.Nouveau.MontantRetenueSource));
    }

    [Fact]
    public async Task Un_envoi_enregistre_encaisse_retenue_et_certificat_et_redirige()
    {
        var id = await FactureAsync(110.000m, retenuePrevue: 10.000m);
        var page = Page();
        page.Nouveau = new Reglement { Montant = 99.000m, MontantRetenueSource = 11.000m, ReferenceCertificat = "TEJ-9", Mode = ModeReglement.Cheque, Reference = "CH-1" };

        var resultat = await page.OnPostAjouterAsync(id);

        Assert.IsType<RedirectToPageResult>(resultat);
        using var lecture = AutreSession();
        var f = await lecture.Factures.AsNoTracking().SingleAsync(x => x.Id == id);
        Assert.Equal((99.000m, 11.000m, StatutPaiement.Payee), (f.MontantRegle, f.RetenueRecue, f.StatutPaiement));
        Assert.Equal("TEJ-9", (await lecture.Reglements.AsNoTracking().SingleAsync()).ReferenceCertificat);
    }

    [Fact]
    public async Task L_annulation_depuis_la_page_garde_le_reglement_et_remet_la_facture_a_payer()
    {
        var id = await FactureAsync(100.000m, retenuePrevue: 0m);
        var page = Page();
        page.Nouveau = new Reglement { Montant = 100.000m, Mode = ModeReglement.Cheque };
        await page.OnPostAjouterAsync(id);
        using var avant = AutreSession();
        var reglementId = (await avant.Reglements.AsNoTracking().SingleAsync()).Id;

        var resultat = await Page().OnPostAnnulerAsync(id, reglementId, "Chèque sans provision");

        Assert.IsType<RedirectToPageResult>(resultat);
        using var lecture = AutreSession();
        var f = await lecture.Factures.AsNoTracking().SingleAsync(x => x.Id == id);
        Assert.Equal((0m, StatutPaiement.Impayee), (f.MontantRegle, f.StatutPaiement));
        Assert.True((await lecture.Reglements.AsNoTracking().SingleAsync()).Annule);
    }

    [Fact]
    public async Task Declarer_un_cheque_impaye_depuis_la_page_rouvre_la_facture_et_un_virement_est_refuse()
    {
        var id = await FactureAsync(100.000m, retenuePrevue: 0m);
        var page = Page();
        page.Nouveau = new Reglement { Montant = 60.000m, Mode = ModeReglement.Cheque };
        await page.OnPostAjouterAsync(id);
        var page2 = Page();
        page2.Nouveau = new Reglement { Montant = 40.000m, Mode = ModeReglement.Virement };
        await page2.OnPostAjouterAsync(id);
        using var avant = AutreSession();
        var lignes = await avant.Reglements.AsNoTracking().OrderBy(r => r.Id).ToListAsync();

        Assert.IsType<RedirectToPageResult>(await Page().OnPostImpayeAsync(id, lignes[0].Id, "Sans provision"));
        var refus = Page();
        await refus.OnPostImpayeAsync(id, lignes[1].Id, "x");

        Assert.Contains("chèque ou une traite", (string)refus.TempData["Erreur"]!);
        using var lecture = AutreSession();
        var f = await lecture.Factures.AsNoTracking().SingleAsync(x => x.Id == id);
        Assert.Equal((40.000m, StatutPaiement.PartiellementPayee), (f.MontantRegle, f.StatutPaiement));
    }

    [Fact]
    public async Task Une_annulation_sans_motif_est_signalee_et_ne_change_rien()
    {
        var id = await FactureAsync(100.000m, retenuePrevue: 0m);
        var page = Page();
        page.Nouveau = new Reglement { Montant = 40.000m, Mode = ModeReglement.Cheque };
        await page.OnPostAjouterAsync(id);
        using var avant = AutreSession();
        var reglementId = (await avant.Reglements.AsNoTracking().SingleAsync()).Id;

        var autre = Page();
        var resultat = await autre.OnPostAnnulerAsync(id, reglementId, "");

        Assert.IsType<RedirectToPageResult>(resultat);
        Assert.Contains("motif", (string)autre.TempData["Erreur"]!);
        using var lecture = AutreSession();
        Assert.False((await lecture.Reglements.AsNoTracking().SingleAsync()).Annule);
    }

    [Fact]
    public async Task Un_depassement_du_seuil_especes_reaffiche_la_page_avec_la_case_de_confirmation_puis_passe_une_fois_confirme()
    {
        Db.ParametresSociete.Add(new ParametresSociete { RaisonSociale = "Société test", MatriculeFiscale = "MF-TEST", Adresse = "Adresse de test", SeuilAlerteEspeces = 1000m });
        await Db.SaveChangesAsync();
        var id = await FactureAsync(5000.000m, retenuePrevue: 0m);

        var page = Page();
        page.Nouveau = new Reglement { Montant = 2000.000m, Mode = ModeReglement.Especes };
        Assert.IsType<PageResult>(await page.OnPostAjouterAsync(id));
        Assert.True(page.ConfirmationEspecesRequise);
        using (var lecture = AutreSession()) Assert.Equal(0, await lecture.Reglements.CountAsync());

        var confirmee = Page();
        confirmee.Nouveau = new Reglement { Montant = 2000.000m, Mode = ModeReglement.Especes, DepassementEspecesConfirme = true };
        Assert.IsType<RedirectToPageResult>(await confirmee.OnPostAjouterAsync(id));
        using var apres = AutreSession();
        Assert.True((await apres.Reglements.AsNoTracking().SingleAsync()).DepassementEspecesConfirme);
    }

    [Fact]
    public async Task Un_depassement_affiche_le_refus_dans_la_page_et_n_enregistre_rien()
    {
        var id = await FactureAsync(100.000m, retenuePrevue: 0m);
        var page = Page();
        page.Nouveau = new Reglement { Montant = 100.000m, MontantRetenueSource = 5.000m, Mode = ModeReglement.Virement };

        var resultat = await page.OnPostAjouterAsync(id);

        Assert.IsType<PageResult>(resultat);
        Assert.Contains(page.ModelState.Values.SelectMany(v => v.Errors), e => e.ErrorMessage.Contains("dépasse le reste"));
        using var lecture = AutreSession();
        Assert.Equal(0, await lecture.Reglements.CountAsync());
    }
}
