using GestionCommerciale.Enums;
using GestionCommerciale.Models;
using GestionCommerciale.Models.Enums;
using GestionCommerciale.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using static GestionCommerciale.Services.AchatService;

namespace GestionCommerciale.Tests;

/// <summary>S36 sur un VRAI PostgreSQL : réception avec frais (CMUP), facture fournisseur, paiement, version de ligne (xmin).</summary>
[Trait("Category", "Postgres")]
public class PostgresAchatsS36Tests : IClassFixture<BasePostgresJetableFixture>
{
    private readonly BasePostgresJetableFixture _base;
    public PostgresAchatsS36Tests(BasePostgresJetableFixture baseJetable) => _base = baseJetable;

    [PostgresFact]
    public async Task Facture_et_paiement_fournisseur_sur_PostgreSQL()
    {
        _base.AssurerBase();
        var suffixe = Guid.NewGuid().ToString("N")[..8];
        int fournisseur, article, bon;
        using (var db = _base.NouveauContexte())
        {
            if (!await db.ParametresSociete.AnyAsync())
                db.ParametresSociete.Add(new ParametresSociete { RaisonSociale = "Test", MatriculeFiscale = "1234567/A/B/M/000", Adresse = "Tunis" });
            var f = new Fournisseur { Nom = "Fournisseur " + suffixe, EstActif = true, DelaiPaiement = 30 };
            var a = new Article { Reference = "PA36-" + suffixe, Libelle = "Article achat", Quantite = 0, PrixAchatHT = 3m, TauxTVA = 19m, EstActif = true };
            db.AddRange(f, a);
            await db.SaveChangesAsync();
            fournisseur = f.Id; article = a.ID;

            var achats = new AchatService(db, new StockService(db), new NumerotationService(db), new RetenueSourceService(db));
            var (c, _) = await achats.CreerCommandeAsync(f.Id, null, null, new[] { new LigneCommandeSaisie(a.ID, 8, 2.5m) });
            await achats.ConfirmerCommandeAsync(c!.Id);
            var ligne = await db.LignesCommandeFournisseur.SingleAsync(l => l.CommandeFournisseurId == c.Id);
            var (b, erreur) = await achats.CreerReceptionAsync(c.Id, DateTime.Today, null, null, new[] { new LigneReceptionSaisie(ligne.Id, 8) }, "test");
            Assert.Null(erreur);
            Assert.Equal((true, (string?)null), await achats.ValiderReceptionAsync(b!.Id, 4m));
            bon = b.Id;
        }

        using (var db = _base.NouveauContexte())
        {
            Assert.Equal(3m, (await db.Articles.SingleAsync(a => a.ID == article)).CMUP);   // 2,5 + 4/8, stock vide avant
            var service = new FactureAchatService(db, new NumerotationService(db), new Securite.Journal(db, new HttpContextAccessor()));
            var (fa, erreur) = await service.CreerAsync(new SaisieFactureAchat(fournisseur, "PG-" + suffixe, DateTime.Today, null, new[] { bon }, null, true, null));
            Assert.Null(erreur);
            Assert.Null(await service.PayerAsync(new PaiementFournisseur { FactureAchatId = fa!.Id, Montant = 10m, Mode = ModeReglement.Cheque, Reference = "CH-1" }));
            // même numéro, casse différente : refusé (citext)
            Assert.NotNull((await service.CreerAsync(new SaisieFactureAchat(fournisseur, "pg-" + suffixe, DateTime.Today, null, new[] { bon }, null, true, null))).Erreur);
        }

        using (var db = _base.NouveauContexte())
        {
            var fa = await db.FacturesAchat.Include(f => f.Paiements).SingleAsync(f => f.FournisseurId == fournisseur);
            Assert.Equal(StatutBonReception.Liquide, (await db.BonsReception.SingleAsync(b => b.Id == bon)).Statut);
            Assert.Equal(10m, fa.MontantPaye);
            Assert.NotEqual(0u, fa.RowVersion);
            Assert.Equal(fa.NetAPayer - 10m, fa.ResteAPayer);
        }
    }
}
