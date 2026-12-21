using GestionCommerciale.Enums;
using GestionCommerciale.Models;
using GestionCommerciale.Services;
using Microsoft.EntityFrameworkCore;
using Xunit.Abstractions;

namespace GestionCommerciale.Tests;

/// <summary>
/// Passage à PostgreSQL, lot 3 (SQL écrit à la main) : sur un VRAI PostgreSQL (base jetable), seulement avec GC_TESTS_POSTGRES=1.
/// T1 : la numérotation (NumerotationService) donne des numéros distincts et consécutifs, sans trou si une transaction est annulée.
/// T2 : le verrou de commande (BonLivraisonService) empêche deux BL simultanés de dépasser la quantité commandée.
/// Les entrelacements sont DÉTERMINISTES : la session A tient son verrou, la session B est lancée pendant ce temps ; si le verrou
/// fonctionne, B ne peut pas aboutir avant la fin de A. Référence : docs/ETUDE-POSTGRESQL.md, tests T1 et T2.
/// </summary>
[Trait("Category", "Postgres")]
public class PostgresVerrousTests : IClassFixture<BasePostgresJetableFixture>
{
    private readonly BasePostgresJetableFixture _base;
    private readonly ITestOutputHelper _sortie;

    public PostgresVerrousTests(BasePostgresJetableFixture baseJetable, ITestOutputHelper sortie)
    {
        _base = baseJetable;
        _sortie = sortie;
        _base.AssurerBase();
    }

    /// <summary>Type de document propre à chaque test (10 caractères au plus) : les compteurs ne se mélangent pas.</summary>
    private static string TypeUnique() => "T" + Guid.NewGuid().ToString("N")[..6].ToUpperInvariant();

    private async Task<string> NumeroValideAsync(string type, DateTime date)
    {
        using var db = _base.NouveauContexte();
        await using var tx = await db.Database.BeginTransactionAsync();
        var numero = await new NumerotationService(db).ProchainNumeroAsync(type, date);
        await tx.CommitAsync();
        return numero;
    }

    /// <summary>A prend un numéro et garde sa transaction ouverte ; B demande un numéro pendant ce temps ; puis A valide.</summary>
    private async Task<(string A, string B, bool BTermineePendantLaFenetre)> EntrelacerAsync(string type, DateTime date)
    {
        using var sessionA = _base.NouveauContexte();
        await using var txA = await sessionA.Database.BeginTransactionAsync();
        var numeroA = await new NumerotationService(sessionA).ProchainNumeroAsync(type, date);

        var tacheB = Task.Run(() => NumeroValideAsync(type, date));
        var bPendant = await Task.WhenAny(tacheB, Task.Delay(2000)) == tacheB;   // avec un verrou correct, B attend A

        await txA.CommitAsync();
        var numeroB = await tacheB.WaitAsync(TimeSpan.FromSeconds(30));
        return (numeroA, numeroB, bPendant);
    }

    // T1 — Premier numéro d'un exercice (la ligne de compteur n'existe pas encore), puis numéros suivants : toujours distincts et consécutifs.
    [PostgresFact]
    public async Task T1_a_deux_demandes_simultanees_donnent_des_numeros_distincts_et_consecutifs()
    {
        var type = TypeUnique();
        var date = new DateTime(2026, 6, 15);

        var premier = await EntrelacerAsync(type, date);         // course sur la CRÉATION de la ligne de compteur
        var second = await EntrelacerAsync(type, date);          // course sur la MISE À JOUR de la ligne existante

        _sortie.WriteLine($"[T1-a] {premier.A} / {premier.B} (B pendant la fenêtre : {premier.BTermineePendantLaFenetre}) ; " +
                          $"{second.A} / {second.B} (B pendant la fenêtre : {second.BTermineePendantLaFenetre})");
        Assert.False(premier.BTermineePendantLaFenetre);
        Assert.False(second.BTermineePendantLaFenetre);
        Assert.Equal(new[] { $"{type}-2026-00001", $"{type}-2026-00002", $"{type}-2026-00003", $"{type}-2026-00004" },
                     new[] { premier.A, premier.B, second.A, second.B });
    }

    // T1 — Un document dont l'enregistrement échoue ne consomme pas de numéro : pas de trou dans la numérotation.
    [PostgresFact]
    public async Task T1_b_une_transaction_annulee_ne_laisse_pas_de_trou()
    {
        var type = TypeUnique();
        var date = new DateTime(2026, 3, 1);
        Assert.Equal($"{type}-2026-00001", await NumeroValideAsync(type, date));

        using (var db = _base.NouveauContexte())
        {
            await using var tx = await db.Database.BeginTransactionAsync();
            Assert.Equal($"{type}-2026-00002", await new NumerotationService(db).ProchainNumeroAsync(type, date));
            await tx.RollbackAsync();
        }

        Assert.Equal($"{type}-2026-00002", await NumeroValideAsync(type, date));
    }

    // T1 — Chaque exercice a son propre compteur, qui commence à 1.
    [PostgresFact]
    public async Task T1_c_chaque_exercice_repart_a_un()
    {
        var type = TypeUnique();
        Assert.Equal($"{type}-2026-00001", await NumeroValideAsync(type, new DateTime(2026, 12, 31)));
        Assert.Equal($"{type}-2026-00002", await NumeroValideAsync(type, new DateTime(2026, 12, 31)));
        Assert.Equal($"{type}-2027-00001", await NumeroValideAsync(type, new DateTime(2027, 1, 1)));
        Assert.Equal($"{type}-2026-00003", await NumeroValideAsync(type, new DateTime(2026, 12, 30)));
    }

    private async Task<(int CommandeId, int LigneId)> PreparerCommandeAsync(int quantite)
    {
        using var db = _base.NouveauContexte();
        var client = new Client { Code = "CLI-" + Guid.NewGuid().ToString("N")[..8], Nom = "Client course BL" };
        var article = new Article { Reference = "PGBL-" + Guid.NewGuid().ToString("N")[..8], Libelle = "Article course", Quantite = 100, PrixVenteHT = 2.000m, TauxTVA = 19m };
        db.Clients.Add(client);
        db.Articles.Add(article);
        await db.SaveChangesAsync();
        var commande = new CommandeClient { NumeroCommande = "CC-PG-" + Guid.NewGuid().ToString("N")[..8], ClientId = client.Id, Statut = StatutCommande.Confirmee };
        commande.LignesCommande.Add(new LigneCommandeClient { ArticleId = article.ID, Quantite = quantite, PrixUnitaire = 2.000m, TauxTVA = 19m });
        commande.RecalculerTotaux();
        db.CommandesClient.Add(commande);
        await db.SaveChangesAsync();
        return (commande.Id, commande.LignesCommande.Single().Id);
    }

    private async Task<int> QuantiteEnBlAsync(int ligneId)
    {
        using var lecture = _base.NouveauContexte();
        return await lecture.LignesBonLivraison
            .Where(l => l.LigneCommandeClientId == ligneId && l.BonLivraison!.Statut != StatutBonLivraison.Annule)
            .SumAsync(l => l.Quantite);
    }

    // T2 — Portage de S10b-a : la session B, lancée pendant que A tient le verrou de la commande, attend puis est refusée.
    [PostgresFact]
    public async Task T2_a_deux_creations_simultanees_ne_depassent_jamais_la_quantite_commandee()
    {
        var (commandeId, ligneId) = await PreparerCommandeAsync(quantite: 10);
        var suffixe = Guid.NewGuid().ToString("N")[..6];

        var interception = new ActionAvantEnregistrement();
        using var sessionA = _base.NouveauContexte(interception);
        Task<(BonLivraison? Bl, string? Erreur)>? tacheB = null;
        var bTermineePendantLaFenetre = false;
        interception.Action = async () =>
        {
            tacheB = Task.Run(async () =>
            {
                using var sessionB = _base.NouveauContexte();
                return await new BonLivraisonService(sessionB, new StockService(sessionB)).CreerBrouillonAsync(
                    commandeId, DateTime.Today, null, new (int?, int)[] { (ligneId, 10) }, () => Task.FromResult($"BL-PG-B-{suffixe}"));
            });
            bTermineePendantLaFenetre = await Task.WhenAny(tacheB, Task.Delay(2500)) == tacheB;
        };

        var a = await new BonLivraisonService(sessionA, new StockService(sessionA)).CreerBrouillonAsync(
            commandeId, DateTime.Today, null, new (int?, int)[] { (ligneId, 10) }, () => Task.FromResult($"BL-PG-A-{suffixe}"));
        var b = await tacheB!.WaitAsync(TimeSpan.FromSeconds(30));

        _sortie.WriteLine($"[T2-a] B pendant la fenêtre : {bTermineePendantLaFenetre} ; A : {(a.Bl != null ? "créé" : a.Erreur)} ; B : {(b.Bl != null ? "créé" : b.Erreur)}");
        Assert.False(bTermineePendantLaFenetre);
        Assert.Null(a.Erreur);
        Assert.NotNull(a.Bl);
        Assert.Null(b.Bl);
        Assert.Contains("reste disponible 0", b.Erreur);
        Assert.Equal(10, await QuantiteEnBlAsync(ligneId));        // jamais 20
    }

    // T2 — Portage de S10b-c : validation et créations en parallèle, sans interblocage ni dépassement, sur plusieurs tours.
    [PostgresFact]
    public async Task T2_b_creations_et_validation_en_parallele_sans_interblocage_ni_depassement()
    {
        for (var tour = 1; tour <= 3; tour++)
        {
            var (commandeId, ligneId) = await PreparerCommandeAsync(quantite: 10);
            var suffixe = Guid.NewGuid().ToString("N")[..6];
            int bl1;
            using (var db = _base.NouveauContexte())
            {
                var (brouillon, erreur) = await new BonLivraisonService(db, new StockService(db)).CreerBrouillonAsync(
                    commandeId, DateTime.Today, null, new (int?, int)[] { (ligneId, 6) }, () => Task.FromResult($"BL-PGC-{suffixe}-1"));
                Assert.Null(erreur);
                bl1 = brouillon!.ID;
            }

            Task<(bool, string?)> Valider() => Task.Run(async () =>
            {
                using var db = _base.NouveauContexte();
                return await new BonLivraisonService(db, new StockService(db)).ValiderAsync(bl1);
            });
            Task<(BonLivraison? Bl, string? Erreur)> Creer(string numero) => Task.Run(async () =>
            {
                using var db = _base.NouveauContexte();
                return await new BonLivraisonService(db, new StockService(db)).CreerBrouillonAsync(
                    commandeId, DateTime.Today, null, new (int?, int)[] { (ligneId, 4) }, () => Task.FromResult(numero));
            });

            var tv = Valider(); var t2 = Creer($"BL-PGC-{suffixe}-2"); var t3 = Creer($"BL-PGC-{suffixe}-3");
            await Task.WhenAll(tv, t2, t3).WaitAsync(TimeSpan.FromSeconds(90));

            var (validation, erreurValidation) = await tv;
            var (bl2, e2) = await t2;
            var (bl3, e3) = await t3;
            _sortie.WriteLine($"[T2-b tour {tour}] validation : {(validation ? "ok" : erreurValidation)} ; BL2 : {(bl2 != null ? "créé" : e2)} ; BL3 : {(bl3 != null ? "créé" : e3)}");
            Assert.True(validation, erreurValidation);
            Assert.Equal(1, new[] { bl2, bl3 }.Count(b => b != null));
            Assert.Contains("reste disponible 0", e2 ?? e3);
            Assert.Equal(10, await QuantiteEnBlAsync(ligneId));

            using var lecture = _base.NouveauContexte();
            Assert.Equal(6, (await lecture.LignesCommandeClient.AsNoTracking().SingleAsync(l => l.Id == ligneId)).QuantiteLivree);
        }
    }

    // T2 — Le parcours normal (création puis validation d'un BL, avec mise à jour du stock) fonctionne sur PostgreSQL.
    [PostgresFact]
    public async Task T2_c_la_creation_puis_la_validation_d_un_bl_normal_fonctionnent()
    {
        var (commandeId, ligneId) = await PreparerCommandeAsync(quantite: 10);
        using var db = _base.NouveauContexte();
        var service = new BonLivraisonService(db, new StockService(db));

        var (bl, erreur) = await service.CreerBrouillonAsync(commandeId, DateTime.Today, null, new (int?, int)[] { (ligneId, 4) },
            () => Task.FromResult("BL-PGN-" + Guid.NewGuid().ToString("N")[..6]));
        Assert.Null(erreur);
        var (valide, erreurValidation) = await service.ValiderAsync(bl!.ID);

        Assert.True(valide, erreurValidation);
        using var lecture = _base.NouveauContexte();
        Assert.Equal(4, (await lecture.LignesCommandeClient.AsNoTracking().SingleAsync(l => l.Id == ligneId)).QuantiteLivree);
    }
}
