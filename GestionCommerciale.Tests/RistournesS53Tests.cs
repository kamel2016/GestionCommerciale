using GestionCommerciale.Enums;
using GestionCommerciale.Models;
using GestionCommerciale.Services;

namespace GestionCommerciale.Tests;

/// <summary>S53 : ristourne de fin d'année par paliers de chiffre d'affaires HT net des avoirs.</summary>
public class RistournesS53Tests : ArticleTestBase
{
    private static readonly int An = DateTime.Today.Year - 1;

    private async Task<(int Gros, int Petit)> DonneesAsync()
    {
        var gros = new Client { Code = "C-GROS", Nom = "Gros client" };
        var petit = new Client { Code = "C-PETIT", Nom = "Petit client" };
        Db.AddRange(gros, petit);
        Db.PaliersRistourne.AddRange(new PalierRistourne { Seuil = 50_000m, Pourcent = 1m }, new PalierRistourne { Seuil = 100_000m, Pourcent = 2m });
        await Db.SaveChangesAsync();
        Db.Factures.AddRange(
            new Facture { Numero = "F1", ClientId = gros.Id, Statut = StatutFacture.Validee, Date = new DateTime(An, 3, 1), TotalHt = 90_000m },
            new Facture { Numero = "F2", ClientId = gros.Id, Statut = StatutFacture.Validee, Date = new DateTime(An, 12, 31), TotalHt = 20_000m },
            new Facture { Numero = "F3", ClientId = gros.Id, Statut = StatutFacture.Annulee, Date = new DateTime(An, 6, 1), TotalHt = 500_000m },
            new Facture { Numero = "F4", ClientId = gros.Id, Statut = StatutFacture.Validee, Date = new DateTime(An + 1, 1, 1), TotalHt = 500_000m },
            new Facture { Numero = "F5", ClientId = petit.Id, Statut = StatutFacture.Validee, Date = new DateTime(An, 5, 1), TotalHt = 49_000m });
        await Db.SaveChangesAsync();
        var f1 = Db.Factures.Single(f => f.Numero == "F1");
        Db.Avoirs.Add(new Avoir { Numero = "AV1", FactureId = f1.Id, ClientId = gros.Id, Statut = StatutAvoir.Valide, Date = new DateTime(An, 4, 1), TotalHt = 5_000m });
        await Db.SaveChangesAsync();
        return (gros.Id, petit.Id);
    }

    [Fact]
    public async Task Palier_atteint_sur_le_ca_net_de_l_annee()
    {
        var d = await DonneesAsync();
        var lignes = await new RistourneService(Db).ListerAsync(An);
        var gros = lignes.Single(l => l.ClientId == d.Gros);
        Assert.Equal(105_000m, gros.ChiffreAffairesHt);                 // 90 000 + 20 000 − 5 000, sans l'annulée ni l'année suivante
        Assert.Equal(2m, gros.Pourcent);
        Assert.Equal(2_100m, gros.MontantHt);
        Assert.Null(gros.ProchainSeuil);
        var petit = lignes.Single(l => l.ClientId == d.Petit);
        Assert.Equal(0m, petit.MontantHt);
        Assert.Equal(1_000m, petit.Manque);                             // encore 1 000 DT pour 1 %
        Assert.Equal(1m, petit.ProchainPourcent);
        Assert.Equal(d.Gros, lignes[0].ClientId);
    }

    [Fact]
    public async Task Accorder_fige_le_montant_une_seule_fois()
    {
        var d = await DonneesAsync();
        var s = new RistourneService(Db);
        var (r, erreur) = await s.AccorderAsync(d.Gros, An, VersementRistourne.Cheque, " fin d'année ", "admin");
        Assert.Null(erreur);
        Assert.Equal(2_100m, r!.MontantHt);
        Assert.Equal("fin d'année", r.Note);
        Assert.Equal("La ristourne de cette année est déjà enregistrée pour ce client.", (await s.AccorderAsync(d.Gros, An, VersementRistourne.Avoir, null, "admin")).Erreur);
        Assert.Equal("Ce client n'a atteint aucun palier de ristourne pour cette année.", (await s.AccorderAsync(d.Petit, An, VersementRistourne.Avoir, null, "admin")).Erreur);
        Assert.Equal("L'année n'est pas encore commencée.", (await s.AccorderAsync(d.Gros, DateTime.Today.Year + 1, VersementRistourne.Avoir, null, "admin")).Erreur);
        var ligne = (await s.ListerAsync(An)).Single(l => l.ClientId == d.Gros);
        Assert.NotNull(ligne.Accordee);
    }
}
