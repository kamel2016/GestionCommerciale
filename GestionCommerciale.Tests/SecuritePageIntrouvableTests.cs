using System.Net;

namespace GestionCommerciale.Tests;

public sealed partial class SecuriteTests
{
    [Fact]
    public async Task S24_une_adresse_inexistante_affiche_page_introuvable_en_francais_avec_le_code_404()
    {
        var client = await ConnecteAsync("introuvable@test.tn", GestionCommerciale.Securite.Roles.Admin);
        var reponse = await client.GetAsync("/Stock/Mouvements"); // page qui exige un article : 404 sans lui
        Assert.Equal(HttpStatusCode.NotFound, reponse.StatusCode);
        var html = WebUtility.HtmlDecode(await reponse.Content.ReadAsStringAsync());
        Assert.Contains("Page introuvable", html);
        Assert.Contains("Déconnexion", html); // dans la mise en page de l'application, pas une page blanche

        var absente = await client.GetAsync("/Factures/Details/999999");
        Assert.Equal(HttpStatusCode.NotFound, absente.StatusCode);
        Assert.Contains("Page introuvable", WebUtility.HtmlDecode(await absente.Content.ReadAsStringAsync()));
    }
}
