using GestionCommerciale.Enums;
using GestionCommerciale.Models;
using GestionCommerciale.Services;
using Microsoft.EntityFrameworkCore;

namespace GestionCommerciale.Tests;

/// <summary>S54 : objectifs mensuels : réalisé net des avoirs, attribution comme les commissions, projection, copie du mois précédent.</summary>
public class ObjectifsS54Tests : ArticleTestBase
{
    private ObjectifService Service() => new(Db, new PilotageService(Db));

    private async Task<(int Karim, int Sami)> DonneesAsync()
    {
        var karim = new Commercial { Nom = "Karim" };
        var sami = new Commercial { Nom = "Sami" };
        Db.AddRange(karim, sami);
        await Db.SaveChangesAsync();
        var client = new Client { Code = "C54", Nom = "Client 54", CommercialId = karim.Id };
        Db.Add(client);
        await Db.SaveChangesAsync();
        Db.Factures.AddRange(
            new Facture { Numero = "F54-1", ClientId = client.Id, Statut = StatutFacture.Validee, Date = new DateTime(2026, 4, 3), TotalHt = 3_000m },              // commercial du client
            new Facture { Numero = "F54-2", ClientId = client.Id, CommercialId = sami.Id, Statut = StatutFacture.Validee, Date = new DateTime(2026, 4, 9), TotalHt = 1_000m }, // figé sur Sami
            new Facture { Numero = "F54-3", ClientId = client.Id, Statut = StatutFacture.Validee, Date = new DateTime(2026, 5, 1), TotalHt = 9_999m });
        await Db.SaveChangesAsync();
        var f1 = await Db.Factures.SingleAsync(f => f.Numero == "F54-1");
        Db.Avoirs.Add(new Avoir { Numero = "AV54", FactureId = f1.Id, ClientId = client.Id, Statut = StatutAvoir.Valide, Date = new DateTime(2026, 4, 20), TotalHt = 500m });
        await Db.SaveChangesAsync();
        return (karim.Id, sami.Id);
    }

    [Fact]
    public async Task Realise_projection_et_pourcentage()
    {
        var d = await DonneesAsync();
        Assert.Null(await Service().EnregistrerAsync(2026, 4, new Dictionary<int, decimal?> { [d.Karim] = 5_000m, [d.Sami] = null }));
        var suivi = await Service().SuiviAsync(2026, 4, new DateTime(2026, 4, 10));
        var karim = suivi.Single(s => s.CommercialId == d.Karim);
        Assert.Equal(2_500m, karim.Realise);                            // 3 000 − 500
        Assert.Equal(50m, karim.Pourcent);
        Assert.Equal(7_500m, karim.Projection);                         // 2 500 ÷ 10 jours × 30
        Assert.True(karim.EnBonneVoie);
        var sami = suivi.Single(s => s.CommercialId == d.Sami);
        Assert.Equal(1_000m, sami.Realise);
        Assert.Null(sami.Objectif);
        Assert.Equal(2_500m, (await Service().SuiviAsync(2026, 4, new DateTime(2026, 6, 1))).Single(s => s.CommercialId == d.Karim).Projection);   // mois fini : réalisé
    }

    [Fact]
    public async Task Enregistrer_remplace_supprime_et_copier_reprend_le_mois_precedent()
    {
        var d = await DonneesAsync();
        var s = Service();
        await s.EnregistrerAsync(2026, 4, new Dictionary<int, decimal?> { [d.Karim] = 5_000m, [d.Sami] = 2_000m });
        await s.EnregistrerAsync(2026, 4, new Dictionary<int, decimal?> { [d.Karim] = 6_000m, [d.Sami] = 0m });
        Assert.Equal(6_000m, (await Db.ObjectifsCommerciaux.SingleAsync()).MontantHt);
        Assert.Equal("Les objectifs doivent être positifs.", await s.EnregistrerAsync(2026, 4, new Dictionary<int, decimal?> { [d.Karim] = -1m }));
        Assert.Equal("Commercial inconnu.", await s.EnregistrerAsync(2026, 4, new Dictionary<int, decimal?> { [999] = 1m }));
        Assert.Equal(1, await s.CopierMoisPrecedentAsync(2026, 5));
        Assert.Equal(0, await s.CopierMoisPrecedentAsync(2026, 5));
        Assert.Equal(6_000m, (await Db.ObjectifsCommerciaux.SingleAsync(o => o.Mois == 5)).MontantHt);
    }
}
