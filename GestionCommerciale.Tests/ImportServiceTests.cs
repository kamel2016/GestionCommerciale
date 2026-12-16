using ClosedXML.Excel;
using GestionCommerciale.Data;
using GestionCommerciale.Models;
using GestionCommerciale.Services;
using Microsoft.EntityFrameworkCore;

namespace GestionCommerciale.Tests;

internal static class ClasseurDeTest
{
    /// <summary>Classeur en mémoire : la première ligne est l'en-tête.</summary>
    public static MemoryStream Creer(params object?[][] lignes)
    {
        using var classeur = new XLWorkbook();
        var feuille = classeur.AddWorksheet("Données");
        for (var l = 0; l < lignes.Length; l++)
            for (var c = 0; c < lignes[l].Length; c++)
                feuille.Cell(l + 1, c + 1).Value = XLCellValue.FromObject(lignes[l][c]);
        var flux = new MemoryStream();
        classeur.SaveAs(flux);
        flux.Position = 0;
        return flux;
    }

    public static ImportService Service(ApplicationDbContext db) => new(db, new ArticleService(db), new ClientService(db), new StockService(db));
}

/// <summary>S16 : import Excel (tout ou rien, doublons ignorés, simulation sans écriture, stock d'ouverture tracé).</summary>
public class ImportServiceTests : ArticleTestBase
{
    private static readonly object?[] EnteteArticles = { "Reference", "Libelle", "CodeBarre", "Categorie", "PrixAchatHT", "PrixVenteHT", "PrixVenteTTC", "TauxTVA", "Fodec", "Unite", "Quantite", "StockMin" };

    private Task<ResultatImport> ArticlesAsync(bool simulation, params object?[][] lignes)
        => ClasseurDeTest.Service(Db).ImporterAsync(TypeImport.Articles, ClasseurDeTest.Creer(new[] { EnteteArticles }.Concat(lignes).ToArray()), simulation);

    private static object?[] Ligne(string reference, object? quantite = null, object? tva = null, string? codeBarre = null, string? categorie = null)
        => new object?[] { reference, "Article " + reference, codeBarre, categorie, "10,500", 15, "17,850", tva ?? 19, "Non", null, quantite, 2 };

    [Fact]
    public async Task La_simulation_annonce_les_creations_sans_rien_ecrire()
    {
        var r = await ArticlesAsync(true, Ligne("A1", 5), Ligne("A2"));

        Assert.True(r.Reussi);
        Assert.Equal(2, r.Crees);
        using var s = AutreSession();
        Assert.Equal((0, 0), (await s.Articles.CountAsync(), await s.MouvementsStock.CountAsync()));
    }

    [Fact]
    public async Task L_import_cree_l_article_avec_son_stock_d_ouverture_et_son_cout()
    {
        var r = await ArticlesAsync(false, Ligne("A1", 5, codeBarre: "0012345"), Ligne("A2"));

        Assert.True(r.Reussi, string.Join(" ; ", r.Lignes.Select(l => l.Message)));
        using var s = AutreSession();
        var a = await s.Articles.SingleAsync(x => x.Reference == "A1");
        Assert.Equal((5, 10.500m, 15m, 17.850m, "0012345", "Pièce", 2), (a.Quantite, a.CMUP, a.PrixVenteHT, a.PrixVenteTTC, a.CodeBarre, a.Unite, a.StockMin));
        var m = await s.MouvementsStock.SingleAsync();
        Assert.Equal((a.ID, 5, 0, 5), (m.ArticleId, m.Quantite, m.QuantiteAvant, m.QuantiteApres));
        Assert.Contains("ouverture", m.Commentaire);
        Assert.Null((await s.Articles.SingleAsync(x => x.Reference == "A2")).CodeBarre);
    }

    [Theory]
    [InlineData("0,19")]
    [InlineData("abc")]
    [InlineData("250")]
    public async Task Une_ligne_en_erreur_annule_tout_le_fichier(string tva)
    {
        var r = await ArticlesAsync(false, Ligne("A1", 5), Ligne("A2", tva: tva));

        Assert.False(r.Reussi);
        Assert.Equal(3, r.Lignes.Single(l => l.Statut == StatutLigne.Erreur).Numero);
        using var s = AutreSession();
        Assert.Equal((0, 0), (await s.Articles.CountAsync(), await s.MouvementsStock.CountAsync()));
    }

    [Fact]
    public async Task Les_doublons_sont_ignores_et_signales_y_compris_dans_le_fichier()
    {
        await ArticlesAsync(false, Ligne("A1", 5));

        var r = await ArticlesAsync(false, Ligne(" a1 ", 99), Ligne("A2"), Ligne("A2"));

        Assert.True(r.Reussi);
        Assert.Equal((1, 2), (r.Crees, r.Ignores));
        using var s = AutreSession();
        Assert.Equal(5, (await s.Articles.SingleAsync(x => x.Reference == "A1")).Quantite);
    }

    [Fact]
    public async Task Une_categorie_inconnue_ou_un_code_barre_deja_pris_sont_des_erreurs()
    {
        var r = await ArticlesAsync(false, Ligne("A1", codeBarre: "777"), Ligne("A2", codeBarre: "777"), Ligne("A3", categorie: "Inexistante"));

        Assert.Equal(new[] { 3, 4 }, r.Lignes.Where(l => l.Statut == StatutLigne.Erreur).Select(l => l.Numero));
    }

    [Theory]
    [InlineData("Reference")]          // colonne obligatoire absente
    [InlineData("Reference,Libelle,PrixVenteHT,PrixVenteTTC,TauxTVA,Prix")]   // colonne inconnue
    public async Task Un_en_tete_incorrect_est_refuse(string entete)
    {
        var r = await ClasseurDeTest.Service(Db).ImporterAsync(TypeImport.Articles, ClasseurDeTest.Creer(entete.Split(',').Cast<object?>().ToArray(), new object?[] { "X" }), false);

        Assert.False(r.Reussi);
        Assert.NotNull(r.ErreurFichier);
    }

    [Fact]
    public async Task Un_fichier_qui_n_est_pas_un_classeur_est_refuse()
    {
        var r = await ClasseurDeTest.Service(Db).ImporterAsync(TypeImport.Clients, new MemoryStream(new byte[] { 1, 2, 3 }), false);

        Assert.NotNull(r.ErreurFichier);
    }

    [Fact]
    public async Task Les_clients_recoivent_un_code_et_les_doublons_de_nom_ou_de_matricule_sont_ignores()
    {
        var fichier = ClasseurDeTest.Creer(
            new object?[] { "Nom", "ModeFacturation", "TypeClient", "MatriculeFiscale", "PlafondCredit", "DelaiPaiement" },
            new object?[] { "Alpha", "En compte", "Société", "111/A", "1 000,5", 30 },
            new object?[] { "Beta", "Passager", null, null, null, null },
            new object?[] { "ALPHA ", "Passager", null, null, null, null },
            new object?[] { "Gamma", "Passager", null, "111/a", null, null });

        var r = await ClasseurDeTest.Service(Db).ImporterAsync(TypeImport.Clients, fichier, false);

        Assert.True(r.Reussi, string.Join(" ; ", r.Lignes.Select(l => l.Message)));
        Assert.Equal((2, 2), (r.Crees, r.Ignores));
        using var s = AutreSession();
        Assert.Equal(new[] { "CLI-00001", "CLI-00002" }, await s.Clients.OrderBy(c => c.Id).Select(c => c.Code).ToListAsync());
        var alpha = await s.Clients.SingleAsync(c => c.Nom == "Alpha");
        Assert.Equal((TypeClient.Societe, Enums.ModeFacturation.EnCompte, 1000.5m, 30), (alpha.TypeClient, alpha.ModeFacturation, alpha.PlafondCredit, alpha.DelaiPaiement));
    }

    [Fact]
    public async Task Un_client_sans_mode_de_facturation_est_une_erreur()
    {
        var fichier = ClasseurDeTest.Creer(new object?[] { "Nom", "ModeFacturation" }, new object?[] { "Alpha", null });

        var r = await ClasseurDeTest.Service(Db).ImporterAsync(TypeImport.Clients, fichier, false);

        Assert.False(r.Reussi);
    }

    [Fact]
    public async Task Les_fournisseurs_sont_crees_avec_les_memes_regles()
    {
        var fichier = ClasseurDeTest.Creer(
            new object?[] { "Nom", "MatriculeFiscale", "Email" },
            new object?[] { "Delta", "222/B", "d@exemple.tn" },
            new object?[] { "Delta", null, null });

        var r = await ClasseurDeTest.Service(Db).ImporterAsync(TypeImport.Fournisseurs, fichier, false);

        Assert.Equal((1, 1), (r.Crees, r.Ignores));
        var mauvais = await ClasseurDeTest.Service(Db).ImporterAsync(TypeImport.Fournisseurs,
            ClasseurDeTest.Creer(new object?[] { "Nom", "Email" }, new object?[] { "Epsilon", "pas-un-email" }), false);
        Assert.False(mauvais.Reussi);
    }

    [Theory]
    [InlineData(TypeImport.Articles)]
    [InlineData(TypeImport.Clients)]
    [InlineData(TypeImport.Fournisseurs)]
    public async Task Le_modele_telecharge_est_accepte_tel_quel_quand_il_est_vide(TypeImport type)
    {
        var r = await ClasseurDeTest.Service(Db).ImporterAsync(type, new MemoryStream(ImportService.Modele(type)), false);

        Assert.Null(r.ErreurFichier);
        Assert.Empty(r.Lignes);
    }
}

/// <summary>Sur SQL Server : la transaction annule réellement tout, et l'import complet passe (rowversion, index uniques).</summary>
public class SqlServerImportTests : IClassFixture<BaseJetableFixture>
{
    private readonly BaseJetableFixture _base;
    public SqlServerImportTests(BaseJetableFixture baseJetable) => _base = baseJetable;

    [SqlServerFact]
    public async Task Simulation_et_erreur_n_ecrivent_rien_puis_l_import_ecrit_tout()
    {
        _base.AssurerBase();
        object?[] entete = { "Reference", "Libelle", "PrixAchatHT", "PrixVenteHT", "PrixVenteTTC", "TauxTVA", "Quantite" };
        object?[] bon = { "SQL-1", "Un", 10, 15, 17.85, 19, 4 };
        object?[] mauvais = { "SQL-2", "", 10, 15, 17.85, 19, 4 };

        async Task<(ResultatImport, int, int)> EssaiAsync(bool simulation, params object?[][] lignes)
        {
            using var db = _base.NouveauContexte();
            var r = await ClasseurDeTest.Service(db).ImporterAsync(TypeImport.Articles, ClasseurDeTest.Creer(new[] { entete }.Concat(lignes).ToArray()), simulation);
            using var relecture = _base.NouveauContexte();
            return (r, await relecture.Articles.CountAsync(), await relecture.MouvementsStock.CountAsync());
        }

        var (simu, a1, m1) = await EssaiAsync(true, bon);
        var (echec, a2, m2) = await EssaiAsync(false, bon, mauvais);
        var (reel, a3, m3) = await EssaiAsync(false, bon);

        Assert.True(simu.Reussi && !echec.Reussi && reel.Reussi);
        Assert.Equal((0, 0, 0, 0, 1, 1), (a1, m1, a2, m2, a3, m3));
    }
}
