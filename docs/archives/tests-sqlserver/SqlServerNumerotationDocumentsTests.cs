using System.Text.Json;
using GestionCommerciale.Enums;
using GestionCommerciale.Models;
using GestionCommerciale.Services;
using GestionCommerciale.ViewModel;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit.Abstractions;
using CreerCc = GestionCommerciale.Pages.Commande_Client.CreateModel;
using CreerCf = GestionCommerciale.Pages.Commande_Fournisseur.CreateModel;

namespace GestionCommerciale.Tests;

/// <summary>
/// Plan a), lot 2, sur un VRAI SQL Server (base LocalDB jetable créée par Migrate(), donc avec la migration du lot 2 ; supprimée ensuite ;
/// seulement avec GC_TESTS_SQLSERVER=1) : numéros distincts pour des créations simultanées avec le vrai NumerotationService, colonne
/// CommandesFournisseur.NumeroCommande en nvarchar(30) (plus nvarchar(max)), et index uniques sur les numéros de commande fournisseur
/// et de bon de réception (sans eux, un doublon n'est jamais refusé par la base).
/// </summary>
[Trait("Category", "SqlServer")]
public class SqlServerNumerotationDocumentsTests : IClassFixture<BaseJetableFixture>
{
    private readonly BaseJetableFixture _base;
    private readonly ITestOutputHelper _sortie;

    /// <summary>Base utilisée par les aides : la base partagée de la classe, sauf pour le test qui exige des compteurs réellement neufs (base à part).</summary>
    private BaseJetableFixture _cible;

    public SqlServerNumerotationDocumentsTests(BaseJetableFixture baseJetable, ITestOutputHelper sortie) { _base = baseJetable; _cible = baseJetable; _sortie = sortie; }

    private sealed class FauxTempData : ITempDataProvider
    {
        public IDictionary<string, object> LoadTempData(HttpContext context) => new Dictionary<string, object>();
        public void SaveTempData(HttpContext context, IDictionary<string, object> values) { }
    }

    private static (PageContext Contexte, TempDataDictionary Temp) Contexte()
    {
        var http = new DefaultHttpContext();
        var action = new ActionContext(http, new RouteData(), new Microsoft.AspNetCore.Mvc.Abstractions.ActionDescriptor());
        return (new PageContext(action), new TempDataDictionary(http, new FauxTempData()));
    }

    private async Task<(int ClientId, int FournisseurId, int ArticleId)> PreparerAsync()
    {
        using var db = _cible.NouveauContexte();
        var client = new Client { Code = "CLI-" + Guid.NewGuid().ToString("N")[..8], Nom = "Client SQL" };
        var fournisseur = new Fournisseur { Nom = "Fournisseur SQL " + Guid.NewGuid().ToString("N")[..5] };
        var article = new Article { Reference = "NDOC-" + Guid.NewGuid().ToString("N")[..8], Libelle = "Numérotation", Quantite = 100, PrixVenteHT = 1m, TauxTVA = 19m };
        db.Clients.Add(client); db.Fournisseurs.Add(fournisseur); db.Articles.Add(article);
        await db.SaveChangesAsync();
        return (client.Id, fournisseur.Id, article.ID);
    }

    private async Task<int> CompteurAsync(string type)
    {
        using var db = _cible.NouveauContexte();
        return (await db.SequencesDocument.AsNoTracking().FirstOrDefaultAsync(s => s.TypeDocument == type && s.Exercice == DateTime.Today.Year))?.DernierNumero ?? 0;
    }

    private async Task<IActionResult> CreerCommandeClientAsync(int clientId, int articleId)
    {
        var db = _cible.NouveauContexte();                                            // une session par requête, comme dans l'application
        var (contexte, temp) = Contexte();
        var page = new CreerCc(db, NullLogger<CreerCc>.Instance, new NumerotationService(db))
        {
            PageContext = contexte, TempData = temp,
            LignesJson = JsonSerializer.Serialize(new[] { new { articleId, quantite = 1, prixUnitaire = 1m } }),
            CommandeClient = new CommandeClient { ClientId = clientId, DateCommande = DateTime.Today }
        };
        var resultat = await page.OnPostAsync();
        foreach (var message in Erreurs(page).Messages) _messagesDePage.Add(message);
        return resultat;
    }

    /// <summary>Messages d'erreur affichés par les pages pendant les créations simultanées (collection sûre entre threads).</summary>
    private readonly System.Collections.Concurrent.ConcurrentBag<string> _messagesDePage = new();

    private async Task<IActionResult> CreerCommandeFournisseurAsync(int fournisseurId, int articleId)
    {
        var db = _cible.NouveauContexte();
        var (contexte, temp) = Contexte();
        var page = new CreerCf(db, new NumerotationService(db))
        {
            PageContext = contexte, TempData = temp,
            CommandeFournisseur = new CommandeFournisseur { FournisseurId = fournisseurId, DateCommande = DateTime.Today },
            LignesCommande = new List<LigneCommandeFournisseurViewModel> { new() { ArticleId = articleId, NomArticle = "A", Quantite = 1, PrixUnitaire = 1m, MontantLigne = 1m } }
        };
        var resultat = await page.OnPostAsync();
        foreach (var message in Erreurs(page).Messages) _messagesDePage.Add(message);
        return resultat;
    }

    [SqlServerFact]
    public async Task Des_creations_simultanees_de_commandes_donnent_des_numeros_distincts_et_consecutifs_meme_a_la_toute_premiere_creation_du_compteur()
    {
        using var baseNeuve = new BaseJetableFixture();                                // base à part : les compteurs CC et CF n'y existent vraiment pas
        baseNeuve.AssurerBase();
        _cible = baseNeuve;
        var (client, fournisseur, article) = await PreparerAsync();
        // Phase 1 : aucun compteur CC ni CF n'existe dans cette base (aucun autre test de la classe n'en crée) : la ligne est créée sous concurrence.
        Assert.Equal((0, 0), (await CompteurAsync("CC"), await CompteurAsync("CF")));
        await CreationsSimultaneesAsync(client, fournisseur, article);
        // Phase 2 : les compteurs existent maintenant.
        await CreationsSimultaneesAsync(client, fournisseur, article);
    }

    private async Task CreationsSimultaneesAsync(int client, int fournisseur, int article)
    {
        var avantCc = await CompteurAsync("CC");
        var avantCf = await CompteurAsync("CF");

        var depart = new TaskCompletionSource();
        var taches = new List<Task<IActionResult>>();
        for (int i = 0; i < 4; i++)
        {
            taches.Add(Task.Run(async () => { await depart.Task; return await CreerCommandeClientAsync(client, article); }));
            taches.Add(Task.Run(async () => { await depart.Task; return await CreerCommandeFournisseurAsync(fournisseur, article); }));
        }
        depart.SetResult();
        var resultats = await Task.WhenAll(taches);

        // Une création peut être la victime d'un interblocage SQL Server (observé ~1 fois sur 10 sur des compteurs neufs) : elle doit alors
        // afficher le message clair et ne rien enregistrer. Toute autre erreur, ou un résultat sans ce message, fait échouer le test.
        var victimes = resultats.Count(r => r is not RedirectToPageResult);
        _sortie.WriteLine($"[doc-a] créations réussies : {resultats.Length - victimes} sur {resultats.Length} ; victimes d'interblocage : {victimes}");
        Assert.All(_messagesDePage, m => Assert.Equal(GestionCommerciale.Helpers.ErreursSql.MessageInterblocage, m));
        Assert.Equal(victimes, _messagesDePage.Count);
        using var lecture = _cible.NouveauContexte();
        var annee = DateTime.Today.Year;
        var cc = (await lecture.CommandesClient.AsNoTracking().Where(c => c.ClientId == client).Select(c => c.NumeroCommande).ToListAsync()).OrderBy(n => n).ToList();
        var cf = (await lecture.CommandesFournisseur.AsNoTracking().Where(c => c.FournisseurId == fournisseur).Select(c => c.NumeroCommande).ToListAsync()).OrderBy(n => n).ToList();
        _sortie.WriteLine($"[doc-a] CC : {string.Join(", ", cc)} ; CF : {string.Join(", ", cf)}");
        cc = cc.Where(n => string.CompareOrdinal(n, $"CC-{annee}-{avantCc:D5}") > 0).ToList();       // seulement les créations de ce test
        cf = cf.Where(n => string.CompareOrdinal(n, $"CF-{annee}-{avantCf:D5}") > 0).ToList();
        // Les numéros des créations réussies sont distincts ET consécutifs (le numéro d'une victime est rendu : aucun trou, aucun doublon).
        Assert.Equal(Enumerable.Range(avantCc + 1, cc.Count).Select(n => $"CC-{annee}-{n:D5}"), cc);
        Assert.Equal(Enumerable.Range(avantCf + 1, cf.Count).Select(n => $"CF-{annee}-{n:D5}"), cf);
        Assert.Equal(4 + 4 - victimes, cc.Count + cf.Count);
        Assert.Equal((avantCc + cc.Count, avantCf + cf.Count), (await CompteurAsync("CC"), await CompteurAsync("CF")));
    }

    [SqlServerFact]
    public async Task Le_premier_numero_d_un_compteur_neuf_demande_simultanement_ne_provoque_ni_interblocage_ni_doublon()
    {
        _base.AssurerBase();
        // 25 compteurs neufs (types distincts), chacun demandé 6 fois en même temps, chaque demande dans sa propre transaction.
        for (int tour = 0; tour < 25; tour++)
        {
            var type = "T" + tour.ToString("D3");
            var depart = new TaskCompletionSource();
            var taches = Enumerable.Range(0, 6).Select(_ => Task.Run(async () =>
            {
                await depart.Task;
                using var db = _cible.NouveauContexte();
                await using var tx = await db.Database.BeginTransactionAsync();
                var numero = await new NumerotationService(db).ProchainNumeroAsync(type, new DateTime(2150, 6, 1));
                await tx.CommitAsync();
                return numero;
            })).ToList();
            depart.SetResult();

            var numeros = (await Task.WhenAll(taches)).OrderBy(n => n).ToArray();

            Assert.Equal(Enumerable.Range(1, 6).Select(n => $"{type}-2150-{n:D5}"), numeros);
        }
        _sortie.WriteLine("[doc-r] 25 tours x 6 demandes simultanées : aucun interblocage, aucun doublon");
    }

    // ------------------------------------------------------------------ victime d'un interblocage (erreur 1205) : message clair, rien d'enregistré

    /// <summary>Numérotation de test : prend d'abord un verrou sur une ligne donnée (en se déclarant victime préférée d'un interblocage), puis appelle le vrai service.</summary>
    private sealed class NumerotationVictime : GestionCommerciale.Services.Interface.INumerotationService
    {
        private readonly GestionCommerciale.Data.ApplicationDbContext _db;
        private readonly string _verrouSql;
        public NumerotationVictime(GestionCommerciale.Data.ApplicationDbContext db, string verrouSql) { _db = db; _verrouSql = verrouSql; }

        public async Task<string> ProchainNumeroAsync(string typeDocument, DateTime date)
        {
            await _db.Database.ExecuteSqlRawAsync("SET DEADLOCK_PRIORITY LOW;");
            await _db.Database.ExecuteSqlRawAsync(_verrouSql);                         // la page tient ce verrou...
            return await new NumerotationService(_db).ProchainNumeroAsync(typeDocument, date);   // ...puis attend le compteur tenu par l'autre session
        }
    }

    /// <summary>
    /// Provoque un VRAI interblocage entre la page (victime désignée) et une autre session : l'autre session tient le compteur du type,
    /// la page tient une ligne parent puis attend le compteur, l'autre session réclame alors la ligne parent. Retourne le résultat de la page.
    /// </summary>
    private async Task<(IActionResult Resultat, ModelStateErrors Erreurs)> ProvoquerInterblocageAsync(
        string typeCompteur, string verrouPageSql, string verrouAutreSql,
        Func<GestionCommerciale.Data.ApplicationDbContext, GestionCommerciale.Services.Interface.INumerotationService, Task<(IActionResult, ModelStateErrors)>> page)
    {
        var autreCompteurPret = new TaskCompletionSource();
        var autre = Task.Run(async () =>
        {
            using var db = _cible.NouveauContexte();
            await using var tx = await db.Database.BeginTransactionAsync();
            await db.Database.ExecuteSqlInterpolatedAsync($"UPDATE SequencesDocument SET DernierNumero = DernierNumero WHERE TypeDocument = {typeCompteur}");   // tient le compteur
            autreCompteurPret.SetResult();
            await Task.Delay(2000);                                                    // laisse la page prendre son verrou et se bloquer sur le compteur
            await db.Database.ExecuteSqlRawAsync(verrouAutreSql);                      // réclame la ligne tenue par la page : cycle, la page est la victime
            await tx.CommitAsync();
        });

        await autreCompteurPret.Task;
        using var dbPage = _cible.NouveauContexte();
        var resultat = await page(dbPage, new NumerotationVictime(dbPage, verrouPageSql));
        await autre;                                                                   // l'autre session doit avoir terminé normalement
        return resultat;
    }

    public sealed record ModelStateErrors(IReadOnlyList<string> Messages);

    private static ModelStateErrors Erreurs(PageModel page)
        => new(page.ModelState.Values.SelectMany(v => v.Errors).Select(e => e.ErrorMessage).ToList());

    [SqlServerFact]
    public async Task La_victime_d_un_interblocage_a_la_creation_d_une_commande_fournisseur_recoit_un_message_clair_et_ne_consomme_aucun_numero()
    {
        _base.AssurerBase();
        var (_, fournisseur, article) = await PreparerAsync();
        Assert.IsType<RedirectToPageResult>(await CreerCommandeFournisseurAsync(fournisseur, article));   // le compteur CF existe maintenant
        var compteurAvant = await CompteurAsync("CF");
        int cfAvant; using (var d = _cible.NouveauContexte()) cfAvant = await d.CommandesFournisseur.CountAsync();

        var (resultat, erreurs) = await ProvoquerInterblocageAsync("CF",
            $"UPDATE Fournisseurs SET Nom = Nom WHERE Id = {fournisseur}", $"UPDATE Fournisseurs SET Nom = Nom WHERE Id = {fournisseur}",
            async (db, numerotation) =>
            {
                var (contexte, temp) = Contexte();
                var page = new CreerCf(db, numerotation)
                {
                    PageContext = contexte, TempData = temp,
                    CommandeFournisseur = new CommandeFournisseur { FournisseurId = fournisseur, DateCommande = DateTime.Today },
                    LignesCommande = new List<LigneCommandeFournisseurViewModel> { new() { ArticleId = article, NomArticle = "A", Quantite = 1, PrixUnitaire = 1m, MontantLigne = 1m } }
                };
                return (await page.OnPostAsync(), Erreurs(page));
            });

        Assert.IsType<PageResult>(resultat);                                           // pas d'exception, pas de redirection
        Assert.Contains(GestionCommerciale.Helpers.ErreursSql.MessageInterblocage, erreurs.Messages);
        Assert.Equal(compteurAvant, await CompteurAsync("CF"));                        // le numéro pris est rendu
        using var lecture = _cible.NouveauContexte();
        Assert.Equal(cfAvant, await lecture.CommandesFournisseur.CountAsync());        // aucune commande enregistrée
    }

    [SqlServerFact]
    public async Task La_victime_d_un_interblocage_a_la_creation_d_une_commande_client_recoit_un_message_clair_et_ne_consomme_aucun_numero()
    {
        _base.AssurerBase();
        var (client, _, article) = await PreparerAsync();
        Assert.IsType<RedirectToPageResult>(await CreerCommandeClientAsync(client, article));            // le compteur CC existe maintenant
        var compteurAvant = await CompteurAsync("CC");
        int ccAvant; using (var d = _cible.NouveauContexte()) ccAvant = await d.CommandesClient.CountAsync();

        var (resultat, erreurs) = await ProvoquerInterblocageAsync("CC",
            $"UPDATE Clients SET Nom = Nom WHERE Id = {client}", $"UPDATE Clients SET Nom = Nom WHERE Id = {client}",
            async (db, numerotation) =>
            {
                var (contexte, temp) = Contexte();
                var page = new CreerCc(db, NullLogger<CreerCc>.Instance, numerotation)
                {
                    PageContext = contexte, TempData = temp,
                    LignesJson = JsonSerializer.Serialize(new[] { new { articleId = article, quantite = 1, prixUnitaire = 1m } }),
                    CommandeClient = new CommandeClient { ClientId = client, DateCommande = DateTime.Today }
                };
                return (await page.OnPostAsync(), Erreurs(page));
            });

        Assert.IsType<PageResult>(resultat);
        Assert.Contains(GestionCommerciale.Helpers.ErreursSql.MessageInterblocage, erreurs.Messages);
        Assert.Equal(compteurAvant, await CompteurAsync("CC"));
        using var lecture = _cible.NouveauContexte();
        Assert.Equal(ccAvant, await lecture.CommandesClient.CountAsync());
    }

    [SqlServerFact]
    public async Task Des_numeros_de_types_differents_demandes_simultanement_sur_des_compteurs_neufs_ne_provoquent_aucun_interblocage()
    {
        _base.AssurerBase();
        // 60 tours : trois types différents (A, B, C), chacun demandé 3 fois en même temps, sur des compteurs qui n'existent pas encore.
        // Chaque demande est dans sa propre transaction, comme les pages (numéro, puis insertion du document, puis validation).
        var echecs = new List<string>();
        for (int tour = 0; tour < 60; tour++)
        {
            var depart = new TaskCompletionSource();
            var taches = new List<Task<(string Type, string? Numero, string? Erreur)>>();
            foreach (var lettre in new[] { "A", "B", "C" })
                for (int k = 0; k < 3; k++)
                {
                    var type = lettre + tour.ToString("D3");
                    taches.Add(Task.Run(async () =>
                    {
                        await depart.Task;
                        try
                        {
                            using var db = _cible.NouveauContexte();
                            await using var tx = await db.Database.BeginTransactionAsync();
                            var numero = await new NumerotationService(db).ProchainNumeroAsync(type, new DateTime(2160, 6, 1));
                            await db.Database.ExecuteSqlInterpolatedAsync($"UPDATE SequencesDocument SET DernierNumero = DernierNumero WHERE TypeDocument = {type} AND Exercice = 2160");   // « travail » dans la transaction
                            await tx.CommitAsync();
                            return (type, (string?)numero, (string?)null);
                        }
                        catch (Exception e) { return (type, null, e.Message); }
                    }));
                }
            depart.SetResult();
            var resultats = await Task.WhenAll(taches);
            echecs.AddRange(resultats.Where(r => r.Erreur != null).Select(r => r.Type + " : " + r.Erreur));
            foreach (var groupe in resultats.Where(r => r.Erreur == null).GroupBy(r => r.Type))
                Assert.Equal(groupe.Count(), groupe.Select(r => r.Numero).Distinct().Count());                    // jamais de doublon
        }
        _sortie.WriteLine($"[doc-x] {echecs.Count} échec(s) sur 540 demandes");
        Assert.Empty(echecs.Take(3));
    }

    [SqlServerFact]
    public async Task La_colonne_NumeroCommande_des_commandes_fournisseur_est_en_nvarchar_30_et_non_plus_nvarchar_max()
    {
        _base.AssurerBase();
        using var db = _cible.NouveauContexte();

        var longueur = await db.Database.SqlQuery<int>($"SELECT CAST(max_length AS int) AS Value FROM sys.columns WHERE object_id = OBJECT_ID('CommandesFournisseur') AND name = 'NumeroCommande'").SingleAsync();

        Assert.Equal(60, longueur);                                                  // nvarchar(30) = 60 octets ; nvarchar(max) donnerait -1
    }

    [SqlServerFact]
    public async Task Un_numero_de_commande_fournisseur_en_double_est_refuse_par_la_base()
    {
        _base.AssurerBase();
        var (_, fournisseur, _) = await PreparerAsync();
        var numero = "CF-DOUBLON-" + Guid.NewGuid().ToString("N")[..6];
        using (var db = _cible.NouveauContexte())
        {
            db.CommandesFournisseur.Add(new CommandeFournisseur { NumeroCommande = numero, FournisseurId = fournisseur, Statut = StatutCommande.EnAttente });
            await db.SaveChangesAsync();
        }

        using var autre = _cible.NouveauContexte();
        autre.CommandesFournisseur.Add(new CommandeFournisseur { NumeroCommande = numero, FournisseurId = fournisseur, Statut = StatutCommande.EnAttente });
        var exception = await Assert.ThrowsAsync<DbUpdateException>(() => autre.SaveChangesAsync());

        var sql = BaseJetableFixture.ExtraireSqlException(exception);
        _sortie.WriteLine($"[doc-b] erreur SQL {sql?.Number} : {sql?.Message}");
        Assert.True(sql?.Number is 2601 or 2627);                                     // violation d'index unique
    }

    // ------------------------------------------------------------------ la migration elle-même, sur des bases jetables séparées

    private const string MigrationPrecedente = "20261120231803_S10Facturation";

    /// <summary>
    /// Crée une base jetable à la migration PRÉCÉDENTE, y insère des données par EF (le schéma d'avant n'a ni index ni limite de longueur),
    /// puis applique la migration du lot 2. Retourne le message d'erreur si elle échoue, null si elle réussit. La base est supprimée ensuite.
    /// </summary>
    private async Task<(string? Erreur, bool IndexPresent, int LongueurColonne)> MigrerAsync(Action<GestionCommerciale.Data.ApplicationDbContext> inserer)
    {
        using var fx = new BaseJetableFixture();
        BaseJetableFixture.ControlerCible(fx.ChaineConnexion);
        try
        {
            using (var db = fx.NouveauContexte())
            {
                await Microsoft.EntityFrameworkCore.Infrastructure.AccessorExtensions.GetService<Microsoft.EntityFrameworkCore.Migrations.IMigrator>(db).MigrateAsync(MigrationPrecedente);
                var fournisseur = new Fournisseur { Nom = "Fournisseur migration" };
                db.Fournisseurs.Add(fournisseur);
                await db.SaveChangesAsync();
                inserer(db);
                await db.SaveChangesAsync();
            }
            string? erreur = null;
            using (var db = fx.NouveauContexte())
            {
                try { await db.Database.MigrateAsync(); }
                catch (Exception e) { erreur = (BaseJetableFixture.ExtraireSqlException(e)?.Message) ?? e.Message; }
            }
            using (var db = fx.NouveauContexte())
            {
                var index = await db.Database.SqlQuery<int>($"SELECT COUNT(*) AS Value FROM sys.indexes WHERE name = 'IX_CommandesFournisseur_NumeroCommande' AND is_unique = 1").SingleAsync();
                var longueur = await db.Database.SqlQuery<int>($"SELECT CAST(max_length AS int) AS Value FROM sys.columns WHERE object_id = OBJECT_ID('CommandesFournisseur') AND name = 'NumeroCommande'").SingleAsync();
                return (erreur, index == 1, longueur);
            }
        }
        finally
        {
            Microsoft.Data.SqlClient.SqlConnection.ClearAllPools();
            using var db = fx.NouveauContexte();
            await db.Database.EnsureDeletedAsync();
        }
    }

    [SqlServerFact]
    public async Task La_migration_du_lot_2_s_applique_sur_une_base_propre_avec_des_numeros_existants_aux_anciens_formats()
    {
        var (erreur, index, longueur) = await MigrerAsync(db =>
        {
            var f = db.Fournisseurs.AsNoTracking().First().Id;
            db.CommandesFournisseur.Add(new CommandeFournisseur { NumeroCommande = "CF2026000001", FournisseurId = f, Statut = StatutCommande.EnAttente });
            db.CommandesFournisseur.Add(new CommandeFournisseur { NumeroCommande = "CF-2026-00002", FournisseurId = f, Statut = StatutCommande.EnAttente });
        });

        _sortie.WriteLine($"[doc-m] erreur : {erreur ?? "aucune"} ; index unique : {index} ; longueur colonne : {longueur}");
        Assert.Null(erreur);
        Assert.True(index);
        Assert.Equal(60, longueur);                                                  // nvarchar(30)
    }

    [SqlServerFact]
    public async Task La_migration_du_lot_2_refuse_avec_un_message_clair_un_numero_de_commande_fournisseur_trop_long_et_ne_modifie_rien()
    {
        var (erreur, index, longueur) = await MigrerAsync(db =>
        {
            var f = db.Fournisseurs.AsNoTracking().First().Id;
            db.CommandesFournisseur.Add(new CommandeFournisseur { NumeroCommande = new string('X', 40), FournisseurId = f, Statut = StatutCommande.EnAttente });
        });

        Assert.Contains("depasse 30 caracteres", erreur);
        Assert.False(index);
        Assert.Equal(-1, longueur);                                                  // toujours nvarchar(max) : transaction annulée
    }

    [SqlServerFact]
    public async Task La_migration_du_lot_2_refuse_avec_un_message_clair_des_doublons_de_numero_de_commande_fournisseur()
    {
        var (erreur, index, _) = await MigrerAsync(db =>
        {
            var f = db.Fournisseurs.AsNoTracking().First().Id;
            db.CommandesFournisseur.Add(new CommandeFournisseur { NumeroCommande = "CF-DUP", FournisseurId = f, Statut = StatutCommande.EnAttente });
            db.CommandesFournisseur.Add(new CommandeFournisseur { NumeroCommande = "CF-DUP", FournisseurId = f, Statut = StatutCommande.EnAttente });
        });

        Assert.Contains("meme numero", erreur);
        Assert.False(index);
    }

    [SqlServerFact]
    public async Task La_migration_du_lot_2_refuse_avec_un_message_clair_des_doublons_de_numero_interne_de_bon_de_reception()
    {
        var (erreur, index, _) = await MigrerAsync(db =>
        {
            var f = db.Fournisseurs.AsNoTracking().First().Id;
            var commande = new CommandeFournisseur { NumeroCommande = "CF-BR-1", FournisseurId = f, Statut = StatutCommande.Confirmee };
            db.CommandesFournisseur.Add(commande);
            db.SaveChanges();
            db.BonsReception.Add(new BonReception { NumeroInterne = "BR-DUP", FournisseurId = f, CommandeFournisseurId = commande.Id, DateReception = DateTime.Today, Statut = StatutBonReception.Brouillon, CreatedBy = "test" });
            db.BonsReception.Add(new BonReception { NumeroInterne = "BR-DUP", FournisseurId = f, CommandeFournisseurId = commande.Id, DateReception = DateTime.Today, Statut = StatutBonReception.Brouillon, CreatedBy = "test" });
        });

        Assert.Contains("meme numero interne", erreur);
        Assert.False(index);
    }

    [SqlServerFact]
    public async Task Un_numero_interne_de_bon_de_reception_en_double_est_refuse_par_la_base()
    {
        _base.AssurerBase();
        var (_, fournisseur, _) = await PreparerAsync();
        var numero = "BR-DOUBLON-" + Guid.NewGuid().ToString("N")[..6];
        int commandeId;
        using (var db = _cible.NouveauContexte())
        {
            var commande = new CommandeFournisseur { NumeroCommande = "CF-BRD-" + Guid.NewGuid().ToString("N")[..6], FournisseurId = fournisseur, Statut = StatutCommande.Confirmee };
            db.CommandesFournisseur.Add(commande);
            await db.SaveChangesAsync();
            commandeId = commande.Id;
            db.BonsReception.Add(new BonReception { NumeroInterne = numero, FournisseurId = fournisseur, CommandeFournisseurId = commandeId, DateReception = DateTime.Today, Statut = StatutBonReception.Brouillon, CreatedBy = "test" });
            await db.SaveChangesAsync();
        }

        using var autre = _cible.NouveauContexte();
        autre.BonsReception.Add(new BonReception { NumeroInterne = numero, FournisseurId = fournisseur, CommandeFournisseurId = commandeId, DateReception = DateTime.Today, Statut = StatutBonReception.Brouillon, CreatedBy = "test" });
        var exception = await Assert.ThrowsAsync<DbUpdateException>(() => autre.SaveChangesAsync());

        var sql = BaseJetableFixture.ExtraireSqlException(exception);
        Assert.True(sql?.Number is 2601 or 2627);
    }
}
