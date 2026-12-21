using System.Net;
using GestionCommerciale.Data;
using GestionCommerciale.Models;
using GestionCommerciale.Securite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace GestionCommerciale.Tests;

/// <summary>S18e (décision de l'utilisateur du 2026-12-21) : le matricule fiscal des fournisseurs suit la même règle que
/// celui de la société et des clients (7 chiffres, 3 lettres, 3 chiffres ; facultatif). Testé dans l'application réelle,
/// car le contrôle passe par la validation des formulaires.</summary>
public sealed partial class SecuriteTests
{
    private async Task<Fournisseur?> FournisseurAsync(string nom)
    {
        using var scope = _app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        return await db.Fournisseurs.AsNoTracking().SingleOrDefaultAsync(f => f.Nom == nom);
    }

    [Theory]
    [InlineData("1234567/A/M/000")]   // ancien exemple affiché dans le formulaire : 2 lettres seulement
    [InlineData("222/B")]
    public async Task S18e_la_creation_d_un_fournisseur_refuse_un_matricule_mal_forme(string matricule)
    {
        var c = await ConnecteAsync("admin@test.tn", Roles.Admin);

        var r = await EnvoyerAsync(c, "/Fournisseurs/Create", new() { ["Input.Nom"] = "Fournisseur Mal Formé", ["Input.MatriculeFiscale"] = matricule, ["Input.EstActif"] = "true" });

        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        Assert.Contains(System.Net.WebUtility.HtmlEncode(MatriculeFiscal.MessageFormatInvalide), await r.Content.ReadAsStringAsync());
        Assert.Null(await FournisseurAsync("Fournisseur Mal Formé"));
    }

    [Fact]
    public async Task S18e_la_creation_d_un_fournisseur_enregistre_un_matricule_correct_en_majuscules_et_accepte_l_absence_de_matricule()
    {
        var c = await ConnecteAsync("admin@test.tn", Roles.Admin);

        var r1 = await EnvoyerAsync(c, "/Fournisseurs/Create", new() { ["Input.Nom"] = "Fournisseur Correct", ["Input.MatriculeFiscale"] = " 1234567a/b/m/000 ", ["Input.EstActif"] = "true" });
        var r2 = await EnvoyerAsync(c, "/Fournisseurs/Create", new() { ["Input.Nom"] = "Fournisseur Sans Matricule", ["Input.MatriculeFiscale"] = "", ["Input.EstActif"] = "true" });

        Assert.Equal((HttpStatusCode.Redirect, HttpStatusCode.Redirect), (r1.StatusCode, r2.StatusCode));
        Assert.Equal("1234567A/B/M/000", (await FournisseurAsync("Fournisseur Correct"))!.MatriculeFiscale);
        Assert.Null((await FournisseurAsync("Fournisseur Sans Matricule"))!.MatriculeFiscale);
    }

    [Fact]
    public async Task S18e_la_modification_d_un_fournisseur_controle_le_format_et_enregistre_en_majuscules()
    {
        var c = await ConnecteAsync("admin@test.tn", Roles.Admin);
        int id;
        using (var scope = _app.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var f = new Fournisseur { Nom = "Fournisseur À Modifier" };
            db.Fournisseurs.Add(f);
            await db.SaveChangesAsync();
            id = f.Id;
        }
        Dictionary<string, string> Champs(string mf) => new()
        {
            ["Fournisseur.Id"] = id.ToString(), ["Fournisseur.Nom"] = "Fournisseur À Modifier",
            ["Fournisseur.MatriculeFiscale"] = mf, ["Fournisseur.EstActif"] = "true"
        };

        var refus = await EnvoyerAsync(c, $"/Fournisseurs/Edit/{id}", Champs("1234567/A/M/000"));
        Assert.Equal(HttpStatusCode.OK, refus.StatusCode);
        Assert.Contains(System.Net.WebUtility.HtmlEncode(MatriculeFiscal.MessageFormatInvalide), await refus.Content.ReadAsStringAsync());
        Assert.Null((await FournisseurAsync("Fournisseur À Modifier"))!.MatriculeFiscale);

        var ok = await EnvoyerAsync(c, $"/Fournisseurs/Edit/{id}", Champs(" 7654321b/a/p/000 "));
        Assert.Equal(HttpStatusCode.Redirect, ok.StatusCode);
        Assert.Equal("7654321B/A/P/000", (await FournisseurAsync("Fournisseur À Modifier"))!.MatriculeFiscale);
    }
}
