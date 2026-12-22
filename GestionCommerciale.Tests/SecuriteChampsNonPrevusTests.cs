using System.Net;
using GestionCommerciale.Data;
using GestionCommerciale.Securite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace GestionCommerciale.Tests;

/// <summary>S23 : un formulaire trafiqué ne peut ni imposer l'identifiant, ni créer des objets liés en même temps.</summary>
public sealed partial class SecuriteTests
{
    [Fact]
    public async Task Une_creation_de_categorie_trafiquee_ne_cree_ni_sous_categorie_ni_article_ni_Id_impose()
    {
        var c = await ConnecteAsync("stock@test.tn", Roles.Stock);
        var r = await EnvoyerAsync(c, "/Categories/Create", new()
        {
            ["Category.Code"] = "TRAF", ["Category.Name"] = "Trafiquée", ["Category.IsActive"] = "true",
            ["Category.Id"] = "4242",
            ["Category.CreatedBy"] = "pirate",
            ["Category.SubCategories[0].Code"] = "CACHEE", ["Category.SubCategories[0].Name"] = "Cachée",
            ["Category.Articles[0].Reference"] = "ART-CACHE", ["Category.Articles[0].Libelle"] = "Caché", ["Category.Articles[0].Unite"] = "Pièce",
        });
        Assert.Equal(HttpStatusCode.Redirect, r.StatusCode);

        using var scope = _app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var cree = await db.Categories.SingleAsync(x => x.Code == "TRAF");
        Assert.NotEqual(4242, cree.Id);
        Assert.Equal("stock@test.tn", cree.CreatedBy);
        Assert.False(await db.Categories.AnyAsync(x => x.Code == "CACHEE"));
        Assert.False(await db.Articles.AnyAsync(a => a.Reference == "ART-CACHE"));
    }

    [Fact]
    public async Task Une_creation_de_client_trafiquee_ne_cree_pas_de_commande_ni_d_Id_impose()
    {
        var c = await ConnecteAsync("vente@test.tn", Roles.Vente);
        var r = await EnvoyerAsync(c, "/Clients/Create", new()
        {
            ["Client.TypeClient"] = "Particulier", ["Client.ModeFacturation"] = "Passager", ["Client.Nom"] = "Trafic",
            ["Client.Prenom"] = "Test", ["Client.Adresse"] = "Tunis",
            ["Client.Id"] = "4242",
            ["Client.CommandesClient[0].NumeroCommande"] = "CC-CACHEE",
        });
        Assert.Equal(HttpStatusCode.Redirect, r.StatusCode);

        using var scope = _app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var cree = await db.Clients.SingleAsync(x => x.Nom == "Trafic");
        Assert.NotEqual(4242, cree.Id);
        Assert.False(await db.CommandesClient.AnyAsync(x => x.NumeroCommande == "CC-CACHEE"));
    }
}

/// <summary>S23 : défauts trouvés en relisant les avertissements de compilation.</summary>
public sealed partial class SecuriteTests
{
    [Fact]
    public async Task La_modification_d_une_categorie_jamais_modifiee_s_ouvre_sans_erreur()
    {
        int id;
        using (var scope = _app.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var cat = new GestionCommerciale.Models.Category { Code = "NEUVE", Name = "Neuve", UpdatedAt = null };
            db.Categories.Add(cat); await db.SaveChangesAsync(); id = cat.Id;
        }
        var c = await ConnecteAsync("stock@test.tn", Roles.Stock);
        var r = await c.GetAsync($"/Categories/Edit/{id}");
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
    }

    [Fact]
    public async Task Une_commande_client_sans_client_est_refusee_avec_un_message()
    {
        var c = await ConnecteAsync("vente@test.tn", Roles.Vente);
        var r = await EnvoyerAsync(c, "/Commande_Client/Create", new() { ["LignesJson"] = "[]" });
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        Assert.Contains("Le client est obligatoire", WebUtility.HtmlDecode(await r.Content.ReadAsStringAsync()));
    }
}
