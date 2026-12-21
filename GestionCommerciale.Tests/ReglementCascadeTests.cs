using GestionCommerciale.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;

namespace GestionCommerciale.Tests;

/// <summary>
/// S11 : supprimer une facture ne doit JAMAIS effacer ses règlements en silence (trace financière). La clé étrangère Règlement vers Facture
/// est donc « restreinte » : la suppression d'une facture qui a des règlements est refusée.
/// </summary>
public class ReglementCascadeTests : ArticleTestBase
{
    [Fact]
    public void La_cle_etrangere_reglement_vers_facture_n_est_plus_en_cascade()
    {
        var fk = Db.Model.FindEntityType(typeof(Reglement))!.GetForeignKeys().Single(k => k.PrincipalEntityType.ClrType == typeof(Facture));

        Assert.Equal(DeleteBehavior.Restrict, fk.DeleteBehavior);
    }

    [Fact]
    public async Task Supprimer_une_facture_qui_a_des_reglements_est_refuse_et_rien_n_est_perdu()
    {
        var client = new Client { Code = "CLI-CAS", Nom = "Client cascade" };
        Db.Clients.Add(client);
        await Db.SaveChangesAsync();
        var facture = new Facture { ClientId = client.Id, RegleCalcul = 2, TotalTtc = 10m };
        Db.Factures.Add(facture);
        await Db.SaveChangesAsync();
        Db.Reglements.Add(new Reglement { FactureId = facture.Id, Montant = 10m });
        await Db.SaveChangesAsync();
        Db.ChangeTracker.Clear();

        Db.Factures.Remove(await Db.Factures.SingleAsync());
        await Assert.ThrowsAnyAsync<Exception>(() => Db.SaveChangesAsync());

        using var lecture = AutreSession();
        Assert.Equal((1, 1), (await lecture.Factures.CountAsync(), await lecture.Reglements.CountAsync()));
    }
}
