using GestionCommerciale.Models;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace GestionCommerciale.Tests;

/// <summary>S18c : contrôle du format du matricule fiscal tunisien saisi dans les Paramètres.
/// Structure décidée par l'utilisateur (2026-12-21) : 7 chiffres, 3 lettres, 3 chiffres ;
/// barres « / » ou espaces facultatifs entre les blocs ; aucune liste de lettres imposée ; pas de calcul de clé.</summary>
public class MatriculeFiscalFormatTests : ArticleTestBase
{
    private GestionCommerciale.Pages.Parametres.IndexModel PageParametres(string matricule) => new(Db, null!)
    {
        Parametres = new ParametresSociete { RaisonSociale = "Société Essai SARL", MatriculeFiscale = matricule, Adresse = "5 rue de la Liberté, Tunis" }
    };

    [Theory]
    [InlineData("1234567/A/B/M/000")]
    [InlineData("1234567ABM000")]
    [InlineData("1234567A/B/M/000")]
    [InlineData("1234567 A B M 000")]
    [InlineData("1234567/a/b/m/001")]
    [InlineData("  1234567ABM000  ")]
    public void Formats_acceptes(string matricule) => Assert.True(MatriculeFiscal.EstValide(matricule));

    [Theory]
    [InlineData("MF-TEST")]
    [InlineData("123456/A/B/M/000")]      // 6 chiffres
    [InlineData("12345678/A/B/M/000")]    // 8 chiffres
    [InlineData("1234567/A/B/000")]       // 2 lettres
    [InlineData("1234567/A/B/M/C/000")]   // 4 lettres
    [InlineData("1234567/A/B/M/00")]      // 2 chiffres d'établissement
    [InlineData("1234567/A/1/M/000")]     // chiffre à la place d'une lettre
    [InlineData("1234567-A-B-M-000")]     // tirets non prévus
    [InlineData("1234567//A/B/M/000")]    // séparateur doublé
    [InlineData("1234567/É/B/M/000")]     // lettre accentuée
    public void Formats_refuses(string matricule) => Assert.False(MatriculeFiscal.EstValide(matricule));

    [Fact]
    public async Task La_page_refuse_un_matricule_mal_forme()
    {
        var page = PageParametres("MF-TEST");

        var resultat = await page.OnPostAsync();

        Assert.IsType<PageResult>(resultat);
        Assert.Equal(MatriculeFiscal.MessageFormatInvalide,
            Assert.Single(page.ModelState["Parametres.MatriculeFiscale"]!.Errors).ErrorMessage);
        Assert.Equal(0, await Db.ParametresSociete.CountAsync());
    }

    [Fact]
    public async Task La_page_enregistre_le_matricule_en_majuscules_sans_espaces_autour()
    {
        var page = PageParametres("  1234567/a/b/m/000 ");

        await page.OnPostAsync();

        var p = await Db.ParametresSociete.AsNoTracking().SingleAsync();
        Assert.Equal("1234567/A/B/M/000", p.MatriculeFiscale);
    }
}
