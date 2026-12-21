using GestionCommerciale.Data;
using GestionCommerciale.Enums;
using GestionCommerciale.Helpers;
using GestionCommerciale.Models;
using GestionCommerciale.Services;
using GestionCommerciale.Services.Interface;
using Microsoft.EntityFrameworkCore;
using Xunit.Abstractions;

namespace GestionCommerciale.Tests;

/// <summary>
/// Passage à PostgreSQL, lot 4 (reconnaissance des erreurs) : sur un VRAI PostgreSQL (base jetable), seulement avec GC_TESTS_POSTGRES=1.
/// Chaque test provoque la vraie erreur de la base au pire moment (une autre session agit entre le contrôle du service et
/// l'enregistrement, grâce à l'intercepteur) et vérifie que l'utilisateur reçoit le message métier, sans exception non traitée.
/// Portage des courses SQL Server S4a, S5a, S6g, S2 et « deux factures simultanées », plus T5 et T12 de docs/ETUDE-POSTGRESQL.md.
/// </summary>
[Trait("Category", "Postgres")]
public class PostgresErreursTests : IClassFixture<BasePostgresJetableFixture>
{
    private readonly BasePostgresJetableFixture _base;
    private readonly ITestOutputHelper _sortie;

    public PostgresErreursTests(BasePostgresJetableFixture baseJetable, ITestOutputHelper sortie)
    {
        _base = baseJetable;
        _sortie = sortie;
        _base.AssurerBase();
    }

    private static string Unique(string prefixe) => prefixe + "-" + Guid.NewGuid().ToString("N")[..10];

    private static Article Saisie(string reference, string? codeBarre = null) => new()
    {
        Reference = reference, Libelle = "Course", Unite = "Pièce", TauxTVA = 19m, EstActif = true, CodeBarre = codeBarre
    };

    private static void UneErreurSurLeChamp(ResultatArticle resultat, string champ, string message)
    {
        Assert.False(resultat.Succes);
        var erreur = Assert.Single(resultat.Erreurs);
        Assert.Equal(champ, erreur.Champ);
        Assert.Equal(message, erreur.Message);
    }

    private async Task<int> CompterArticlesAsync(string reference)
    {
        using var contexte = _base.NouveauContexte();
        return await contexte.Articles.CountAsync(a => a.Reference == reference);
    }

    // E1 (S4a) — Doublon de référence arrivé entre le contrôle et l'enregistrement.
    [PostgresFact]
    public async Task E1_creation_doublon_de_reference_simultane_donne_une_erreur_sur_Reference()
    {
        var reference = Unique("E1");
        var course = new ActionAvantEnregistrement();
        using (var contexte = _base.NouveauContexte(course))
        {
            course.Action = async () =>
            {
                using var autre = _base.NouveauContexte();
                autre.Articles.Add(new Article { Reference = reference, Libelle = "Arrivé en premier" });
                await autre.SaveChangesAsync();
            };

            var resultat = await new ArticleService(contexte).CreerAsync(Saisie(reference));

            UneErreurSurLeChamp(resultat, "Reference", "Cette référence existe déjà.");
        }
        Assert.Equal(1, await CompterArticlesAsync(reference));
    }

    // E2 (S6g) — Doublon de code-barres arrivé entre le contrôle et l'enregistrement.
    [PostgresFact]
    public async Task E2_creation_doublon_de_code_barres_simultane_donne_une_erreur_sur_CodeBarre()
    {
        var reference = Unique("E2");
        var codeBarre = Unique("619");
        var course = new ActionAvantEnregistrement();
        using (var contexte = _base.NouveauContexte(course))
        {
            course.Action = async () =>
            {
                using var autre = _base.NouveauContexte();
                autre.Articles.Add(new Article { Reference = Unique("E2-AUTRE"), Libelle = "Arrivé en premier", CodeBarre = codeBarre });
                await autre.SaveChangesAsync();
            };

            var resultat = await new ArticleService(contexte).CreerAsync(Saisie(reference, codeBarre));

            UneErreurSurLeChamp(resultat, "CodeBarre", "Ce code-barres existe déjà.");
        }
        Assert.Equal(0, await CompterArticlesAsync(reference));
    }

    // E3 (S5a) — Catégorie supprimée entre le contrôle et l'enregistrement : clé étrangère.
    [PostgresFact]
    public async Task E3_categorie_supprimee_entre_le_controle_et_l_enregistrement_donne_une_erreur_sur_CategoryId()
    {
        int categorieId;
        using (var db = _base.NouveauContexte())
        {
            var categorie = new Category { Code = Unique("C"), Name = Unique("Cat") };
            db.Categories.Add(categorie);
            await db.SaveChangesAsync();
            categorieId = categorie.Id;
        }

        var reference = Unique("E3");
        var course = new ActionAvantEnregistrement();
        using (var contexte = _base.NouveauContexte(course))
        {
            course.Action = async () =>
            {
                using var autre = _base.NouveauContexte();
                autre.Categories.Remove(await autre.Categories.SingleAsync(c => c.Id == categorieId));
                await autre.SaveChangesAsync();
            };
            var saisie = Saisie(reference);
            saisie.CategoryId = categorieId;

            var resultat = await new ArticleService(contexte).CreerAsync(saisie);

            UneErreurSurLeChamp(resultat, "CategoryId", "Catégorie introuvable.");
        }
        Assert.Equal(0, await CompterArticlesAsync(reference));
    }

    // E4 (S2) — Une violation de clé primaire n'est PAS prise pour un doublon de référence ou de code-barres.
    [PostgresFact]
    public async Task E4_une_violation_de_cle_primaire_n_est_pas_prise_pour_un_doublon_de_reference()
    {
        int id;
        using (var db = _base.NouveauContexte())
        {
            var article = new Article { Reference = Unique("E4"), Libelle = "Existant" };
            db.Articles.Add(article);
            await db.SaveChangesAsync();
            id = article.ID;
        }

        using var autre = _base.NouveauContexte();
        autre.Articles.Add(new Article { ID = id, Reference = Unique("E4-AUTRE"), Libelle = "Même identifiant" });
        var erreur = await Assert.ThrowsAsync<DbUpdateException>(() => autre.SaveChangesAsync());

        Assert.Equal("23505", BasePostgresJetableFixture.ExtrairePostgresException(erreur)?.SqlState);
        Assert.Null(ArticleService.ChampEnViolationIndexUnique(erreur));
        Assert.False(ClientService.EstViolationCleEtrangere(erreur));
    }

    // E5 (T5) — Deux factures pour le même BL : la seconde, enregistrée après la première, reçoit le message métier.
    [PostgresFact]
    public async Task E5_une_seconde_facture_du_meme_bl_creee_entre_le_controle_et_l_enregistrement_donne_le_message_metier()
    {
        var (clientId, articleId) = await PreparerClientEtArticleAsync();
        int blId;
        using (var db = _base.NouveauContexte()) blId = await InsererBlValideAsync(db, clientId, articleId, 2);

        var course = new ActionAvantEnregistrement();
        using var contexte = _base.NouveauContexte(course);
        course.Action = async () =>
        {
            using var autre = _base.NouveauContexte();
            await new FactureService(autre, new NumerotationService(autre)).CreerDepuisBonLivraisonAsync(blId);
        };

        var erreur = await Assert.ThrowsAsync<InvalidOperationException>(
            () => new FactureService(contexte, new NumerotationService(contexte)).CreerDepuisBonLivraisonAsync(blId).WaitAsync(TimeSpan.FromSeconds(30)));

        _sortie.WriteLine($"[E5] {erreur.Message}");
        Assert.Contains("déjà facturé", erreur.Message);
        using var lecture = _base.NouveauContexte();
        Assert.Equal(1, await lecture.FacturesBonsLivraison.CountAsync(l => l.BonLivraisonId == blId && l.Actif));
    }

    // E6 — Numéro de BL pris par une autre création entre le contrôle du numéro et l'enregistrement : message métier, rien n'est créé.
    // L'autre BL porte sur une AUTRE commande : la nôtre est verrouillée (FOR UPDATE) jusqu'à la fin de notre transaction.
    [PostgresFact]
    public async Task E6_un_numero_de_bl_pris_entre_le_controle_et_l_enregistrement_donne_le_message_metier()
    {
        var numero = Unique("BL-E6");
        var (commandeId, ligneId) = await PreparerCommandeAsync(quantite: 10);
        var (autreCommandeId, autreLigneId) = await PreparerCommandeAsync(quantite: 10);

        var course = new ActionAvantEnregistrement();
        using var contexte = _base.NouveauContexte(course);
        course.Action = async () =>
        {
            using var autre = _base.NouveauContexte();
            var (blAutre, erreurAutre) = await new BonLivraisonService(autre, new StockService(autre)).CreerBrouillonAsync(
                autreCommandeId, DateTime.Today, null, new (int?, int)[] { (autreLigneId, 2) }, () => Task.FromResult(numero));
            Assert.Null(erreurAutre);
        };

        var (bl, erreur) = await new BonLivraisonService(contexte, new StockService(contexte)).CreerBrouillonAsync(
            commandeId, DateTime.Today, null, new (int?, int)[] { (ligneId, 2) }, () => Task.FromResult(numero)).WaitAsync(TimeSpan.FromSeconds(30));

        Assert.Null(bl);
        Assert.Contains($"Le numéro de bon de livraison {numero} est déjà utilisé", erreur);
        using var lecture = _base.NouveauContexte();
        Assert.Equal(1, await lecture.BonsLivraison.CountAsync(b => b.Numero == numero));
        Assert.Equal(0, await lecture.LignesBonLivraison.CountAsync(l => l.LigneCommandeClientId == ligneId));
    }

    // E7 — Code client pris par un autre utilisateur au moment de l'enregistrement : le service réessaie avec le code suivant.
    [PostgresFact]
    public async Task E7_un_code_client_pris_entre_le_calcul_et_l_enregistrement_est_remplace_par_le_suivant()
    {
        var course = new ActionAvantEnregistrement();
        using var contexte = _base.NouveauContexte(course);
        string? codePris = null;
        course.Action = async () =>
        {
            codePris = contexte.ChangeTracker.Entries<Client>().Single().Entity.Code;
            using var autre = _base.NouveauContexte();
            autre.Clients.Add(new Client { Code = codePris, Nom = "Arrivé en premier" });
            await autre.SaveChangesAsync();
        };

        var client = new Client { Nom = Unique("Client E7"), TypeClient = TypeClient.Particulier };
        var resultat = await new ClientService(contexte).CreerAsync(client);

        _sortie.WriteLine($"[E7] code pris : {codePris} ; code obtenu : {client.Code}");
        Assert.True(resultat.Succes, string.Join(" ; ", resultat.Erreurs.Select(e => e.Message)));
        Assert.NotNull(codePris);
        Assert.NotEqual(codePris, client.Code);
    }

    // E8 (T12) — Une commande créée entre le contrôle et la suppression : la base refuse, message métier, client conservé.
    [PostgresFact]
    public async Task E8_supprimer_un_client_qui_recoit_une_commande_au_meme_moment_est_refuse_avec_le_message_metier()
    {
        int clientId; string code;
        using (var db = _base.NouveauContexte())
        {
            var c = new Client { Code = Unique("CLI"), Nom = "Client E8" };
            db.Clients.Add(c);
            await db.SaveChangesAsync();
            clientId = c.Id; code = c.Code;
        }

        var course = new ActionAvantEnregistrement();
        using var contexte = _base.NouveauContexte(course);
        course.Action = async () =>
        {
            using var autre = _base.NouveauContexte();
            autre.CommandesClient.Add(new CommandeClient { NumeroCommande = Unique("CC-E8"), ClientId = clientId, Statut = StatutCommande.EnAttente });
            await autre.SaveChangesAsync();
        };

        var resultat = await new ClientService(contexte).SupprimerAsync(clientId);

        Assert.False(resultat.Succes);
        Assert.Equal(ClientService.MessageSuppressionRefusee(code), Assert.Single(resultat.Erreurs).Message);
        using var lecture = _base.NouveauContexte();
        Assert.True(await lecture.Clients.AnyAsync(c => c.Id == clientId));
    }

    // E9 — Un vrai interblocage PostgreSQL est reconnu (message « recommencez » des pages de création).
    [PostgresFact]
    public async Task E9_un_interblocage_reel_est_reconnu()
    {
        int a, b;
        using (var db = _base.NouveauContexte())
        {
            var x = new Article { Reference = Unique("E9A"), Libelle = "A" };
            var y = new Article { Reference = Unique("E9B"), Libelle = "B" };
            db.Articles.AddRange(x, y);
            await db.SaveChangesAsync();
            a = x.ID; b = y.ID;
        }

        using var s1 = _base.NouveauContexte();
        using var s2 = _base.NouveauContexte();
        await using var t1 = await s1.Database.BeginTransactionAsync();
        await using var t2 = await s2.Database.BeginTransactionAsync();
        await s1.Database.ExecuteSqlInterpolatedAsync($@"UPDATE ""Articles"" SET ""Quantite"" = ""Quantite"" + 1 WHERE ""ID"" = {a}");
        await s2.Database.ExecuteSqlInterpolatedAsync($@"UPDATE ""Articles"" SET ""Quantite"" = ""Quantite"" + 1 WHERE ""ID"" = {b}");

        async Task<Exception?> Croiser(ApplicationDbContext s, int id)
        {
            try { await s.Database.ExecuteSqlInterpolatedAsync($@"UPDATE ""Articles"" SET ""Quantite"" = ""Quantite"" + 1 WHERE ""ID"" = {id}"); return null; }
            catch (Exception e) { return e; }
        }
        var k1 = Task.Run(() => Croiser(s1, b));          // attend s2
        await Task.Delay(300);
        var k2 = Task.Run(() => Croiser(s2, a));          // attend s1 : interblocage, PostgreSQL en annule un
        var erreurs = (await Task.WhenAll(k1, k2).WaitAsync(TimeSpan.FromSeconds(30))).Where(e => e != null).ToList();

        var victime = Assert.Single(erreurs);
        _sortie.WriteLine($"[E9] {victime!.Message}");
        Assert.True(ErreursSql.EstInterblocage(victime));
        Assert.False(ErreursSql.EstInterblocage(new InvalidOperationException("autre erreur")));
    }

    // ------------------------------------------------------------------ préparation

    private async Task<(int Client, int Article)> PreparerClientEtArticleAsync()
    {
        using var db = _base.NouveauContexte();
        if (!await db.ParametresSociete.AnyAsync())
        {
            db.ParametresSociete.Add(new ParametresSociete { RaisonSociale = "Société test", MatriculeFiscale = "MF-TEST", Adresse = "Adresse de test", TimbreFiscal = 1.000m, TauxFodec = 1m, RetenueActive = false });
            await db.SaveChangesAsync();
        }
        var client = new Client { Code = Unique("CLI"), Nom = "Client PG", ModeFacturation = ModeFacturation.EnCompte, DelaiPaiement = 30 };
        var article = new Article { Reference = Unique("FPG"), Libelle = "Article PG", Quantite = 100, PrixVenteHT = 10m, TauxTVA = 19m };
        db.Clients.Add(client);
        db.Articles.Add(article);
        await db.SaveChangesAsync();
        return (client.Id, article.ID);
    }

    private static async Task<int> InsererBlValideAsync(ApplicationDbContext db, int clientId, int articleId, int quantite)
    {
        var commande = new CommandeClient { NumeroCommande = Unique("CC-PG"), ClientId = clientId, Statut = StatutCommande.Confirmee, TauxRemiseGlobale = 0m };
        commande.LignesCommande.Add(new LigneCommandeClient { ArticleId = articleId, Quantite = quantite, TauxTVA = 19m, PrixUnitaire = 10m });
        commande.RecalculerTotaux();
        db.CommandesClient.Add(commande);
        await db.SaveChangesAsync();
        var bl = new BonLivraison
        {
            Numero = Unique("BL-PG"), ClientId = clientId, CommandeClientId = commande.Id, Statut = StatutBonLivraison.Valide, Date = DateTime.Today
        };
        bl.Lignes.Add(new LigneBonLivraison { ArticleId = articleId, LigneCommandeClientId = commande.LignesCommande.Single().Id, Quantite = quantite, PrixUnitaire = 10m });
        db.BonsLivraison.Add(bl);
        await db.SaveChangesAsync();
        return bl.ID;
    }

    private async Task<(int CommandeId, int LigneId)> PreparerCommandeAsync(int quantite)
    {
        var (clientId, articleId) = await PreparerClientEtArticleAsync();
        using var db = _base.NouveauContexte();
        var commande = new CommandeClient { NumeroCommande = Unique("CC-PG"), ClientId = clientId, Statut = StatutCommande.Confirmee };
        commande.LignesCommande.Add(new LigneCommandeClient { ArticleId = articleId, Quantite = quantite, PrixUnitaire = 10m, TauxTVA = 19m });
        commande.RecalculerTotaux();
        db.CommandesClient.Add(commande);
        await db.SaveChangesAsync();
        return (commande.Id, commande.LignesCommande.Single().Id);
    }
}
