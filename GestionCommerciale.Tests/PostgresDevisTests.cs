using GestionCommerciale.Enums;
using GestionCommerciale.Models;
using GestionCommerciale.Services;
using Microsoft.EntityFrameworkCore;

namespace GestionCommerciale.Tests;

/// <summary>
/// S27 sur un VRAI PostgreSQL (seulement avec GC_TESTS_POSTGRES=1) : un devis de deux articles devient une commande, avec le vrai
/// service de numérotation et l'index « une ligne par article » de la commande (absent de la base SQLite des tests).
/// </summary>
[Trait("Category", "Postgres")]
public class PostgresDevisTests : IClassFixture<BasePostgresJetableFixture>
{
    private readonly BasePostgresJetableFixture _base;
    public PostgresDevisTests(BasePostgresJetableFixture baseJetable) => _base = baseJetable;

    [PostgresFact]
    public async Task Un_devis_accepte_devient_une_commande_sur_PostgreSQL()
    {
        _base.AssurerBase();
        int devisId;
        using (var db = _base.NouveauContexte())
        {
            var client = new Client { Code = "CLI-" + Guid.NewGuid().ToString("N")[..8], Nom = "Client devis PG", ModeFacturation = ModeFacturation.EnCompte };
            var a1 = new Article { Reference = "DPG-" + Guid.NewGuid().ToString("N")[..8], Libelle = "Article 1", Quantite = 10, PrixVenteHT = 12.5m, TauxTVA = 7m };
            var a2 = new Article { Reference = "DPG-" + Guid.NewGuid().ToString("N")[..8], Libelle = "Article 2", Quantite = 10, PrixVenteHT = 100m, TauxTVA = 19m };
            db.AddRange(client, a1, a2);
            await db.SaveChangesAsync();
            var service = new DevisService(db, new NumerotationService(db));
            var d = await service.CreerAsync(new Devis
            {
                ClientId = client.Id, DateDevis = DateTime.Today, DateValidite = DateTime.Today.AddDays(30),
                Lignes =
                {
                    new LigneDevis { ArticleId = a1.ID, Designation = a1.Libelle, Quantite = 4, PrixUnitaireHT = 12.5m, TauxTVA = 7m, TauxRemise = 10m },
                    new LigneDevis { ArticleId = a2.ID, Designation = a2.Libelle, Quantite = 2, PrixUnitaireHT = 100m, TauxTVA = 19m }
                }
            }, "test");
            Assert.Matches(@"^DEV-\d{4}-\d{5}$", d.Numero);
            devisId = d.Id;
            await service.EnvoyerAsync(d.Id);
            await service.AccepterAsync(d.Id);
        }

        using (var db = _base.NouveauContexte())
        {
            var c = await new DevisService(db, new NumerotationService(db)).TransformerEnCommandeAsync(devisId, null, "test");
            Assert.Matches(@"^CC-\d{4}-\d{5}$", c.NumeroCommande);
        }

        using (var db = _base.NouveauContexte())
        {
            var devis = await db.Devis.AsNoTracking().SingleAsync(x => x.Id == devisId);
            var commande = await db.CommandesClient.AsNoTracking().Include(x => x.LignesCommande).SingleAsync(x => x.Id == devis.CommandeClientId);
            Assert.Equal(StatutDevis.Transforme, devis.Statut);
            Assert.Equal(2, commande.LignesCommande.Count);
            Assert.Equal(devis.MontantTTC, commande.MontantTTC);
        }
    }
}
