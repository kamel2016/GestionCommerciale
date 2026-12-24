using System.Net;
using GestionCommerciale.Data;
using GestionCommerciale.Enums;
using GestionCommerciale.Models;
using GestionCommerciale.Models.Enums;
using GestionCommerciale.Securite;
using GestionCommerciale.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace GestionCommerciale.Tests;

/// <summary>S64 : vente au comptoir (calcul, facture validée et réglée, stock, monnaie, seuil espèces, ticket, accès).</summary>
public sealed partial class SecuriteTests
{
    private async Task<(int A, int B)> PreparerComptoirAsync(decimal seuilEspeces = 5000m)
    {
        using var scope = _app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        db.ParametresSociete.Add(new ParametresSociete { RaisonSociale = "Grossiste Nour", MatriculeFiscale = "1234567A/A/M/000", Adresse = "Sfax", TimbreFiscal = 1m, SeuilAlerteEspeces = seuilEspeces });
        var a = new Article { Reference = "S64-A", Libelle = "Huile 1 L", Quantite = 5, PrixVenteHT = 10m, TauxTVA = 19m, CodeBarre = "6191234567890" };
        var b = new Article { Reference = "S64-B", Libelle = "Sucre 1 kg", Quantite = 100, PrixVenteHT = 2m, TauxTVA = 7m };
        db.Articles.AddRange(a, b);
        await db.SaveChangesAsync();
        return (a.ID, b.ID);
    }

    [Fact]
    public async Task S64_vente_au_comptoir_facture_validee_reglee_et_stock_sorti()
    {
        var (a, b) = await PreparerComptoirAsync(seuilEspeces: 40m);
        using var scope = _app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var service = scope.ServiceProvider.GetRequiredService<ComptoirService>();
        var panier = new[] { new LigneComptoir(a, 2), new LigneComptoir(b, 3), new LigneComptoir(a, 1) };

        // Calcul : 3 × 10 + 3 × 2 = 36 HT ; TVA 5,700 + 0,420 ; timbre 1 ; total 43,120. Rien n'est créé.
        var calcul = await service.CalculerAsync(null, panier);
        Assert.Equal((36m, 6.12m, 1m, 43.12m), (calcul.TotalHt, calcul.TotalTva, calcul.Timbre, calcul.TotalTtc));
        Assert.Equal(3, calcul.Lignes.Single(l => l.ArticleId == a).Quantite);
        Assert.Equal(0, await db.Clients.CountAsync());

        // Refus sans aucune écriture.
        Assert.Contains("vide", (await service.VendreAsync(null, [], ModeReglement.Especes, null, null, null, false)).Erreur);
        Assert.Contains("numéro du chèque", (await service.VendreAsync(null, panier, ModeReglement.Cheque, null, null, null, false)).Erreur);
        Assert.Contains("inférieures au total", (await service.VendreAsync(null, panier, ModeReglement.Especes, 40m, null, null, false)).Erreur);
        var seuil = await service.VendreAsync(null, panier, ModeReglement.Especes, 50m, null, null, false);
        Assert.True(seuil.ConfirmationEspeces);
        Assert.Contains("Stock insuffisant", (await service.VendreAsync(null, [new(a, 9)], ModeReglement.Carte, null, null, null, false)).Erreur);
        Assert.Equal(0, await db.Factures.CountAsync());        // le brouillon refusé à la validation est supprimé

        // Vente en espèces confirmée : facture validée, réglée, stock sorti, monnaie à rendre conservée pour le ticket.
        var r = await service.VendreAsync(null, panier, ModeReglement.Especes, 50m, null, null, true);
        Assert.Null(r.Erreur);
        db.ChangeTracker.Clear();
        var f = await db.Factures.Include(x => x.Client).SingleAsync();
        Assert.Equal((StatutFacture.Validee, true, 50m, 43.12m, 43.12m), (f.Statut, f.VenteComptoir, f.EspecesRecues, f.TotalTtc, f.MontantRegle));
        Assert.Equal(("Client comptoir", ModeFacturation.Passager), (f.Client!.Nom, f.Client.ModeFacturation));
        Assert.Equal(f.ClientId, (await db.ParametresSociete.SingleAsync()).ClientComptoirId);
        Assert.Equal((2, 97), ((await db.Articles.SingleAsync(x => x.ID == a)).Quantite, (await db.Articles.SingleAsync(x => x.ID == b)).Quantite));

        // Deuxième vente, par carte : même client comptoir ; résumé du jour par mode.
        Assert.Null((await service.VendreAsync(null, [new(b, 1)], ModeReglement.Carte, null, null, null, false)).Erreur);
        Assert.Equal(1, await db.Clients.CountAsync());
        var jour = await service.DuJourAsync(f.Date);
        Assert.Equal((2, 43.12m + 3.14m, 43.12m, 3.14m, 0m), (jour.Nombre, jour.Total, jour.Especes, jour.Carte, jour.Cheque));
    }

    [Fact]
    public async Task S64_page_comptoir_vente_et_ticket()
    {
        var (a, _) = await PreparerComptoirAsync();
        var vente = await ConnecteAsync("vente-s64@test.tn", Roles.Vente);
        Assert.Contains("Vente au comptoir", WebUtility.HtmlDecode(await vente.GetStringAsync("/Comptoir")));
        var r = await EnvoyerAsync(vente, "/Comptoir", new() { ["ArticleIds"] = a.ToString(), ["Quantites"] = "2", ["Mode"] = "Carte" });
        Assert.Equal(HttpStatusCode.Redirect, r.StatusCode);
        var suite = WebUtility.HtmlDecode(await vente.GetStringAsync(r.Headers.Location!.ToString()));
        Assert.Matches(@"Vente FAC-\d{4}-\d+ encaissée : 24,800 DT\.", suite);

        using var scope = _app.Services.CreateScope();
        var id = (await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Factures.SingleAsync()).Id;
        var ticket = WebUtility.HtmlDecode(await vente.GetStringAsync($"/Comptoir/Ticket/{id}"));
        Assert.Contains("TOTAL TTC", ticket);
        Assert.Contains("Carte bancaire", ticket);
        Assert.Contains("Grossiste Nour", ticket);

        // Une erreur garde le panier à l'écran.
        var erreur = WebUtility.HtmlDecode(await (await EnvoyerAsync(vente, "/Comptoir", new() { ["ArticleIds"] = a.ToString(), ["Quantites"] = "50", ["Mode"] = "Carte" })).Content.ReadAsStringAsync());
        Assert.Contains("Stock insuffisant", erreur);
        Assert.Contains($"[{{\"id\":{a},\"q\":50}}]", erreur);

        var stock = await ConnecteAsync("stock-s64@test.tn", Roles.Stock);
        Assert.Contains("AccesRefuse", (await stock.GetAsync("/Comptoir")).Headers.Location!.ToString());
        Assert.Contains("AccesRefuse", (await stock.GetAsync($"/Comptoir/Ticket/{id}")).Headers.Location!.ToString());
    }
}
