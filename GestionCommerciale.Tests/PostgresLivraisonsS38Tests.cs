using GestionCommerciale.Enums;
using GestionCommerciale.Models;
using GestionCommerciale.Models.Enums;
using GestionCommerciale.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;

namespace GestionCommerciale.Tests;

/// <summary>S38 sur un VRAI PostgreSQL : tournée, résultat avec encaissement (3 décimales), bons à livrer.</summary>
[Trait("Category", "Postgres")]
public class PostgresLivraisonsS38Tests : IClassFixture<BasePostgresJetableFixture>
{
    private readonly BasePostgresJetableFixture _base;
    public PostgresLivraisonsS38Tests(BasePostgresJetableFixture baseJetable) => _base = baseJetable;

    [PostgresFact]
    public async Task Tournee_et_livraison_sur_PostgreSQL()
    {
        _base.AssurerBase();
        var suffixe = Guid.NewGuid().ToString("N")[..6];
        int bl, tournee;
        using (var db = _base.NouveauContexte())
        {
            var client = new Client { Nom = "Client " + suffixe, Ville = "Sousse" };
            var article = new Article { Reference = "PL38-" + suffixe, Libelle = "Article", TauxTVA = 19m, Quantite = 0, EstActif = true };
            db.AddRange(client, article);
            await db.SaveChangesAsync();
            var b = new BonLivraison { Numero = "BL-PG-" + suffixe, ClientId = client.Id, Statut = StatutBonLivraison.Valide, StatutLivraison = StatutLivraison.AFaire,
                                       Lignes = { new LigneBonLivraison { ArticleId = article.ID, Quantite = 3, PrixUnitaire = 2.125m } } };
            db.BonsLivraison.Add(b);
            await db.SaveChangesAsync();
            bl = b.ID;
            var service = new TourneeService(db, new NumerotationService(db), new Securite.Journal(db, new HttpContextAccessor()));
            Assert.Null(await service.EnregistrerLivreurAsync(null, "Livreur " + suffixe, null, null, null, true));
            var livreur = await db.Livreurs.SingleAsync(l => l.Nom == "Livreur " + suffixe);
            var (t, e) = await service.CreerAsync(DateTime.Today, livreur.Id, null, null, new[] { bl });
            Assert.Null(e);
            tournee = t!.Id;
            Assert.Null(await service.NoterLivraisonAsync(new SaisieLivraison(bl, true, "Réceptionnaire", null, 6.375m, ModeReglement.Cheque)));
            Assert.Null(await service.TerminerAsync(tournee));
        }
        using (var db = _base.NouveauContexte())
        {
            var b = await db.BonsLivraison.AsNoTracking().SingleAsync(x => x.ID == bl);
            Assert.Equal(6.375m, b.MontantEncaisse);
            Assert.Equal(ModeReglement.Cheque, b.ModeEncaissement);
            Assert.Equal(StatutTournee.Terminee, (await db.Tournees.SingleAsync(x => x.Id == tournee)).Statut);
            var service = new TourneeService(db, new NumerotationService(db), new Securite.Journal(db, new HttpContextAccessor()));
            Assert.DoesNotContain(bl, (await service.BonsALivrerAsync()).Select(x => x.ID));
        }
    }
}
