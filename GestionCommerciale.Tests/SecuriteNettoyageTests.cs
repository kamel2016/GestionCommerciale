using System.Net;
using GestionCommerciale.Data;
using GestionCommerciale.Models;
using GestionCommerciale.Securite;
using Microsoft.Extensions.DependencyInjection;

namespace GestionCommerciale.Tests;

/// <summary>S21 : pages factices et doublons supprimés, vraie fiche fournisseur.</summary>
public sealed partial class SecuriteTests
{
    [Theory]
    [InlineData("/Supplier")]
    [InlineData("/Supplier/Index")]
    [InlineData("/Suppliers/Create")]
    [InlineData("/Suppliers/Details/1")]
    [InlineData("/Fournisseurs/Delete")]
    [InlineData("/Commande_Client/Delete")]
    [InlineData("/Categories/Delete")]
    [InlineData("/Categories/Details")]
    public async Task Les_pages_factices_et_en_double_n_existent_plus(string url)
    {
        var c = await ConnecteAsync("admin@test.tn", Roles.Admin);
        Assert.Equal(HttpStatusCode.NotFound, (await c.GetAsync(url)).StatusCode);
    }

    [Fact]
    public async Task La_fiche_fournisseur_affiche_le_vrai_fournisseur_et_ses_conditions()
    {
        int id;
        using (var scope = _app.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var f = new Fournisseur { Nom = "Société Fiche Réelle", MatriculeFiscale = "1234567/A/B/M/000", Ville = "Sousse",
                DelaiPaiement = 60, SoumisRetenueSource = true, TauxRetenueSource = 1.5m, EstActif = true };
            db.Fournisseurs.Add(f); await db.SaveChangesAsync(); id = f.Id;
        }
        var c = await ConnecteAsync("stock@test.tn", Roles.Stock);

        var html = WebUtility.HtmlDecode(await c.GetStringAsync($"/Fournisseurs/Details/{id}"));

        Assert.Contains("Société Fiche Réelle", html);
        Assert.Contains("1234567/A/B/M/000", html);
        Assert.Contains("60 jour(s)", html);
        Assert.Contains("1,5 %", html);
        Assert.Contains("Aucune commande.", html);
        Assert.DoesNotContain("Antoine", html);   // l'ancienne page factice affichait un faux client
        Assert.Equal(HttpStatusCode.NotFound, (await c.GetAsync("/Fournisseurs/Details/999999")).StatusCode);
        Assert.Contains($"/Fournisseurs/Details/{id}", await c.GetStringAsync("/Fournisseurs"));   // lien depuis la liste
    }

    [Fact]
    public async Task La_liste_des_fournisseurs_supprime_un_fournisseur_sans_commande_et_refuse_sinon()
    {
        int libre, occupe;
        using (var scope = _app.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var a = new Fournisseur { Nom = "Libre", EstActif = true };
            var b = new Fournisseur { Nom = "Occupé", EstActif = true };
            db.AddRange(a, b); await db.SaveChangesAsync();
            db.CommandesFournisseur.Add(new CommandeFournisseur { NumeroCommande = "CF-X", FournisseurId = b.Id });
            await db.SaveChangesAsync();
            libre = a.Id; occupe = b.Id;
        }
        var c = await ConnecteAsync("stock@test.tn", Roles.Stock);

        await EnvoyerAsync(c, $"/Fournisseurs?handler=Delete&id={libre}", new(), pageDuJeton: "/Fournisseurs");
        await EnvoyerAsync(c, $"/Fournisseurs?handler=Delete&id={occupe}", new(), pageDuJeton: "/Fournisseurs");

        using var lecture = _app.Services.CreateScope();
        var dbl = lecture.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        Assert.Null(await dbl.Fournisseurs.FindAsync(libre));
        Assert.NotNull(await dbl.Fournisseurs.FindAsync(occupe));
    }
}

public class LiensVersPagesSupprimeesTests
{
    [Fact]
    public void Aucune_vue_ni_aucun_script_ne_mene_a_une_page_supprimee_en_S21()
    {
        // Constaté au parcours final : « Supprimer » sur la fiche catégorie menait à /Categories/Delete, retirée en S21 (404).
        var racine = AppContext.BaseDirectory;
        while (!File.Exists(Path.Combine(racine, "GestionCommerciale.sln"))) racine = Path.GetDirectoryName(racine)!;
        var projet = Path.Combine(racine, "GestionCommerciale");
        var fichiers = Directory.EnumerateFiles(Path.Combine(projet, "Pages"), "*.cshtml", SearchOption.AllDirectories)
            .Concat(Directory.EnumerateFiles(Path.Combine(projet, "wwwroot", "js"), "*.js"));
        var interdits = new[] { "Categories/Delete", "Categories/Details", "Fournisseurs/Delete", "Commande_Client/Delete", "/Supplier", "Suppliers/" };
        var fautifs = fichiers.SelectMany(f => interdits.Where(i => File.ReadAllText(f).Contains(i)).Select(i => $"{Path.GetFileName(f)} → {i}")).ToList();
        Assert.True(fautifs.Count == 0, string.Join(", ", fautifs));
    }
}
