using System.Net;
using System.Text;
using GestionCommerciale.Data;
using GestionCommerciale.Enums;
using GestionCommerciale.Infrastructure;
using GestionCommerciale.Models;
using GestionCommerciale.Models.Enums;
using GestionCommerciale.Securite;
using GestionCommerciale.Services;
using GestionCommerciale.Services.Interface;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace GestionCommerciale.Tests;

/// <summary>S66 : actions sur plusieurs documents cochés (valider, PDF groupé, e-mail, Excel, facturer des BL) et filtres de la liste.</summary>
public sealed partial class SecuriteTests
{
    private async Task<(int Article, int ClientMail, int ClientSansMail)> DonneesS66Async(IServiceProvider sp)
    {
        var db = sp.GetRequiredService<ApplicationDbContext>();
        QuestPDF.Settings.License = QuestPDF.Infrastructure.LicenseType.Community;
        db.ParametresSociete.Add(new ParametresSociete { RaisonSociale = "Grossiste Nour", MatriculeFiscale = "1234567A/A/M/000", Adresse = "Sfax", TimbreFiscal = 1m });
        var a = new Article { Reference = "S66", Libelle = "Huile 1 L", Quantite = 500, PrixVenteHT = 10m, TauxTVA = 19m };
        var c1 = new Client { Code = "CLI-S66A", Nom = "Épicerie Salma", Email = "salma@exemple.tn", ModeFacturation = ModeFacturation.Passager };
        var c2 = new Client { Code = "CLI-S66B", Nom = "Superette Amine", ModeFacturation = ModeFacturation.Passager };
        db.AddRange(a, c1, c2);
        await db.SaveChangesAsync();
        return (a.ID, c1.Id, c2.Id);
    }

    [Fact]
    public async Task S66_selection_vide_ou_trop_grande_refusee()
    {
        Assert.Null(ActionsGroupeesService.Selection(null, out var e1));
        Assert.Contains("Cochez", e1);
        Assert.Null(ActionsGroupeesService.Selection(Enumerable.Range(1, 101), out var e2));
        Assert.Contains("100", e2);
        Assert.Equal([3, 5], ActionsGroupeesService.Selection([3, 3, 0, -2, 5], out _));
        await Task.CompletedTask;
    }

    [Fact]
    public async Task S66_valider_et_imprimer_plusieurs_factures_avec_bilan_des_refus()
    {
        using var scope = _app.Services.CreateScope();
        var sp = scope.ServiceProvider;
        var (article, c1, c2) = await DonneesS66Async(sp);
        var factures = sp.GetRequiredService<IFactureService>();
        var b1 = (await factures.CreerDirecteAsync(c1, new[] { (article, 2) })).Id;
        var b2 = (await factures.CreerDirecteAsync(c2, new[] { (article, 3) })).Id;
        var deja = (await factures.CreerDirecteAsync(c1, new[] { (article, 1) })).Id;
        Assert.True((await factures.ValiderAsync(deja)).Item1);
        var service = sp.GetRequiredService<ActionsGroupeesService>();
        var db = sp.GetRequiredService<ApplicationDbContext>();

        var bilan = await service.ValiderFacturesAsync([b1, b2, deja, 9999]);
        Assert.Equal(2, bilan.Reussis);
        Assert.Equal("2 factures validées.", bilan.Message("facture validée", "factures validées"));
        Assert.Contains(bilan.Refus, r => r.Contains("déjà validée"));
        Assert.Contains(bilan.Refus, r => r.Contains("9999") && r.Contains("introuvable"));
        db.ChangeTracker.Clear();
        Assert.All(await db.Factures.Where(f => f.Id == b1 || f.Id == b2).ToListAsync(), f => Assert.Equal(StatutFacture.Validee, f.Statut));
        Assert.Equal(500 - 6, (await db.Articles.SingleAsync(x => x.ID == article)).Quantite);   // stock sorti une fois par facture

        // PDF groupé : un seul fichier, une page par facture, la facture annulée est écartée.
        var annulee = (await factures.CreerDirecteAsync(c2, new[] { (article, 1) })).Id;
        Assert.True((await factures.AnnulerAsync(annulee)).Item1);
        var (pdf, bilanPdf) = await service.PdfFacturesAsync([b1, annulee, deja]);
        Assert.NotNull(pdf);
        Assert.Equal("%PDF", Encoding.ASCII.GetString(pdf!, 0, 4));
        Assert.Equal(2, bilanPdf.Reussis);
        Assert.Contains(bilanPdf.Refus, r => r.Contains("annulée"));
        Assert.True(pdf!.Length > (await sp.GetRequiredService<IFacturePdfService>().GenererAsync(b1)).Length);
        var (rien, bilanRien) = await service.PdfFacturesAsync([annulee]);
        Assert.Null(rien);
        Assert.Equal(0, bilanRien.Reussis);
    }

    [Fact]
    public async Task S66_envoi_groupe_par_email_a_chaque_client()
    {
        var envoi = new EnvoiCourrielFactice();
        using var app = _app.WithWebHostBuilder(b => b.ConfigureTestServices(s => s.AddSingleton<IEnvoiCourriel>(envoi)));
        using var scope = app.Services.CreateScope();
        var sp = scope.ServiceProvider;
        var (article, c1, c2) = await DonneesS66Async(sp);
        var factures = sp.GetRequiredService<IFactureService>();
        var f1 = (await factures.CreerDirecteAsync(c1, new[] { (article, 2) })).Id;
        var f2 = (await factures.CreerDirecteAsync(c2, new[] { (article, 2) })).Id;
        var brouillon = (await factures.CreerDirecteAsync(c1, new[] { (article, 1) })).Id;
        Assert.True((await factures.ValiderAsync(f1)).Item1);
        Assert.True((await factures.ValiderAsync(f2)).Item1);

        var bilan = await sp.GetRequiredService<ActionsGroupeesService>().EnvoyerFacturesAsync([f1, f2, brouillon]);

        Assert.Equal(1, bilan.Reussis);
        var mail = Assert.Single(envoi.Envoyes);
        Assert.Equal("salma@exemple.tn", mail.A);
        Assert.Single(mail.Pieces);
        Assert.Contains(bilan.Refus, r => r.Contains("pas d'adresse e-mail"));
        Assert.Contains(bilan.Refus, r => r.Contains("validée"));

        envoi.EstConfigure = false;
        var nonConfigure = await sp.GetRequiredService<ActionsGroupeesService>().EnvoyerFacturesAsync([f1]);
        Assert.Equal(0, nonConfigure.Reussis);
        Assert.Contains("pas configuré", Assert.Single(nonConfigure.Refus));
    }

    [Fact]
    public async Task S66_facturer_plusieurs_bons_de_livraison()
    {
        using var scope = _app.Services.CreateScope();
        var sp = scope.ServiceProvider;
        var db = sp.GetRequiredService<ApplicationDbContext>();
        var (article, c1, _) = await DonneesS66Async(sp);
        async Task<int> BlAsync(StatutBonLivraison statut)
        {
            var commande = new CommandeClient { NumeroCommande = "CC-S66-" + Guid.NewGuid().ToString("N")[..6], ClientId = c1, Statut = StatutCommande.Confirmee };
            commande.LignesCommande.Add(new LigneCommandeClient { ArticleId = article, Quantite = 4, PrixUnitaire = 10m, TauxTVA = 19m });
            commande.RecalculerTotaux();
            db.CommandesClient.Add(commande);
            await db.SaveChangesAsync();
            var bl = new BonLivraison { Numero = "BL-S66-" + Guid.NewGuid().ToString("N")[..6], ClientId = c1, CommandeClientId = commande.Id, Statut = statut };
            bl.Lignes.Add(new LigneBonLivraison { ArticleId = article, LigneCommandeClientId = commande.LignesCommande.Single().Id, Quantite = 4, PrixUnitaire = 10m });
            db.BonsLivraison.Add(bl);
            await db.SaveChangesAsync();
            db.ChangeTracker.Clear();
            return bl.ID;
        }
        var v1 = await BlAsync(StatutBonLivraison.Valide);
        var v2 = await BlAsync(StatutBonLivraison.Valide);
        var brouillon = await BlAsync(StatutBonLivraison.Brouillon);
        var service = sp.GetRequiredService<ActionsGroupeesService>();

        var bilan = await service.FacturerBonsAsync([v1, v2, brouillon]);

        Assert.Equal(2, bilan.Reussis);
        Assert.Equal(2, bilan.IdsCrees.Count);
        Assert.Contains(bilan.Refus, r => r.Contains("doit d'abord être validé"));
        Assert.Equal(2, await db.Factures.CountAsync(f => f.Statut == StatutFacture.Brouillon && f.BonLivraisonId != null));

        var encore = await service.FacturerBonsAsync([v1]);
        Assert.Equal(0, encore.Reussis);
        Assert.Contains("déjà facturé", Assert.Single(encore.Refus));
        Assert.Equal(2, await db.Factures.CountAsync());
    }

    [Fact]
    public async Task S66_page_factures_filtres_et_actions_groupees_reservees_aux_ventes()
    {
        int b1, b2, payee;
        using (var scope = _app.Services.CreateScope())
        {
            var sp = scope.ServiceProvider;
            var (article, c1, c2) = await DonneesS66Async(sp);
            var factures = sp.GetRequiredService<IFactureService>();
            b1 = (await factures.CreerDirecteAsync(c1, new[] { (article, 2) })).Id;
            b2 = (await factures.CreerDirecteAsync(c2, new[] { (article, 2) })).Id;
            payee = (await factures.CreerDirecteAsync(c1, new[] { (article, 1) })).Id;
            Assert.True((await factures.ValiderAsync(payee)).Item1);
            var db = sp.GetRequiredService<ApplicationDbContext>();
            var f = await db.Factures.SingleAsync(x => x.Id == payee);
            f.StatutPaiement = StatutPaiement.Payee;
            await db.SaveChangesAsync();
        }
        var vente = await ConnecteAsync("vente-s66@test.tn", Roles.Vente);

        // Filtres : brouillons seulement, puis factures payées seulement.
        var brouillons = await vente.GetStringAsync("/Factures?Statut=Brouillon");
        Assert.Contains("data-selection=\"form-selection\"", brouillons);
        Assert.Contains("data-vues=\"factures\"", brouillons);
        Assert.Contains($"value=\"{b1}\" form=\"form-selection\"", brouillons);
        Assert.DoesNotContain($"value=\"{payee}\" form=\"form-selection\"", brouillons);
        var payees = await vente.GetStringAsync("/Factures?Paiement=Payee");
        Assert.Contains($"value=\"{payee}\" form=\"form-selection\"", payees);
        Assert.DoesNotContain($"value=\"{b1}\" form=\"form-selection\"", payees);

        // Valider la sélection : retour sur la liste filtrée, message de bilan.
        var r = await EnvoyerAsync(vente, "/Factures?handler=Valider&Statut=Brouillon",
            new() { ["ids"] = b1.ToString(), ["Statut"] = "Brouillon" }, pageDuJeton: "/Factures?Statut=Brouillon");
        Assert.Equal(HttpStatusCode.Redirect, r.StatusCode);
        Assert.Contains("Statut=Brouillon", r.Headers.Location!.ToString());
        using (var scope = _app.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            Assert.Equal(StatutFacture.Validee, (await db.Factures.SingleAsync(x => x.Id == b1)).Statut);
            Assert.Equal(StatutFacture.Brouillon, (await db.Factures.SingleAsync(x => x.Id == b2)).Statut);
        }

        // PDF groupé et Excel de la sélection.
        var pdf = await EnvoyerAsync(vente, "/Factures?handler=Pdf", new() { ["ids"] = b1.ToString() }, pageDuJeton: "/Factures");
        Assert.Equal("application/pdf", pdf.Content.Headers.ContentType!.MediaType);
        var excel = await EnvoyerAsync(vente, "/Factures?handler=Excel", new() { ["ids"] = payee.ToString() }, pageDuJeton: "/Factures");
        Assert.Contains("spreadsheet", excel.Content.Headers.ContentType!.MediaType);

        // Profil stock : aucune action sur les factures.
        await CreerCompteAsync("stock-s66@test.tn", Roles.Stock);
        var stock = Client();
        await EnvoyerAsync(stock, "/Compte/Connexion", new() { ["Email"] = "stock-s66@test.tn", ["MotDePasse"] = MotDePasse });
        var page = await stock.GetAsync("/Factures");
        Assert.True(page.StatusCode is HttpStatusCode.Forbidden or HttpStatusCode.Redirect);
        Assert.DoesNotContain("/Factures", page.Headers.Location?.ToString().Replace("ReturnUrl=%2FFactures", "") ?? "");
        await stock.PostAsync("/Factures?handler=Valider", new FormUrlEncodedContent(new Dictionary<string, string> { ["ids"] = b2.ToString() }));
        using (var scope = _app.Services.CreateScope())
            Assert.Equal(StatutFacture.Brouillon, (await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Factures.SingleAsync(x => x.Id == b2)).Statut);
    }
}
