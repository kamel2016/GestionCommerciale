using GestionCommerciale.Enums;
using GestionCommerciale.Models;
using GestionCommerciale.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;

namespace GestionCommerciale.Tests;

/// <summary>S37 sur un VRAI PostgreSQL : dépôt principal créé par la migration, transfert, unicité (article, dépôt).</summary>
[Trait("Category", "Postgres")]
public class PostgresDepotsS37Tests : IClassFixture<BasePostgresJetableFixture>
{
    private readonly BasePostgresJetableFixture _base;
    public PostgresDepotsS37Tests(BasePostgresJetableFixture baseJetable) => _base = baseJetable;

    [PostgresFact]
    public async Task Transfert_entre_depots_sur_PostgreSQL()
    {
        _base.AssurerBase();
        var suffixe = Guid.NewGuid().ToString("N")[..6].ToUpperInvariant();
        int article, depot, principal;
        using (var db = _base.NouveauContexte())
        {
            principal = (await db.Depots.SingleAsync(d => d.EstPrincipal)).Id;
            Assert.Equal(1, principal);   // créé par la migration S37
            var a = new Article { Reference = "PD37-" + suffixe, Libelle = "Article dépôt", Quantite = 9, PrixAchatHT = 1m, TauxTVA = 19m, EstActif = true };
            db.Articles.Add(a);
            await db.SaveChangesAsync();
            article = a.ID;
            var service = new DepotService(db, new NumerotationService(db), new Securite.Journal(db, new HttpContextAccessor()));
            Assert.Null(await service.EnregistrerAsync(null, "P" + suffixe, "Dépôt " + suffixe, null, true));
            depot = (await db.Depots.SingleAsync(d => d.Code == "P" + suffixe)).Id;
            Assert.True(depot >= 100);    // séquence décalée : pas de conflit avec le dépôt principal
            var (t, e) = await service.TransfererAsync(principal, depot, new[] { new LigneTransfertSaisie(article, 4) }, null, "pg");
            Assert.Null(e);
        }
        using (var db = _base.NouveauContexte())
        {
            var lignes = await db.StocksDepot.AsNoTracking().Where(s => s.ArticleId == article).ToDictionaryAsync(s => s.DepotId, s => s.Quantite);
            Assert.Equal(5, lignes[principal]);
            Assert.Equal(4, lignes[depot]);
            db.StocksDepot.Add(new StockDepot { ArticleId = article, DepotId = depot, Quantite = 1 });
            await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => db.SaveChangesAsync());   // unicité (article, dépôt), rendue comme un conflit
        }
    }
}
