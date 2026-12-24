using GestionCommerciale.Securite;

namespace GestionCommerciale.Tests;

/// <summary>S60 : raccourcis clavier réservés au personnel interne ; boutons « Ajouter une ligne » repérés pour Alt+L.</summary>
public sealed partial class SecuriteTests
{
    [Fact]
    public async Task S60_raccourcis_actifs_pour_le_personnel_et_boutons_de_ligne_reperes()
    {
        var vente = await ConnecteAsync("vente-s60@test.tn", Roles.Vente);
        Assert.Contains("data-raccourcis=\"oui\"", await vente.GetStringAsync("/"));
        foreach (var page in new[] { "/Devis/Create", "/Commande_Client/Create", "/Factures/CreateDirecte" })
            Assert.Contains("data-raccourci-ligne", await vente.GetStringAsync(page));
        Assert.Contains("<kbd>Alt</kbd> + <kbd>L</kbd>", await vente.GetStringAsync("/Aide"));

        var portail = await ConnecteAsync("client-s60@test.tn", Roles.Client);
        Assert.DoesNotContain("data-raccourcis=\"oui\"", await portail.GetStringAsync("/Portail"));
    }
}
