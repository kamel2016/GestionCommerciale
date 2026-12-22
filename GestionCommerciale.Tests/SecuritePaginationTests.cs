using GestionCommerciale.Data;
using GestionCommerciale.Enums;
using GestionCommerciale.Models;
using GestionCommerciale.Securite;
using Microsoft.Extensions.DependencyInjection;

namespace GestionCommerciale.Tests;

/// <summary>S23 : les factures sont paginées (25 par page) et le filtre suit d'une page à l'autre.</summary>
public sealed partial class SecuriteTests
{
    [Fact]
    public async Task La_liste_des_factures_est_paginee_et_garde_le_filtre()
    {
        using (var scope = _app.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var client = new Client { Code = "PAG-1", Nom = "Client pagination" };
            db.Clients.Add(client); await db.SaveChangesAsync();
            for (var i = 1; i <= 30; i++)
                db.Factures.Add(new Facture { Numero = $"FAC-PAG-{i:00}", ClientId = client.Id, Statut = StatutFacture.Brouillon, Date = DateTime.Today.AddDays(-i) });
            await db.SaveChangesAsync();
        }
        var c = await ConnecteAsync("vente@test.tn", Roles.Vente);

        var page1 = await c.GetStringAsync("/Factures?Recherche=PAG");
        var page2 = await c.GetStringAsync("/Factures?Recherche=PAG&pageIndex=2");

        Assert.Contains("FAC-PAG-01", page1);
        Assert.Contains("FAC-PAG-25", page1);
        Assert.DoesNotContain("FAC-PAG-26", page1);
        Assert.Contains("FAC-PAG-26", page2);
        Assert.DoesNotContain("FAC-PAG-01<", page2);
        Assert.Contains("Recherche=PAG", page1);                  // les liens de page gardent le filtre
        Assert.Contains("Page 1 sur 2", page1);
        Assert.Contains("FAC-PAG-30", await c.GetStringAsync("/Factures?Recherche=PAG&pageIndex=99"));   // page hors limites : la dernière
    }
}
