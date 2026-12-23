using GestionCommerciale.Enums;
using GestionCommerciale.Models;
using GestionCommerciale.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;

namespace GestionCommerciale.Tests;

/// <summary>S39 et S40 sur un VRAI PostgreSQL : marge au millime, commande du portail, compte portail unique.</summary>
[Trait("Category", "Postgres")]
public class PostgresPilotageTerrainS40Tests : IClassFixture<BasePostgresJetableFixture>
{
    private readonly BasePostgresJetableFixture _base;
    public PostgresPilotageTerrainS40Tests(BasePostgresJetableFixture baseJetable) => _base = baseJetable;

    [PostgresFact]
    public async Task Marge_et_commande_du_portail_sur_PostgreSQL()
    {
        _base.AssurerBase();
        var suffixe = Guid.NewGuid().ToString("N")[..6];
        using var db = _base.NouveauContexte();
        var commercial = new Commercial { Nom = "Commercial " + suffixe, TauxCommission = 3.25m };
        db.Commerciaux.Add(commercial);
        await db.SaveChangesAsync();
        var client = new Client { Nom = "Client " + suffixe, CommercialId = commercial.Id, UtilisateurPortailId = "compte-" + suffixe };
        var article = new Article { Reference = "PG40-" + suffixe, Libelle = "Article " + suffixe, TauxTVA = 19m, Quantite = 100, PrixVenteHT = 2.125m, CMUP = 1.333m, EstActif = true };
        db.AddRange(client, article);
        await db.SaveChangesAsync();
        db.Factures.Add(new Facture { Numero = "FAC-PG-" + suffixe, ClientId = client.Id, CommercialId = commercial.Id, Date = new DateTime(2001, 1, 15), Statut = StatutFacture.Validee,
            TotalHt = 6.375m, Lignes = { new LigneFacture { ArticleId = article.ID, Quantite = 3, PrixUnitaireHt = 2.125m, TauxTva = 19m, TotalHt = 6.375m, CoutUnitaire = 1.333m } } });
        await db.SaveChangesAsync();

        var marges = await new PilotageService(db).MargesAsync(new DateTime(2001, 1, 1), new DateTime(2001, 1, 31), AxeMarge.Commercial);
        var m = Assert.Single(marges, x => x.Libelle == commercial.Nom);
        Assert.Equal((6.375m, 3.999m, 2.376m), (m.ChiffreAffaires, m.Cout, m.Marge));

        var service = new CommandeDistanceService(db, new TarifService(db), new NumerotationService(db), new Securite.Journal(db, new HttpContextAccessor()));
        var r = await service.CreerAsync(client.Id, new[] { new LigneDistance(article.ID, 4) }, null, OrigineCommande.Portail);
        Assert.Null(r.Erreur);
        db.ChangeTracker.Clear();
        var cmd = await db.CommandesClient.AsNoTracking().SingleAsync(c => c.Id == r.Commande!.Id);
        Assert.Equal((OrigineCommande.Portail, 8.500m), (cmd.Origine, cmd.MontantHT));

        // Un même compte ne peut pas ouvrir deux fiches client.
        db.Clients.Add(new Client { Nom = "Doublon " + suffixe, UtilisateurPortailId = "compte-" + suffixe });
        await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
    }
}
