using GestionCommerciale.Enums;
using GestionCommerciale.Models;
using GestionCommerciale.Models.Enums;
using GestionCommerciale.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;

namespace GestionCommerciale.Tests;

/// <summary>
/// S46 : retours clients. Un retour porte sur une facture validée ; sa validation le numérote (« RET ») et crée l'avoir : la
/// marchandise « remise en stock » rentre en stock, celle « au rebut » non. Jamais plus que le facturé, retours brouillons et avoirs
/// compris. Avoir validé aussitôt si le réglage le demande, sinon laissé en brouillon.
/// </summary>
public class RetoursClientsS46Tests : ArticleTestBase
{
    private RetourClientService Retours() => new(Db, new NumerotationSqlite(Db), new AvoirService(Db, new NumerotationSqlite(Db)),
        new GestionCommerciale.Securite.Journal(Db, new HttpContextAccessor()));

    private async Task ParametresAsync(bool auto = true)
    {
        var p = await Db.ParametresSociete.FirstOrDefaultAsync();
        if (p == null) { p = new ParametresSociete { RaisonSociale = "Société test", MatriculeFiscale = "MF-TEST", Adresse = "Adresse de test" }; Db.ParametresSociete.Add(p); }
        p.TauxFodec = 0; p.BaseTvaInclutFodec = false; p.TimbreFiscal = 1.000m; p.RetenueActive = false; p.RetourAvoirAutoValide = auto;
        await Db.SaveChangesAsync();
        Db.ChangeTracker.Clear();
    }

    private async Task<int> ArticleAsync(decimal prix, int stock = 100)
    {
        var a = new Article { Reference = "RT-" + Guid.NewGuid().ToString("N")[..8], Libelle = "Article " + prix, Quantite = stock, PrixVenteHT = prix, TauxTVA = 19 };
        Db.Articles.Add(a);
        await Db.SaveChangesAsync();
        Db.ChangeTracker.Clear();
        return a.ID;
    }

    private async Task<int> FactureValideeAsync(params (int ArticleId, int Quantite)[] lignes)
    {
        var client = new Client { Code = "CLI-" + Guid.NewGuid().ToString("N")[..8], Nom = "Client retour", ModeFacturation = ModeFacturation.Passager };
        Db.Clients.Add(client);
        await Db.SaveChangesAsync();
        var factures = new FactureService(Db, new NumerotationSqlite(Db));
        var f = await factures.CreerDirecteAsync(client.Id, lignes);
        Db.ChangeTracker.Clear();
        var (ok, erreur) = await factures.ValiderAsync(f.Id);
        Assert.True(ok, erreur);
        Db.ChangeTracker.Clear();
        return f.Id;
    }

    private async Task<int> StockAsync(int id) { using var s = AutreSession(); return (await s.Articles.AsNoTracking().SingleAsync(a => a.ID == id)).Quantite; }
    private async Task<List<int>> LignesAsync(int factureId) { using var s = AutreSession(); return await s.LignesFacture.Where(l => l.FactureId == factureId).OrderBy(l => l.Id).Select(l => l.Id).ToListAsync(); }

    [Fact]
    public async Task Validation_numerote_cree_l_avoir_et_ne_remet_en_stock_que_ce_qui_peut_l_etre()
    {
        await ParametresAsync();
        var a = await ArticleAsync(10m); var b = await ArticleAsync(4m);
        var fid = await FactureValideeAsync((a, 5), (b, 10));
        Assert.Equal(95, await StockAsync(a)); Assert.Equal(90, await StockAsync(b));
        var l = await LignesAsync(fid);

        var (retour, erreur) = await Retours().CreerAsync(fid, "repris par le livreur", new[]
        {
            new SaisieLigneRetour(l[0], 2, MotifRetour.ErreurLivraison, DestinationRetour.RemiseEnStock),
            new SaisieLigneRetour(l[1], 3, MotifRetour.Abime, DestinationRetour.Rebut),
        }, "admin@test");
        Assert.Null(erreur);
        Assert.Null(retour!.Numero);
        Assert.Equal(32m, retour.Lignes.Sum(x => x.ValeurHt));            // 2 × 10 + 3 × 4
        Db.ChangeTracker.Clear();

        var (ok, message) = await Retours().ValiderAsync(retour.Id);
        Assert.True(ok, message);
        Assert.Equal("Retour validé et avoir créé.", message);
        using var s = AutreSession();
        var r = await s.RetoursClients.Include(x => x.Avoir).ThenInclude(av => av!.Lignes).SingleAsync(x => x.Id == retour.Id);
        Assert.StartsWith("RET-", r.Numero);
        Assert.Equal(StatutRetour.Valide, r.Statut);
        Assert.Equal(StatutAvoir.Valide, r.Avoir!.Statut);
        Assert.Equal(32m, r.Avoir.TotalHt);
        Assert.Equal(38.08m, r.Avoir.TotalTtc);                              // TVA 19 %, pas de timbre
        Assert.Contains("Erreur de livraison", r.Avoir.Motif);
        Assert.Equal(97, await StockAsync(a));                               // 2 remis en stock
        Assert.Equal(90, await StockAsync(b));                               // rebut : rien ne rentre
        Assert.Equal(38.08m, (await s.Factures.SingleAsync(f => f.Id == fid)).TotalAvoirs);
        Assert.Contains(await s.Journal.Select(j => j.Action).ToListAsync(), x => x == "Retour client");
    }

    [Fact]
    public async Task Jamais_plus_que_le_facture_retours_brouillons_et_avoirs_compris()
    {
        await ParametresAsync();
        var a = await ArticleAsync(10m);
        var fid = await FactureValideeAsync((a, 5));
        var l = (await LignesAsync(fid))[0];
        var (r1, e1) = await Retours().CreerAsync(fid, null, new[] { new SaisieLigneRetour(l, 3, MotifRetour.Invendu, DestinationRetour.RemiseEnStock) }, "u");
        Assert.Null(e1);
        Db.ChangeTracker.Clear();
        var (r2, e2) = await Retours().CreerAsync(fid, null, new[] { new SaisieLigneRetour(l, 3, MotifRetour.Invendu, DestinationRetour.RemiseEnStock) }, "u");
        Assert.Null(r2);
        Assert.Contains("2 au plus", e2);
        Assert.Equal(2, (await Retours().LignesRetournablesAsync(fid))[0].Reste);
        await Retours().AnnulerAsync(r1!.Id);
        Db.ChangeTracker.Clear();
        Assert.Equal(5, (await Retours().LignesRetournablesAsync(fid))[0].Reste);
    }

    [Fact]
    public async Task Saisies_refusees()
    {
        await ParametresAsync();
        var a = await ArticleAsync(10m);
        var fid = await FactureValideeAsync((a, 5));
        var l = (await LignesAsync(fid))[0];
        Assert.Equal("Indiquez au moins une quantité rendue.", (await Retours().CreerAsync(fid, null, new[] { new SaisieLigneRetour(l, 0, MotifRetour.Abime, DestinationRetour.Rebut) }, "u")).Erreur);
        Assert.Equal("Les quantités rendues doivent être positives.", (await Retours().CreerAsync(fid, null, new[] { new SaisieLigneRetour(l, -1, MotifRetour.Abime, DestinationRetour.Rebut) }, "u")).Erreur);
        Assert.Equal("Motif ou destination inconnu.", (await Retours().CreerAsync(fid, null, new[] { new SaisieLigneRetour(l, 1, (MotifRetour)42, DestinationRetour.Rebut) }, "u")).Erreur);
        Assert.Equal("Une des lignes n'appartient pas à cette facture.", (await Retours().CreerAsync(fid, null, new[] { new SaisieLigneRetour(999999, 1, MotifRetour.Abime, DestinationRetour.Rebut) }, "u")).Erreur);
        Assert.Equal("Facture introuvable.", (await Retours().CreerAsync(999999, null, new[] { new SaisieLigneRetour(l, 1, MotifRetour.Abime, DestinationRetour.Rebut) }, "u")).Erreur);
        Assert.Equal("Le commentaire est limité à 250 caractères.", (await Retours().CreerAsync(fid, new string('x', 251), new[] { new SaisieLigneRetour(l, 1, MotifRetour.Abime, DestinationRetour.Rebut) }, "u")).Erreur);
    }

    [Fact]
    public async Task Sans_validation_automatique_l_avoir_reste_en_brouillon_et_le_stock_attend()
    {
        await ParametresAsync(auto: false);
        var a = await ArticleAsync(10m);
        var fid = await FactureValideeAsync((a, 5));
        var l = (await LignesAsync(fid))[0];
        var (r, _) = await Retours().CreerAsync(fid, null, new[] { new SaisieLigneRetour(l, 2, MotifRetour.NonConforme, DestinationRetour.RemiseEnStock) }, "u");
        Db.ChangeTracker.Clear();
        var (ok, message) = await Retours().ValiderAsync(r!.Id);
        Assert.True(ok);
        Assert.Contains("brouillon", message);
        using var s = AutreSession();
        Assert.Equal(StatutAvoir.Brouillon, (await s.RetoursClients.Include(x => x.Avoir).SingleAsync(x => x.Id == r.Id)).Avoir!.Statut);
        Assert.Equal(95, await StockAsync(a));
        Db.ChangeTracker.Clear();
        Assert.Equal("Ce retour est déjà validé ou annulé.", (await Retours().ValiderAsync(r.Id)).Message);
        Assert.Equal("Seul un retour en brouillon peut être annulé (un retour validé a créé son avoir).", await Retours().AnnulerAsync(r.Id));
    }

    [Fact]
    public async Task Facture_deja_reglee_le_retour_est_valide_mais_l_avoir_reste_en_brouillon_avec_le_motif()
    {
        await ParametresAsync();
        var a = await ArticleAsync(10m);
        var fid = await FactureValideeAsync((a, 5));
        await Db.Factures.Where(f => f.Id == fid).ExecuteUpdateAsync(x => x.SetProperty(f => f.MontantRegle, f => f.TotalTtc));
        var l = (await LignesAsync(fid))[0];
        var (r, _) = await Retours().CreerAsync(fid, null, new[] { new SaisieLigneRetour(l, 1, MotifRetour.Abime, DestinationRetour.RemiseEnStock) }, "u");
        Db.ChangeTracker.Clear();
        var (ok, message) = await Retours().ValiderAsync(r!.Id);
        Assert.True(ok);
        Assert.Contains("reste en brouillon", message);
        Assert.Contains("dépasse le reste à payer", message);
        Assert.Equal(95, await StockAsync(a));
    }
}
