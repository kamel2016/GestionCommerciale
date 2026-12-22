using GestionCommerciale.Data;
using GestionCommerciale.Models;
using GestionCommerciale.Models.Enums;
using GestionCommerciale.Securite;
using GestionCommerciale.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace GestionCommerciale.Tests;

/// <summary>S15 : le journal note les actions sensibles dans le même enregistrement que l'action, et ne se modifie pas.</summary>
public partial class SecuriteTests
{
    private IServiceScope Scope() => _app.Services.CreateScope();
    private static ApplicationDbContext Db(IServiceScope s) => s.ServiceProvider.GetRequiredService<ApplicationDbContext>();

    private async Task<List<JournalAction>> JournalAsync()
    {
        using var s = Scope();
        return await Db(s).Journal.AsNoTracking().OrderBy(j => j.Id).ToListAsync();
    }

    private async Task<int> FactureBrouillonAsync()
    {
        using var s = Scope();
        var db = Db(s);
        db.ParametresSociete.Add(new ParametresSociete { RaisonSociale = "S", MatriculeFiscale = "1", Adresse = "A", TimbreFiscal = 1m });
        var client = new Client { Code = "CLI-J", Nom = "J", Adresse = "Tunis", ModeFacturation = Enums.ModeFacturation.Passager };
        var article = new Article { Reference = "J-1", Libelle = "J", Quantite = 10, PrixVenteHT = 100m, TauxTVA = 19m };
        db.Clients.Add(client); db.Articles.Add(article);
        await db.SaveChangesAsync();
        return (await new FactureService(db, new NumerotationSqlite(db)).CreerDirecteAsync(client.Id, new[] { (article.ID, 1) })).Id;
    }

    [Fact]
    public async Task La_validation_et_les_reglements_sont_notes()
    {
        var id = await FactureBrouillonAsync();
        using (var s = Scope()) { var (ok, e) = await new FactureService(Db(s), new NumerotationSqlite(Db(s))).ValiderAsync(id); Assert.True(ok, e); }
        int reglement;
        using (var s = Scope())
        {
            var r = new Reglement { FactureId = id, Montant = 50m, Mode = ModeReglement.Carte };
            await new ReglementService(Db(s)).AjouterAsync(r);
            reglement = r.Id;
        }
        using (var s = Scope()) await new ReglementService(Db(s)).AnnulerAsync(reglement, "Saisie en double");

        var journal = await JournalAsync();

        Assert.Equal(new[] { "Facture validée", "Règlement enregistré", "Règlement annulé" }, journal.Select(j => j.Action));
        Assert.StartsWith("FAC-", journal[0].Detail);
        Assert.Contains("50,000", journal[1].Detail);
        Assert.Contains("(Carte bancaire)", journal[1].Detail); // S24 : libellé français, pas le nom technique « Carte »
        Assert.Contains("Saisie en double", journal[2].Detail);
        Assert.All(journal, j => Assert.Equal("(système)", j.Utilisateur));
    }

    [Fact]
    public async Task Un_enregistrement_refuse_ne_laisse_aucune_trace_meme_au_suivant()
    {
        var id = await FactureBrouillonAsync();
        using var s = Scope();
        var db = Db(s);
        var f = await db.Factures.SingleAsync(x => x.Id == id);
        using (var autre = Scope())
            await Db(autre).Database.ExecuteSqlRawAsync("DELETE FROM LignesFacture; DELETE FROM Factures");
        f.Statut = Enums.StatutFacture.Validee;

        await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => db.SaveChangesAsync());
        db.Entry(f).State = EntityState.Detached;
        await db.SaveChangesAsync();

        Assert.Empty(await JournalAsync());
    }

    [Fact]
    public async Task Le_changement_des_parametres_est_note_avec_les_anciennes_valeurs()
    {
        await FactureBrouillonAsync();
        using (var s = Scope()) { var p = await Db(s).ParametresSociete.SingleAsync(); p.TimbreFiscal = 2m; await Db(s).SaveChangesAsync(); }

        var j = Assert.Single(await JournalAsync());

        Assert.Equal("Paramètres modifiés", j.Action);
        Assert.Contains("TimbreFiscal : 1", j.Detail);
    }

    [Fact]
    public async Task Le_journal_ne_se_modifie_ni_ne_s_efface()
    {
        await CreerCompteAsync("a@test.tn", Roles.Admin);
        using var s = Scope();
        var ligne = await Db(s).Journal.FirstAsync();
        Db(s).Journal.Remove(ligne);

        await Assert.ThrowsAsync<InvalidOperationException>(() => Db(s).SaveChangesAsync());
    }

    [Fact]
    public async Task Connexions_echecs_et_comptes_sont_notes_et_le_journal_est_reserve_a_l_admin()
    {
        var vente = await ConnecteAsync("v@test.tn", Roles.Vente);
        await EnvoyerAsync(Client(), "/Compte/Connexion", new() { ["Email"] = "v@test.tn", ["MotDePasse"] = "faux" });

        Assert.Equal(new[] { "Compte créé", "Connexion", "Échec de connexion" }, (await JournalAsync()).Select(j => j.Action));
        Assert.Contains("/Compte/AccesRefuse", (await vente.GetAsync("/Journal")).Headers.Location!.ToString());

        var admin = await ConnecteAsync("chef@test.tn", Roles.Admin);
        var page = await admin.GetAsync("/Journal?Utilisateur=v%40test.tn");
        Assert.Equal(System.Net.HttpStatusCode.OK, page.StatusCode);
        Assert.Contains("v@test.tn", await page.Content.ReadAsStringAsync());
    }
}
