using ClosedXML.Excel;
using GestionCommerciale.Data;
using GestionCommerciale.Models;
using GestionCommerciale.Services;
using Microsoft.EntityFrameworkCore;

namespace GestionCommerciale.Tests;

/// <summary>Sur PostgreSQL (porté de SQL Server, lot 6) : la transaction annule réellement tout, et l'import complet passe (xmin, index uniques).</summary>
[Trait("Category", "Postgres")]
public class PostgresImportTests : IClassFixture<BasePostgresJetableFixture>
{
    private readonly BasePostgresJetableFixture _base;
    public PostgresImportTests(BasePostgresJetableFixture baseJetable) => _base = baseJetable;

    [PostgresFact]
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
