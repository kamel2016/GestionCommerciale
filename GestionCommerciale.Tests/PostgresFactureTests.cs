using GestionCommerciale.Enums;
using GestionCommerciale.Models;
using GestionCommerciale.Services;
using Microsoft.EntityFrameworkCore;
using Xunit.Abstractions;

namespace GestionCommerciale.Tests;

/// <summary>
/// S10 sur un VRAI PostgreSQL (base jetable créée par Migrate(), supprimée ensuite), seulement avec GC_TESTS_POSTGRES=1. Porté des
/// tests SQL Server (lot 6). Prouve ce que SQLite ne peut pas prouver : colonnes de montants à 3 décimales relues sans troncature,
/// et l'index unique filtré IX_Factures_BonLivraisonId (une seule facture non annulée par BL).
/// S10d (reprise des factures existantes par la migration S10Facturation de SQL Server) n'a plus d'objet : historique archivé.
/// </summary>
[Trait("Category", "Postgres")]
public class PostgresFactureTests : IClassFixture<BasePostgresJetableFixture>
{
    private readonly BasePostgresJetableFixture _base;
    private readonly ITestOutputHelper _sortie;

    public PostgresFactureTests(BasePostgresJetableFixture baseJetable, ITestOutputHelper sortie) { _base = baseJetable; _sortie = sortie; }

    /// <summary>Paramètres neutres (FODEC 1 %, TVA hors FODEC, timbre 1,000) + un article, une commande et un BL validé lié (3 x 0,335 à 20 %).</summary>
    private async Task<int> PreparerBlAsync(bool articleFodec = false)
    {
        using var db = _base.NouveauContexte();
        var p = await db.ParametresSociete.FirstOrDefaultAsync();
        if (p == null) { p = new ParametresSociete { RaisonSociale = "Société test", MatriculeFiscale = "MF-TEST", Adresse = "Adresse de test" }; db.ParametresSociete.Add(p); }
        p.TauxFodec = 1m; p.BaseTvaInclutFodec = false; p.TimbreFiscal = 1.000m; p.RetenueActive = false;
        var client = new Client { Code = "CLI-" + Guid.NewGuid().ToString("N")[..8], Nom = "Client SQL" };
        var article = new Article { Reference = "S10-" + Guid.NewGuid().ToString("N")[..8], Libelle = "Decimal", Quantite = 10, PrixVenteHT = 9.999m, TauxTVA = 7m, Fodec = articleFodec };
        db.Clients.Add(client);
        db.Articles.Add(article);
        await db.SaveChangesAsync();
        var commande = new CommandeClient { NumeroCommande = "CC-S10-" + Guid.NewGuid().ToString("N")[..5], ClientId = client.Id, Statut = StatutCommande.Confirmee };
        commande.LignesCommande.Add(new LigneCommandeClient { ArticleId = article.ID, Quantite = 3, PrixUnitaire = 0.335m, TauxTVA = 20m });
        commande.RecalculerTotaux();
        db.CommandesClient.Add(commande);
        await db.SaveChangesAsync();
        var bl = new BonLivraison { Numero = "BL-S10-" + Guid.NewGuid().ToString("N")[..5], ClientId = client.Id, CommandeClientId = commande.Id, Statut = StatutBonLivraison.Valide };
        bl.Lignes.Add(new LigneBonLivraison { ArticleId = article.ID, Quantite = 3, PrixUnitaire = 0.335m, LigneCommandeClientId = commande.LignesCommande.Single().Id });
        db.BonsLivraison.Add(bl);
        await db.SaveChangesAsync();
        return bl.ID;
    }

    [PostgresFact]
    public async Task S10a_les_montants_de_facture_a_3_decimales_sont_relus_sans_troncature()
    {
        _base.AssurerBase();
        var blId = await PreparerBlAsync(articleFodec: true);

        int factureId;
        using (var db = _base.NouveauContexte())
            factureId = (await new FactureService(db, null!).CreerDepuisBonLivraisonAsync(blId)).Id;

        using (var db = _base.NouveauContexte())
        {
            var f = await db.Factures.AsNoTracking().Include(x => x.Lignes).SingleAsync(x => x.Id == factureId);
            _sortie.WriteLine($"[S10a] relu : HT {f.TotalHt} ; FODEC {f.MontantFodec} ; TVA {f.TotalTva} ; TTC {f.TotalTtc} ; ligne {f.Lignes.Single().PrixUnitaireHt} / {f.Lignes.Single().TotalHt} ; règle {f.RegleCalcul}");
            // à la main : ligne 3 x 0,335 = 1,005 ; FODEC 1 % de 1,005 = 0,01005 -> 0,010 ; TVA 20 % de 1,005 = 0,201 ; TTC = 1,005 + 0,010 + 0,201 + timbre 1,000 = 2,216
            Assert.Equal(1.005m, f.TotalHt);                                // avant S10 : relu 1,01
            Assert.Equal(0.010m, f.MontantFodec);
            Assert.Equal(0.201m, f.TotalTva);                               // avant S10 : relu 0,20
            Assert.Equal(1.000m, f.TimbreFiscal);
            Assert.Equal(2.216m, f.TotalTtc);
            Assert.Equal(0.335m, f.Lignes.Single().PrixUnitaireHt);
            Assert.Equal(1.005m, f.Lignes.Single().TotalHt);
            Assert.True(f.Lignes.Single().SoumiseFodec);
            Assert.Equal(2, f.RegleCalcul);
        }
    }

    [PostgresFact]
    public async Task S10b_l_index_unique_refuse_la_seconde_facture_non_annulee_d_un_meme_bl_avec_le_vrai_numero_d_erreur()
    {
        _base.AssurerBase();
        var blId = await PreparerBlAsync();

        // La session B contrôle puis, JUSTE AVANT son enregistrement, la session A crée la facture du même BL.
        var interception = new ActionAvantEnregistrement();
        using var sessionB = _base.NouveauContexte(interception);
        interception.Action = async () =>
        {
            using var sessionA = _base.NouveauContexte();
            await new FactureService(sessionA, null!).CreerDepuisBonLivraisonAsync(blId);
        };

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(() => new FactureService(sessionB, null!).CreerDepuisBonLivraisonAsync(blId));

        var sql = BasePostgresJetableFixture.ExtrairePostgresException(exception.InnerException!);
        _sortie.WriteLine($"[S10b] message : {exception.Message} ; SqlState {sql?.SqlState} : {sql?.ConstraintName}");
        Assert.Contains("déjà facturé", exception.Message);
        Assert.NotNull(sql);
        Assert.Equal(Npgsql.PostgresErrorCodes.UniqueViolation, sql!.SqlState);
        Assert.Equal("IX_Factures_BonLivraisonId", sql.ConstraintName);
        using var lecture = _base.NouveauContexte();
        Assert.Equal(1, await lecture.Factures.CountAsync(f => f.BonLivraisonId == blId));
    }

    [PostgresFact]
    public async Task S10c_une_facture_annulee_ne_bloque_pas_une_nouvelle_facture_du_meme_bl()
    {
        _base.AssurerBase();
        var blId = await PreparerBlAsync();
        using (var db = _base.NouveauContexte())
        {
            var premiere = await new FactureService(db, null!).CreerDepuisBonLivraisonAsync(blId);
            Assert.True((await new FactureService(db, null!).AnnulerAsync(premiere.Id)).Item1);
        }

        using (var db = _base.NouveauContexte())
            await new FactureService(db, null!).CreerDepuisBonLivraisonAsync(blId);          // l'index filtré l'autorise

        using var lecture = _base.NouveauContexte();
        Assert.Equal(2, await lecture.Factures.CountAsync(f => f.BonLivraisonId == blId));
        Assert.Equal(1, await lecture.Factures.CountAsync(f => f.BonLivraisonId == blId && f.Statut != StatutFacture.Annulee));
    }
}
