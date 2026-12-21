using GestionCommerciale.Enums;
using GestionCommerciale.Models;
using GestionCommerciale.Services;
using GestionCommerciale.Services.Interface;
using Microsoft.EntityFrameworkCore;

namespace GestionCommerciale.Tests;

/// <summary>
/// Lot 1 du plan a) : la facture se numérote avec le service unique (INumerotationService), à la validation seulement, avec la date de
/// validation (décision du 2026-12-06 : date de facture = date de validation, exercice = année de cette date), et ne consomme aucun
/// numéro si la validation est refusée ou échoue. Sous SQLite : un faux service de numérotation enregistre les appels ; le vrai service
/// (INSERT … ON CONFLICT, PostgreSQL seulement) est prouvé dans PostgresFactureNumerotationTests.
/// </summary>
public class FactureNumerotationTests : ArticleTestBase
{
    /// <summary>Horloge figée : « maintenant » = la date donnée (fuseau UTC, donc local = UTC).</summary>
    private sealed class HorlogeFixe : TimeProvider
    {
        private readonly DateTimeOffset _maintenant;
        public HorlogeFixe(DateTime date) => _maintenant = new DateTimeOffset(DateTime.SpecifyKind(date, DateTimeKind.Utc));
        public override DateTimeOffset GetUtcNow() => _maintenant;
        public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;
    }

    private sealed class NumerotationEspion : INumerotationService
    {
        public List<(string Type, DateTime Date)> Appels { get; } = new();
        public Task<string> ProchainNumeroAsync(string typeDocument, DateTime date)
        {
            Appels.Add((typeDocument, date));
            return Task.FromResult($"{typeDocument}-{date.Year}-{Appels.Count:D5}");
        }
    }

    private async Task<int> BrouillonAsync(DateTime dateCreation, int? delaiJours = 30, bool avecLigne = true)
    {
        if (!await Db.ParametresSociete.AnyAsync())
        {
            Db.ParametresSociete.Add(new ParametresSociete { RaisonSociale = "Société test", MatriculeFiscale = "MF-TEST", Adresse = "Adresse de test", TimbreFiscal = 1.000m, RetenueActive = false });
            await Db.SaveChangesAsync();
        }
        var article = await InsererAsync("REF-" + Guid.NewGuid().ToString("N")[..6]);
        var f = new Facture
        {
            RegleCalcul = 1, Statut = StatutFacture.Brouillon, Date = dateCreation,
            DateEcheance = delaiJours == null ? null : dateCreation.AddDays(delaiJours.Value),
            TotalHt = 1.01m, MontantFodec = 0.01m, TotalTva = 0.20m, TimbreFiscal = 1.00m, TotalTtc = 2.22m, NetAPayer = 2.22m
        };
        if (avecLigne)
            f.Lignes.Add(new LigneFacture { ArticleId = article.ID, Designation = "Ligne", Quantite = 3, PrixUnitaireHt = 0.34m, TauxTva = 20m, TotalHt = 1.01m });
        Db.Factures.Add(f);
        await Db.SaveChangesAsync();
        Db.ChangeTracker.Clear();
        return f.Id;
    }

    private FactureService Service(NumerotationEspion numerotation, DateTime maintenant) => new(Db, numerotation, new HorlogeFixe(maintenant));

    // ------------------------------------------------------------------ numéro et date à la validation

    [Fact]
    public async Task La_validation_numerote_avec_le_type_FAC_et_la_date_de_validation_pas_celle_de_creation()
    {
        var id = await BrouillonAsync(new DateTime(2026, 12, 30));
        var espion = new NumerotationEspion();

        var (ok, erreur) = await Service(espion, new DateTime(2027, 1, 5, 14, 30, 0)).ValiderAsync(id);

        Assert.True(ok, erreur);
        var appel = Assert.Single(espion.Appels);
        Assert.Equal(("FAC", new DateTime(2027, 1, 5)), appel);                       // exercice 2027 : la date de validation, pas le 2026-12-30
        Db.ChangeTracker.Clear();
        var relue = await Db.Factures.AsNoTracking().SingleAsync(f => f.Id == id);
        Assert.Equal("FAC-2027-00001", relue.Numero);
        Assert.Equal(new DateTime(2027, 1, 5), relue.Date);                           // la date de la facture devient la date de validation
        Assert.Equal(StatutFacture.Validee, relue.Statut);
    }

    [Fact]
    public async Task La_validation_conserve_le_delai_de_paiement_choisi_a_la_creation()
    {
        var id30 = await BrouillonAsync(new DateTime(2026, 12, 30), delaiJours: 30);
        var id45 = await BrouillonAsync(new DateTime(2026, 12, 30), delaiJours: 45);
        var service = Service(new NumerotationEspion(), new DateTime(2027, 1, 5));

        Assert.True((await service.ValiderAsync(id30)).Item1);
        Assert.True((await service.ValiderAsync(id45)).Item1);

        Db.ChangeTracker.Clear();
        Assert.Equal(new DateTime(2027, 2, 4), (await Db.Factures.AsNoTracking().SingleAsync(f => f.Id == id30)).DateEcheance);   // 5 janvier + 30 jours
        Assert.Equal(new DateTime(2027, 2, 19), (await Db.Factures.AsNoTracking().SingleAsync(f => f.Id == id45)).DateEcheance);  // 5 janvier + 45 jours
    }

    [Fact]
    public async Task Une_facture_sans_echeance_reste_sans_echeance_apres_validation()
    {
        var id = await BrouillonAsync(new DateTime(2026, 12, 30), delaiJours: null);

        Assert.True((await Service(new NumerotationEspion(), new DateTime(2027, 1, 5)).ValiderAsync(id)).Item1);

        Db.ChangeTracker.Clear();
        Assert.Null((await Db.Factures.AsNoTracking().SingleAsync(f => f.Id == id)).DateEcheance);
    }

    [Fact]
    public async Task Deux_factures_validees_le_meme_jour_ont_des_numeros_consecutifs_et_la_meme_date()
    {
        var a = await BrouillonAsync(new DateTime(2026, 12, 1));
        var b = await BrouillonAsync(new DateTime(2026, 12, 20));
        var service = Service(new NumerotationEspion(), new DateTime(2026, 12, 31, 23, 59, 0));

        Assert.True((await service.ValiderAsync(b)).Item1);                          // l'ordre des numéros suit l'ordre des validations
        Assert.True((await service.ValiderAsync(a)).Item1);

        Db.ChangeTracker.Clear();
        var fb = await Db.Factures.AsNoTracking().SingleAsync(f => f.Id == b);
        var fa = await Db.Factures.AsNoTracking().SingleAsync(f => f.Id == a);
        Assert.Equal(("FAC-2026-00001", "FAC-2026-00002"), (fb.Numero, fa.Numero));
        Assert.Equal(new DateTime(2026, 12, 31), fa.Date);
        Assert.Equal(fa.Date, fb.Date);
    }

    // ------------------------------------------------------------------ aucun numéro consommé sans validation

    [Fact]
    public async Task Une_validation_refusee_ne_consomme_aucun_numero()
    {
        var vide = await BrouillonAsync(new DateTime(2026, 12, 30), avecLigne: false);
        var normale = await BrouillonAsync(new DateTime(2026, 12, 30));
        var espion = new NumerotationEspion();
        var service = Service(espion, new DateTime(2027, 1, 5));

        var (okVide, _) = await service.ValiderAsync(vide);                          // facture vide : refusée
        Assert.False(okVide);
        Assert.Empty(espion.Appels);

        Assert.True((await service.ValiderAsync(normale)).Item1);
        var (okDeuxFois, _) = await service.ValiderAsync(normale);                   // déjà validée : refusée
        Assert.False(okDeuxFois);
        Assert.Single(espion.Appels);                                                // un seul numéro pour une seule validation
    }

    [Fact]
    public async Task Un_echec_a_l_enregistrement_ne_laisse_ni_numero_ni_date_ni_statut()
    {
        var id = await BrouillonAsync(new DateTime(2026, 12, 30));
        Interception.Action = () => throw new InvalidOperationException("panne simulée à l'enregistrement");

        await Assert.ThrowsAsync<InvalidOperationException>(() => Service(new NumerotationEspion(), new DateTime(2027, 1, 5)).ValiderAsync(id));

        Interception.Action = null;
        Db.ChangeTracker.Clear();
        var relue = await Db.Factures.AsNoTracking().SingleAsync(f => f.Id == id);
        Assert.Equal(StatutFacture.Brouillon, relue.Statut);
        Assert.Null(relue.Numero);
        Assert.Equal(new DateTime(2026, 12, 30), relue.Date);
        Assert.Equal(new DateTime(2027, 1, 29), relue.DateEcheance);                  // inchangée : 30 décembre + 30 jours
    }

    [Fact]
    public async Task Un_conflit_de_concurrence_a_la_validation_donne_un_refus_clair_pas_une_exception()
    {
        var id = await BrouillonAsync(new DateTime(2026, 12, 30));
        var espion = new NumerotationEspion();
        // une autre session valide la même facture entre la lecture et l'enregistrement
        Interception.Action = async () =>
        {
            Interception.Action = null;
            using var autre = AutreSession();
            // SQLite ne génère pas de rowversion et EF n'écrit pas une colonne rowversion : on simule le changement de jeton en SQL direct
            var statut = (int)StatutFacture.Validee;
            await autre.Database.ExecuteSqlInterpolatedAsync($"UPDATE Factures SET Statut = {statut}, Numero = 'FAC-2026-00001', RowVersion = x'01' WHERE Id = {id}");
        };

        var (ok, erreur) = await Service(espion, new DateTime(2027, 1, 5)).ValiderAsync(id);

        Assert.False(ok);
        Assert.Contains("déjà", erreur);                                               // message clair
        // Sous SQLite il n'y a qu'UNE connexion : la transaction annulée emporte aussi la modification simulée de « l'autre session ».
        // Le fait qu'une validation perdante ne consomme aucun numéro est prouvé sur PostgreSQL (PostgresFactureNumerotationTests).
        Db.ChangeTracker.Clear();
        var relue = await Db.Factures.AsNoTracking().SingleAsync(f => f.Id == id);
        Assert.Equal(StatutFacture.Brouillon, relue.Statut);
        Assert.Null(relue.Numero);
    }
}
