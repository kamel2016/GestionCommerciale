using GestionCommerciale.Enums;
using GestionCommerciale.Models;
using GestionCommerciale.Pages.Factures;
using GestionCommerciale.Services;

namespace GestionCommerciale.Tests;

/// <summary>S11 : la page d'échéancier charge les factures à encaisser, filtrables par client, et propose la liste des clients.</summary>
public class EcheancierPageTests : ArticleTestBase
{
    [Fact]
    public async Task La_page_charge_les_factures_a_encaisser_et_la_liste_des_clients()
    {
        var a = new Client { Code = "CLI-EA", Nom = "Client A" };
        var b = new Client { Code = "CLI-EB", Nom = "Client B" };
        Db.Clients.AddRange(a, b);
        await Db.SaveChangesAsync();
        Db.Factures.AddRange(
            new Facture { ClientId = a.Id, Statut = StatutFacture.Validee, Numero = "FAC-1", RegleCalcul = 2, TotalTtc = 50m, DateEcheance = DateTime.Today.AddDays(-3) },
            new Facture { ClientId = b.Id, Statut = StatutFacture.Validee, Numero = "FAC-2", RegleCalcul = 2, TotalTtc = 20m, DateEcheance = DateTime.Today.AddDays(4) });
        await Db.SaveChangesAsync();
        Db.ChangeTracker.Clear();

        var page = new EcheancierModel(Db, new EcheancierService(Db));
        await page.OnGetAsync();
        Assert.Equal(new[] { "FAC-1", "FAC-2" }, page.Resultat.Lignes.Select(l => l.Numero));
        Assert.Equal(2, page.Clients.Count);

        var filtree = new EcheancierModel(Db, new EcheancierService(Db)) { ClientId = b.Id };
        await filtree.OnGetAsync();
        Assert.Equal(new[] { "FAC-2" }, filtree.Resultat.Lignes.Select(l => l.Numero));
    }
}
