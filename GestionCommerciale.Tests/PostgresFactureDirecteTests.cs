using GestionCommerciale.Enums;
using GestionCommerciale.Models;
using GestionCommerciale.Services;
using Microsoft.EntityFrameworkCore;
using Xunit.Abstractions;

namespace GestionCommerciale.Tests;

/// <summary>
/// S10d sur un VRAI PostgreSQL (base jetable, supprimée ensuite ; seulement avec GC_TESTS_POSTGRES=1 ; porté de SQL Server, lot 6) : la validation d'une
/// facture directe fait sortir le stock avec le vrai service de numérotation, et deux validations simultanées qui se disputent le même
/// stock ne le rendent jamais négatif (une seule gagne, l'autre est refusée proprement et ne consomme aucun numéro).
/// Chaque test utilise une année qui lui est propre (horloge figée) : les compteurs de numéros sont neufs.
/// </summary>
[Trait("Category", "Postgres")]
public class PostgresFactureDirecteTests : IClassFixture<BasePostgresJetableFixture>
{
    private readonly BasePostgresJetableFixture _base;
    private readonly ITestOutputHelper _sortie;

    public PostgresFactureDirecteTests(BasePostgresJetableFixture baseJetable, ITestOutputHelper sortie) { _base = baseJetable; _sortie = sortie; }

    private sealed class HorlogeFixe : TimeProvider
    {
        private readonly DateTimeOffset _maintenant;
        public HorlogeFixe(DateTime date) => _maintenant = new DateTimeOffset(DateTime.SpecifyKind(date, DateTimeKind.Utc));
        public override DateTimeOffset GetUtcNow() => _maintenant;
        public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;
    }

    private FactureService Service(Data.ApplicationDbContext db, int annee)
        => new(db, new NumerotationService(db), new HorlogeFixe(new DateTime(annee, 6, 15)));

    private async Task<(int Client, int Article)> PreparerAsync(int stock)
    {
        using var db = _base.NouveauContexte();
        if (!await db.ParametresSociete.AnyAsync())
        {
            db.ParametresSociete.Add(new ParametresSociete { RaisonSociale = "Société test", MatriculeFiscale = "MF-TEST", Adresse = "Adresse de test", TimbreFiscal = 1.000m, TauxFodec = 1m, RetenueActive = false });
            await db.SaveChangesAsync();
        }
        var client = new Client { Code = "CLI-" + Guid.NewGuid().ToString("N")[..8], Nom = "Passager SQL", ModeFacturation = ModeFacturation.Passager };
        var article = new Article { Reference = "FDS-" + Guid.NewGuid().ToString("N")[..8], Libelle = "Article SQL", Quantite = stock, PrixVenteHT = 10.000m, TauxTVA = 19m };
        db.Clients.Add(client);
        db.Articles.Add(article);
        await db.SaveChangesAsync();
        return (client.Id, article.ID);
    }

    private async Task<int> BrouillonAsync(int client, int article, int quantite)
    {
        using var db = _base.NouveauContexte();
        return (await Service(db, 2100).CreerDirecteAsync(client, new[] { (article, quantite) })).Id;
    }

    private async Task<int> StockAsync(int article)
    {
        using var db = _base.NouveauContexte();
        return (await db.Articles.AsNoTracking().SingleAsync(a => a.ID == article)).Quantite;
    }

    [PostgresFact]
    public async Task La_validation_d_une_facture_directe_fait_sortir_le_stock_avec_un_mouvement_et_un_vrai_numero()
    {
        _base.AssurerBase();
        var (client, article) = await PreparerAsync(stock: 20);
        var id = await BrouillonAsync(client, article, 6);

        using (var db = _base.NouveauContexte())
        {
            var (ok, erreur) = await Service(db, 2170).ValiderAsync(id);
            Assert.True(ok, erreur);
        }

        using var lecture = _base.NouveauContexte();
        var f = await lecture.Factures.AsNoTracking().SingleAsync(x => x.Id == id);
        Assert.Equal("FAC-2170-00001", f.Numero);
        Assert.Equal(14, await StockAsync(article));
        var m = await lecture.MouvementsStock.AsNoTracking().SingleAsync(x => x.ArticleId == article);
        Assert.Equal((TypeMouvementStock.SortieFacture, 6, 20, 14, "FAC-2170-00001"), (m.Type, m.Quantite, m.QuantiteAvant, m.QuantiteApres, m.Reference));
    }

    [PostgresFact]
    public async Task Une_modification_et_une_validation_simultanees_ne_laissent_jamais_une_facture_validee_avec_d_autres_lignes_que_le_stock_sorti()
    {
        _base.AssurerBase();
        int modifieesAvant = 0, refuseesApres = 0;
        for (int tour = 0; tour < 10; tour++)
        {
            int annee = 2180 + tour;
            var (client, article) = await PreparerAsync(stock: 100);
            var id = await BrouillonAsync(client, article, 2);

            var depart = new TaskCompletionSource();
            var validation = Task.Run(async () =>
            {
                await depart.Task;
                using var db = _base.NouveauContexte();
                return await Service(db, annee).ValiderAsync(id);
            });
            var modification = Task.Run(async () =>
            {
                await depart.Task;
                using var db = _base.NouveauContexte();
                try { await Service(db, annee).ModifierDirecteAsync(id, new[] { (article, 5) }); return (string?)null; }
                catch (InvalidOperationException e) { return e.Message; }
            });
            depart.SetResult();
            var (ok, _) = await validation;
            var refus = await modification;

            using var lecture = _base.NouveauContexte();
            var f = await lecture.Factures.AsNoTracking().Include(x => x.Lignes).SingleAsync(x => x.Id == id);
            var quantite = f.Lignes.Single().Quantite;
            var mouvements = await lecture.MouvementsStock.AsNoTracking().Where(m => m.ArticleId == article).ToListAsync();
            _sortie.WriteLine($"[fd-m] tour {tour} : validée={ok} ; modification={(refus == null ? "acceptée" : "refusée")} ; quantité finale={quantite}");
            Assert.Equal(quantite * 10m, f.TotalHt);                                                     // les totaux suivent toujours les lignes
            if (f.Statut == StatutFacture.Validee)
            {
                var m = Assert.Single(mouvements);
                Assert.Equal((int)quantite, m.Quantite);                                                // le stock sorti = les lignes de la facture validée
                Assert.Equal(100 - (int)quantite, await StockAsync(article));
            }
            else
            {
                Assert.Empty(mouvements);
                Assert.Equal(100, await StockAsync(article));
            }
            if (refus == null && ok) modifieesAvant++;
            if (refus != null) refuseesApres++;
        }
        _sortie.WriteLine($"[fd-m] modification acceptée puis validation : {modifieesAvant} ; modification refusée : {refuseesApres}");
    }

    [PostgresFact]
    public async Task Deux_validations_simultanees_pour_le_meme_stock_ne_le_rendent_jamais_negatif()
    {
        _base.AssurerBase();
        for (int tour = 0; tour < 5; tour++)
        {
            int annee = 2171 + tour;
            var (client, article) = await PreparerAsync(stock: 5);
            var a = await BrouillonAsync(client, article, 5);                      // chacune demande tout le stock
            var b = await BrouillonAsync(client, article, 5);

            var depart = new TaskCompletionSource();
            Task<(bool, string?)> Valider(int id) => Task.Run(async () =>
            {
                await depart.Task;
                using var db = _base.NouveauContexte();
                return await Service(db, annee).ValiderAsync(id);
            });
            var ta = Valider(a); var tb = Valider(b);
            depart.SetResult();
            var resultats = await Task.WhenAll(ta, tb);

            Assert.Equal(1, resultats.Count(r => r.Item1));                        // une seule gagne
            var refus = resultats.Single(r => !r.Item1).Item2;
            _sortie.WriteLine($"[fd] tour {tour} : refus = {refus}");
            Assert.Equal(0, await StockAsync(article));                            // jamais négatif, jamais sorti deux fois
            using var lecture = _base.NouveauContexte();
            Assert.Equal(1, await lecture.MouvementsStock.CountAsync(m => m.ArticleId == article));
            Assert.Equal(1, (await lecture.SequencesDocument.AsNoTracking().SingleAsync(s => s.TypeDocument == "FAC" && s.Exercice == annee)).DernierNumero);   // la perdante a rendu son numéro
            var perdante = resultats[0].Item1 ? b : a;
            Assert.Null((await lecture.Factures.AsNoTracking().SingleAsync(f => f.Id == perdante)).Numero);
        }
    }
}
