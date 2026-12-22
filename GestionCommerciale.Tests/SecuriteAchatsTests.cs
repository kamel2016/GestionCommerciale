using System.Net;
using System.Text.RegularExpressions;
using GestionCommerciale.Data;
using GestionCommerciale.Enums;
using GestionCommerciale.Models;
using GestionCommerciale.Securite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace GestionCommerciale.Tests;

/// <summary>S20 : cycle d'achat complet par les vrais formulaires de l'application (rôle Stock).</summary>
public sealed partial class SecuriteTests
{
    private async Task<(int FournisseurId, int ArticleId)> FournisseurEtArticleAsync()
    {
        using var scope = _app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var f = new Fournisseur { Nom = "Fournisseur achats", EstActif = true };
        var a = new Article { Reference = "ACH-1", Libelle = "Câble achat", TauxTVA = 19m, PrixAchatHT = 4.5m, EstActif = true };
        db.AddRange(f, a);
        await db.SaveChangesAsync();
        return (f.Id, a.ID);
    }

    private static int IdDansLocation(HttpResponseMessage r)
        => int.Parse(Regex.Match(r.Headers.Location!.ToString(), @"/(\d+)$").Groups[1].Value);

    [Fact]
    public async Task Le_cycle_d_achat_complet_par_les_formulaires_fait_entrer_le_stock()
    {
        var (fournisseur, article) = await FournisseurEtArticleAsync();
        var c = await ConnecteAsync("stock@test.tn", Roles.Stock);

        // 1. Commande (prix saisi avec un point, comme l'envoie un champ numérique du navigateur)
        var creation = await EnvoyerAsync(c, "/Commande_Fournisseur/Create", new()
        {
            ["Saisie.FournisseurId"] = fournisseur.ToString(),
            ["Saisie.Lignes[0].ArticleId"] = article.ToString(),
            ["Saisie.Lignes[0].Quantite"] = "10",
            ["Saisie.Lignes[0].PrixUnitaireHT"] = "4.125",
        });
        Assert.Equal(HttpStatusCode.Redirect, creation.StatusCode);
        var commandeId = IdDansLocation(creation);
        var fiche = WebUtility.HtmlDecode(await c.GetStringAsync($"/Commande_Fournisseur/Details/{commandeId}"));
        Assert.Contains("41,250", fiche);              // 10 × 4,125, au format français
        Assert.Contains("En attente (brouillon)", fiche);

        // 2. Confirmation
        var confirmation = await EnvoyerAsync(c, $"/Commande_Fournisseur/Details/{commandeId}?handler=Confirmer", new(), pageDuJeton: $"/Commande_Fournisseur/Details/{commandeId}");
        Assert.Equal(HttpStatusCode.Redirect, confirmation.StatusCode);

        // 3. Réception de 6 sur 10 (le formulaire propose tout le reste par défaut)
        int ligneId;
        using (var scope = _app.Services.CreateScope())
            ligneId = await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().LignesCommandeFournisseur.Where(l => l.CommandeFournisseurId == commandeId).Select(l => l.Id).SingleAsync();
        var formulaire = await c.GetStringAsync($"/GoodsReceipt/Create?CommandeId={commandeId}");
        Assert.Contains($"name=\"Quantites[{ligneId}]\"", formulaire);
        var reception = await EnvoyerAsync(c, "/GoodsReceipt/Create", new()
        {
            ["CommandeId"] = commandeId.ToString(),
            ["DateReception"] = DateTime.Today.ToString("yyyy-MM-dd"),
            ["ReferenceFournisseur"] = "BL-777",
            [$"Quantites[{ligneId}]"] = "6",
        }, pageDuJeton: $"/GoodsReceipt/Create?CommandeId={commandeId}");
        Assert.Equal(HttpStatusCode.Redirect, reception.StatusCode);
        var bonId = IdDansLocation(reception);

        // 4. Validation : le stock entre
        var validation = await EnvoyerAsync(c, $"/GoodsReceipt/Details/{bonId}?handler=Valider", new(), pageDuJeton: $"/GoodsReceipt/Details/{bonId}");
        Assert.Equal(HttpStatusCode.Redirect, validation.StatusCode);
        using (var scope = _app.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            Assert.Equal(6, (await db.Articles.SingleAsync(a => a.ID == article)).Quantite);
            Assert.Equal(StatutCommande.EnPreparation, (await db.CommandesFournisseur.SingleAsync(x => x.Id == commandeId)).Statut);
            Assert.Equal(StatutBonReception.Valide, (await db.BonsReception.SingleAsync(b => b.Id == bonId)).Statut);
        }
        var ficheApres = WebUtility.HtmlDecode(await c.GetStringAsync($"/Commande_Fournisseur/Details/{commandeId}"));
        Assert.Contains("Partiellement reçue", ficheApres);

        // 5. Listes
        Assert.Contains("BL-777", await c.GetStringAsync("/GoodsReceipt/Index"));
        Assert.Contains("Fournisseur achats", await c.GetStringAsync("/Commande_Fournisseur/Index"));
    }

    [Fact]
    public async Task Une_reception_trop_grande_affiche_le_message_sans_rien_creer()
    {
        var (fournisseur, article) = await FournisseurEtArticleAsync();
        var c = await ConnecteAsync("stock@test.tn", Roles.Stock);
        var creation = await EnvoyerAsync(c, "/Commande_Fournisseur/Create", new()
        {
            ["Saisie.FournisseurId"] = fournisseur.ToString(),
            ["Saisie.Lignes[0].ArticleId"] = article.ToString(),
            ["Saisie.Lignes[0].Quantite"] = "2",
            ["Saisie.Lignes[0].PrixUnitaireHT"] = "1",
        });
        var commandeId = IdDansLocation(creation);
        await EnvoyerAsync(c, $"/Commande_Fournisseur/Details/{commandeId}?handler=Confirmer", new(), pageDuJeton: $"/Commande_Fournisseur/Details/{commandeId}");
        int ligneId;
        using (var scope = _app.Services.CreateScope())
            ligneId = await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().LignesCommandeFournisseur.Where(l => l.CommandeFournisseurId == commandeId).Select(l => l.Id).SingleAsync();

        var r = await EnvoyerAsync(c, "/GoodsReceipt/Create", new()
        {
            ["CommandeId"] = commandeId.ToString(),
            ["DateReception"] = DateTime.Today.ToString("yyyy-MM-dd"),
            [$"Quantites[{ligneId}]"] = "5",
        }, pageDuJeton: $"/GoodsReceipt/Create?CommandeId={commandeId}");

        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        Assert.Contains("reste à recevoir 2", WebUtility.HtmlDecode(await r.Content.ReadAsStringAsync()));
        using var lecture = _app.Services.CreateScope();
        Assert.False(await lecture.ServiceProvider.GetRequiredService<ApplicationDbContext>().BonsReception.AnyAsync());
    }

    [Fact]
    public async Task Un_vendeur_n_a_pas_acces_aux_achats()
    {
        var c = await ConnecteAsync("vente@test.tn", Roles.Vente);
        foreach (var url in new[] { "/Commande_Fournisseur/Index", "/GoodsReceipt/Index", "/GoodsReceipt/Create" })
            Assert.Contains("AccesRefuse", (await c.GetAsync(url)).Headers.Location!.ToString());
    }
}
