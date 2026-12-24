using System.Net;
using GestionCommerciale.Securite;
using GestionCommerciale.Services;

namespace GestionCommerciale.Tests;

/// <summary>S57 : aide intégrée, sujet de la page en cours, aide traduite des espaces mobiles.</summary>
public sealed partial class SecuriteTests
{
    [Theory]
    [InlineData("/factures/reglements", "/Aide#encaissements")]
    [InlineData("/factures/index", "/Aide#ventes")]
    [InlineData("/stock/reapprovisionnement", "/Aide#achats")]
    [InlineData("/stock/inventaire", "/Aide#stock")]
    [InlineData("/parametres/demarrage", "/Aide#demarrage")]
    [InlineData("/index", "/Aide#accueil")]
    [InlineData("/terrain/client", "/Terrain/Aide")]
    [InlineData("/chauffeur/index", "/Chauffeur/Aide")]
    [InlineData("/inconnue", "/Aide")]
    public void S57_le_bouton_aide_ouvre_le_sujet_de_la_page(string page, string attendu)
        => Assert.Equal(attendu, AideService.Lien(page));

    [Fact]
    public void S57_chaque_sujet_a_un_identifiant_unique()
        => Assert.Equal(AideService.Sujets.Count, AideService.Sujets.Select(s => s.Id).Distinct().Count());

    [Fact]
    public async Task S57_aide_interne_et_aide_des_espaces()
    {
        var vente = await ConnecteAsync("vente-s57@test.tn", Roles.Vente);
        var aide = WebUtility.HtmlDecode(await vente.GetStringAsync("/Aide"));
        Assert.Contains("id=\"encaissements\"", aide);
        Assert.Contains("data-aide=\"/Aide#ventes\"", WebUtility.HtmlDecode(await vente.GetStringAsync("/Factures")));

        var livreur = await ConnecteAsync("livreur-s57@test.tn", Roles.Livreur);
        Assert.Contains("AccesRefuse", (await livreur.GetAsync("/Aide")).Headers.Location!.ToString());
        Assert.Contains("Pour chaque arrêt", WebUtility.HtmlDecode(await livreur.GetStringAsync("/Chauffeur/Aide")));
        await livreur.GetAsync("/langue/ar?retour=%2F");
        var arabe = WebUtility.HtmlDecode(await livreur.GetStringAsync("/Chauffeur/Aide"));
        Assert.Contains("dir=\"rtl\"", arabe);
        Assert.Contains("سجّل المبلغ المقبوض", arabe);
        Assert.Contains("href=\"/Chauffeur/Aide\"", arabe);   // lien « Aide » du menu du livreur
    }
}
