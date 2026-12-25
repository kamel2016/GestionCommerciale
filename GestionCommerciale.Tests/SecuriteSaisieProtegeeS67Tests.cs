using GestionCommerciale.Securite;

namespace GestionCommerciale.Tests;

/// <summary>
/// S67 : les formulaires de saisie sont marqués pour l'enregistrement automatique (création) ou l'avertissement avant
/// de quitter (modification), et le script est chargé. Le comportement du navigateur est vérifié à la main (Playwright).
/// </summary>
public sealed partial class SecuriteTests
{
    [Theory]
    [InlineData("/Factures/CreateDirecte", "data-brouillon=\"facture-directe\"")]
    [InlineData("/Devis/Create", "data-brouillon=\"devis\"")]
    [InlineData("/Commande_Client/Create", "data-brouillon=\"commande\"")]
    [InlineData("/Commande_Fournisseur/Create", "data-brouillon=\"commande-fournisseur\"")]
    [InlineData("/Clients/Create", "data-brouillon=\"client\"")]
    public async Task S67_formulaires_de_creation_proteges(string page, string marque)
    {
        var admin = await ConnecteAsync("admin-s67@test.tn", Roles.Admin);
        var html = await admin.GetStringAsync(page);
        Assert.Contains(marque, html);
        Assert.Contains("/js/brouillon.js", html);
        Assert.Contains("data-utilisateur=\"admin-s67@test.tn\"", html);
    }
}
