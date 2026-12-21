using GestionCommerciale.Enums;
using GestionCommerciale.Models;
using GestionCommerciale.Models.Enums;
using GestionCommerciale.Services;

namespace GestionCommerciale.Tests;

/// <summary>
/// S11 : échéancier. Une facture figure à l'échéancier si elle est VALIDÉE et qu'il lui reste quelque chose à payer (TTC - encaissé - retenue
/// reçue). En retard = échéance strictement avant aujourd'hui (le jour même n'est pas en retard). Les montants viennent du même calcul que
/// la page des règlements.
/// </summary>
public class EcheancierTests : ArticleTestBase
{
    private static readonly DateTime Aujourdhui = new(2026, 12, 16);

    private async Task<Client> ClientAsync(string nom)
    {
        var c = new Client { Code = "CLI-" + Guid.NewGuid().ToString("N")[..8], Nom = nom };
        Db.Clients.Add(c);
        await Db.SaveChangesAsync();
        return c;
    }

    private async Task<Facture> FactureAsync(Client client, decimal ttc, DateTime? echeance, StatutFacture statut = StatutFacture.Validee,
        decimal regle = 0m, decimal retenue = 0m)
    {
        var f = new Facture
        {
            ClientId = client.Id, Statut = statut, RegleCalcul = 2, TotalHt = ttc, TotalTtc = ttc, NetAPayer = ttc, DateEcheance = echeance,
            MontantRegle = regle, RetenueRecue = retenue, Numero = statut == StatutFacture.Brouillon ? null : "FAC-" + Guid.NewGuid().ToString("N")[..6]
        };
        Db.Factures.Add(f);
        await Db.SaveChangesAsync();
        return f;
    }

    private async Task<EcheancierResultat> ListerAsync(int? clientId = null)
    {
        Db.ChangeTracker.Clear();
        return await new EcheancierService(Db).ListerAsync(Aujourdhui, clientId);
    }

    [Theory]
    [InlineData(0, TrancheRetard.NonEchue)]      // échéance aujourd'hui : pas encore en retard
    [InlineData(-5, TrancheRetard.NonEchue)]     // échéance dans 5 jours
    [InlineData(1, TrancheRetard.De1A30)]
    [InlineData(30, TrancheRetard.De1A30)]
    [InlineData(31, TrancheRetard.De31A60)]
    [InlineData(60, TrancheRetard.De31A60)]
    [InlineData(61, TrancheRetard.De61A90)]
    [InlineData(90, TrancheRetard.De61A90)]
    [InlineData(91, TrancheRetard.PlusDe90)]
    public void La_tranche_depend_des_jours_de_retard(int jours, TrancheRetard attendue)
        => Assert.Equal(attendue, EcheancierService.Tranche(jours));

    [Fact]
    public async Task Seules_les_factures_validees_avec_un_reste_a_payer_figurent_a_l_echeancier()
    {
        var c = await ClientAsync("Client A");
        var due = await FactureAsync(c, 100m, Aujourdhui.AddDays(-10));
        await FactureAsync(c, 100m, Aujourdhui.AddDays(-10), StatutFacture.Brouillon);
        await FactureAsync(c, 100m, Aujourdhui.AddDays(-10), StatutFacture.Annulee);
        await FactureAsync(c, 100m, Aujourdhui.AddDays(-10), regle: 90m, retenue: 10m);      // soldée par encaissé + retenue

        var r = await ListerAsync();

        Assert.Equal(new[] { due.Id }, r.Lignes.Select(l => l.FactureId));
    }

    [Fact]
    public async Task Le_reste_a_payer_tient_compte_de_l_encaisse_et_de_la_retenue_recue()
    {
        var c = await ClientAsync("Client B");
        await FactureAsync(c, 110m, Aujourdhui.AddDays(-3), regle: 50m, retenue: 10m);

        var l = Assert.Single((await ListerAsync()).Lignes);

        Assert.Equal((110m, 50m, 10m, 50m, 3), (l.TotalTtc, l.Regle, l.RetenueRecue, l.Reste, l.JoursRetard));
        Assert.Equal(TrancheRetard.De1A30, l.Tranche);
    }

    [Fact]
    public async Task Une_facture_sans_echeance_est_non_echue_et_le_tri_met_les_plus_en_retard_d_abord()
    {
        var c = await ClientAsync("Client C");
        var sans = await FactureAsync(c, 10m, null);
        var avenir = await FactureAsync(c, 10m, Aujourdhui.AddDays(7));
        var retard = await FactureAsync(c, 10m, Aujourdhui.AddDays(-45));
        var recent = await FactureAsync(c, 10m, Aujourdhui.AddDays(-2));

        var r = await ListerAsync();

        Assert.Equal(new[] { retard.Id, recent.Id, avenir.Id, sans.Id }, r.Lignes.Select(l => l.FactureId));
        Assert.Equal(0, r.Lignes.Single(l => l.FactureId == sans.Id).JoursRetard);
        Assert.Equal(TrancheRetard.NonEchue, r.Lignes.Single(l => l.FactureId == sans.Id).Tranche);
    }

    [Fact]
    public async Task Les_totaux_par_tranche_et_le_total_en_retard_sont_justes()
    {
        var c = await ClientAsync("Client D");
        await FactureAsync(c, 100m, Aujourdhui.AddDays(5));                    // non échue
        await FactureAsync(c, 40m, Aujourdhui.AddDays(-10));                   // 1-30
        await FactureAsync(c, 60m, Aujourdhui.AddDays(-20), regle: 10m);       // 1-30 : reste 50
        await FactureAsync(c, 70m, Aujourdhui.AddDays(-100));                  // > 90

        var r = await ListerAsync();

        Assert.Equal(100m, r.TotalParTranche[TrancheRetard.NonEchue]);
        Assert.Equal(90m, r.TotalParTranche[TrancheRetard.De1A30]);
        Assert.Equal(0m, r.TotalParTranche[TrancheRetard.De31A60]);
        Assert.Equal(70m, r.TotalParTranche[TrancheRetard.PlusDe90]);
        Assert.Equal(160m, r.TotalEnRetard);
        Assert.Equal(260m, r.TotalReste);
    }

    [Fact]
    public async Task Le_filtre_par_client_ne_garde_que_ses_factures()
    {
        var a = await ClientAsync("Client E");
        var b = await ClientAsync("Client F");
        var fa = await FactureAsync(a, 10m, Aujourdhui.AddDays(-1));
        await FactureAsync(b, 10m, Aujourdhui.AddDays(-1));

        var r = await ListerAsync(a.Id);

        Assert.Equal(new[] { fa.Id }, r.Lignes.Select(l => l.FactureId));
        Assert.Equal("Client E", r.Lignes[0].ClientNom);
    }
}
