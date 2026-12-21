using GestionCommerciale.Enums;
using GestionCommerciale.Models;
using GestionCommerciale.Services;
using Microsoft.EntityFrameworkCore;
using Xunit.Abstractions;

namespace GestionCommerciale.Tests;

/// <summary>
/// Lot 1 du plan a) sur un VRAI PostgreSQL (base jetable, supprimée ensuite ; seulement avec GC_TESTS_POSTGRES=1 ; porté de SQL Server, lot 6) : le vrai
/// NumerotationService (MERGE verrouillé) donne des numéros distincts et consécutifs à des validations simultanées, une validation
/// perdante ne consomme aucun numéro (pas de trou), et chaque exercice a sa série. Chaque test utilise une année qui lui est propre
/// (horloge figée) : les compteurs sont donc neufs et les tests ne dépendent pas les uns des autres.
/// </summary>
[Trait("Category", "Postgres")]
public class PostgresFactureNumerotationTests : IClassFixture<BasePostgresJetableFixture>
{
    private readonly BasePostgresJetableFixture _base;
    private readonly ITestOutputHelper _sortie;

    public PostgresFactureNumerotationTests(BasePostgresJetableFixture baseJetable, ITestOutputHelper sortie) { _base = baseJetable; _sortie = sortie; }

    private sealed class HorlogeFixe : TimeProvider
    {
        private readonly DateTimeOffset _maintenant;
        public HorlogeFixe(DateTime date) => _maintenant = new DateTimeOffset(DateTime.SpecifyKind(date, DateTimeKind.Utc));
        public override DateTimeOffset GetUtcNow() => _maintenant;
        public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;
    }

    private async Task<int> BrouillonAsync()
    {
        using var db = _base.NouveauContexte();
        if (!await db.ParametresSociete.AnyAsync())
        {
            db.ParametresSociete.Add(new ParametresSociete { RaisonSociale = "Société test", MatriculeFiscale = "MF-TEST", Adresse = "Adresse de test", TimbreFiscal = 1.000m, RetenueActive = false });
            await db.SaveChangesAsync();
        }
        var article = new Article { Reference = "NUM-" + Guid.NewGuid().ToString("N")[..8], Libelle = "Numérotation", Quantite = 10, PrixVenteHT = 1m, TauxTVA = 19m };
        db.Articles.Add(article);
        await db.SaveChangesAsync();
        var f = new Facture
        {
            RegleCalcul = 1, Statut = StatutFacture.Brouillon, Date = new DateTime(2020, 1, 1), DateEcheance = new DateTime(2020, 1, 31),
            TotalHt = 1.010m, MontantFodec = 0.010m, TotalTva = 0.200m, TimbreFiscal = 1.000m, TotalTtc = 2.220m, NetAPayer = 2.220m
        };
        f.Lignes.Add(new LigneFacture { ArticleId = article.ID, Designation = "Ligne", Quantite = 3, PrixUnitaireHt = 0.340m, TauxTva = 20m, TotalHt = 1.010m });
        db.Factures.Add(f);
        await db.SaveChangesAsync();
        return f.Id;
    }

    private Task<(bool, string?)> ValiderAsync(int id, DateTime maintenant)
    {
        var db = _base.NouveauContexte();                                           // une session par validation (comme deux requêtes web)
        return new FactureService(db, new NumerotationService(db), new HorlogeFixe(maintenant)).ValiderAsync(id);
    }

    private async Task<string?> NumeroAsync(int id)
    {
        using var db = _base.NouveauContexte();
        return (await db.Factures.AsNoTracking().SingleAsync(f => f.Id == id)).Numero;
    }

    private async Task<int?> CompteurAsync(int exercice)
    {
        using var db = _base.NouveauContexte();
        return (await db.SequencesDocument.AsNoTracking().FirstOrDefaultAsync(s => s.TypeDocument == "FAC" && s.Exercice == exercice))?.DernierNumero;
    }

    [PostgresFact]
    public async Task Deux_validations_simultanees_de_deux_factures_donnent_deux_numeros_distincts_et_consecutifs()
    {
        _base.AssurerBase();
        var a = await BrouillonAsync();
        var b = await BrouillonAsync();
        var maintenant = new DateTime(2101, 3, 10);

        for (int tour = 0; tour < 1; tour++)
        {
            var depart = new TaskCompletionSource();
            var ta = Task.Run(async () => { await depart.Task; return await ValiderAsync(a, maintenant); });
            var tb = Task.Run(async () => { await depart.Task; return await ValiderAsync(b, maintenant); });
            depart.SetResult();
            var resultats = await Task.WhenAll(ta, tb);
            Assert.All(resultats, r => Assert.True(r.Item1, r.Item2));
        }

        var numeros = new[] { await NumeroAsync(a), await NumeroAsync(b) }.OrderBy(n => n).ToArray();
        _sortie.WriteLine($"[num-a] numéros : {string.Join(" ; ", numeros)} ; compteur {await CompteurAsync(2101)}");
        Assert.Equal(new[] { "FAC-2101-00001", "FAC-2101-00002" }, numeros);
        Assert.Equal(2, await CompteurAsync(2101));
    }

    [PostgresFact]
    public async Task Deux_validations_simultanees_de_la_meme_facture_n_en_acceptent_qu_une_et_ne_consomment_qu_un_numero()
    {
        _base.AssurerBase();
        for (int tour = 1; tour <= 5; tour++)
        {
            var id = await BrouillonAsync();
            var maintenant = new DateTime(2101 + tour, 3, 10);                      // une année neuve par tour : compteur à 0 au départ
            var depart = new TaskCompletionSource();
            var ta = Task.Run(async () => { await depart.Task; return await ValiderAsync(id, maintenant); });
            var tb = Task.Run(async () => { await depart.Task; return await ValiderAsync(id, maintenant); });
            depart.SetResult();

            var resultats = await Task.WhenAll(ta, tb);                              // aucune exception ne doit s'échapper

            _sortie.WriteLine($"[num-b] tour {tour} : {resultats[0].Item1}/{resultats[1].Item1} ; numéro {await NumeroAsync(id)} ; compteur {await CompteurAsync(2101 + tour)}");
            Assert.Equal(1, resultats.Count(r => r.Item1));                          // une seule validation gagne
            Assert.Equal($"FAC-{2101 + tour}-00001", await NumeroAsync(id));
            Assert.Equal(1, await CompteurAsync(2101 + tour));                       // la perdante a rendu son numéro : pas de trou
        }
    }

    [PostgresFact]
    public async Task Chaque_exercice_a_sa_serie_et_la_date_de_validation_fixe_l_exercice()
    {
        _base.AssurerBase();
        var a = await BrouillonAsync();
        var b = await BrouillonAsync();
        var c = await BrouillonAsync();

        Assert.True((await ValiderAsync(a, new DateTime(2110, 12, 31, 23, 59, 0))).Item1);
        Assert.True((await ValiderAsync(b, new DateTime(2111, 1, 1, 0, 1, 0))).Item1);
        Assert.True((await ValiderAsync(c, new DateTime(2110, 12, 31, 23, 59, 30))).Item1);

        Assert.Equal(("FAC-2110-00001", "FAC-2111-00001", "FAC-2110-00002"), (await NumeroAsync(a), await NumeroAsync(b), await NumeroAsync(c)));
        Assert.Equal((2, 1), (await CompteurAsync(2110), await CompteurAsync(2111)));
    }
}
