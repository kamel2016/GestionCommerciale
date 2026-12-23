using GestionCommerciale.Models;
using GestionCommerciale.Services;
using Microsoft.EntityFrameworkCore;

namespace GestionCommerciale.Tests;

/// <summary>S34 sur un VRAI PostgreSQL : tarif d'un client (grille, paliers), unicité des prix, grille utilisée non supprimable.</summary>
[Trait("Category", "Postgres")]
public class PostgresTarifsTests : IClassFixture<BasePostgresJetableFixture>
{
    private readonly BasePostgresJetableFixture _base;
    public PostgresTarifsTests(BasePostgresJetableFixture baseJetable) => _base = baseJetable;

    [PostgresFact]
    public async Task Le_tarif_d_un_client_et_les_contraintes_des_grilles_sur_PostgreSQL()
    {
        _base.AssurerBase();
        int client, article, grille;
        var suffixe = Guid.NewGuid().ToString("N")[..8];
        using (var db = _base.NouveauContexte())
        {
            var p = await db.ParametresSociete.FirstOrDefaultAsync();
            if (p == null) { p = new ParametresSociete { RaisonSociale = "Test", MatriculeFiscale = "1234567/A/B/M/000", Adresse = "Tunis" }; db.ParametresSociete.Add(p); }
            p.GrillesTarifairesActives = true; p.PrixDegressifsActifs = true; p.RemiseClientAutomatique = true;
            var g = new GrilleTarifaire { Nom = "Grille " + suffixe, RemisePourcent = 10m };
            var a = new Article { Reference = "TPG-" + suffixe, Libelle = "Article tarif", Quantite = 10, PrixVenteHT = 12.5m, TauxTVA = 19m };
            db.AddRange(g, a);
            await db.SaveChangesAsync();
            var c = new Client { Code = "CPG-" + suffixe, Nom = "Client tarif", RemiseDefaut = 2.5m, GrilleTarifaireId = g.Id };
            db.Clients.Add(c);
            db.PrixDegressifs.Add(new PrixDegressif { ArticleId = a.ID, QuantiteMin = 20, PrixHT = 10.125m });
            await db.SaveChangesAsync();
            client = c.Id; article = a.ID; grille = g.Id;
        }

        using (var db = _base.NouveauContexte())
        {
            var t = await new TarifService(db).TarifAsync(client, new[] { article });
            Assert.Equal(2.5m, t.Remise);
            Assert.Equal(11.25m, TarifService.Prix(t, article, 1).PrixHT);      // 12,500 − 10 %
            Assert.Equal(10.125m, TarifService.Prix(t, article, 20).PrixHT);    // palier plus bas
        }

        using (var db = _base.NouveauContexte())
        {
            db.PrixGrilles.AddRange(new PrixGrille { GrilleTarifaireId = grille, ArticleId = article, PrixHT = 11m },
                                    new PrixGrille { GrilleTarifaireId = grille, ArticleId = article, PrixHT = 10m });
            await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());   // un seul prix par article et par grille
        }

        using (var db = _base.NouveauContexte())
        {
            db.GrillesTarifaires.Remove(await db.GrillesTarifaires.SingleAsync(g => g.Id == grille));
            await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());   // grille encore utilisée par un client
        }
    }
}
