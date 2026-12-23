using GestionCommerciale.Models;
using GestionCommerciale.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;

namespace GestionCommerciale.Tests;

/// <summary>S30 sur un VRAI PostgreSQL : validation d'inventaire (transaction, numérotation INV, jeton de concurrence des articles).</summary>
[Trait("Category", "Postgres")]
public class PostgresInventaireTests : IClassFixture<BasePostgresJetableFixture>
{
    private readonly BasePostgresJetableFixture _base;
    public PostgresInventaireTests(BasePostgresJetableFixture baseJetable) => _base = baseJetable;

    [PostgresFact]
    public async Task Un_inventaire_ajuste_le_stock_sur_PostgreSQL()
    {
        _base.AssurerBase();
        int a1, a2;
        using (var db = _base.NouveauContexte())
        {
            var x = new Article { Reference = "IPG-" + Guid.NewGuid().ToString("N")[..8], Libelle = "Article 1", Quantite = 10, PrixVenteHT = 5m, PrixAchatHT = 3m, TauxTVA = 19m };
            var y = new Article { Reference = "IPG-" + Guid.NewGuid().ToString("N")[..8], Libelle = "Article 2", Quantite = 5, PrixVenteHT = 5m, PrixAchatHT = 3m, TauxTVA = 19m };
            db.AddRange(x, y);
            await db.SaveChangesAsync();
            a1 = x.ID; a2 = y.ID;
        }

        string? numero;
        using (var db = _base.NouveauContexte())
        {
            var service = new InventaireService(db, new StockService(db), new NumerotationService(db), new Securite.Journal(db, new HttpContextAccessor()));
            var r = await service.ValiderAsync(new[] { new Comptage(a1, 10, 13), new Comptage(a2, 5, 0) }, null, DateTime.Today);
            Assert.True(r.Succes, r.Erreur);
            numero = r.Numero;
            Assert.Matches(@"^INV-\d{4}-\d{5}$", numero);
        }

        using (var db = _base.NouveauContexte())
        {
            Assert.Equal(13, (await db.Articles.SingleAsync(a => a.ID == a1)).Quantite);
            Assert.Equal(0, (await db.Articles.SingleAsync(a => a.ID == a2)).Quantite);
            Assert.Equal(2, await db.MouvementsStock.CountAsync(m => m.Reference == numero));
        }
    }
}
