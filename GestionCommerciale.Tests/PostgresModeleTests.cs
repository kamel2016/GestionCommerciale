using GestionCommerciale.Models;
using GestionCommerciale.Securite;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace GestionCommerciale.Tests;

/// <summary>
/// Passage à PostgreSQL, lot 2 (modèle) : chaque test prouve sur un VRAI PostgreSQL (base jetable) qu'une adaptation du modèle
/// conserve le comportement qu'avait SQL Server. Référence : docs/ETUDE-POSTGRESQL.md, tests T3, T4, T5, T6, T7, T8, T9, T11.
/// Seulement avec GC_TESTS_POSTGRES=1.
/// </summary>
[Trait("Category", "Postgres")]
public class PostgresModeleTests : IClassFixture<BasePostgresJetableFixture>
{
    private readonly BasePostgresJetableFixture _base;

    public PostgresModeleTests(BasePostgresJetableFixture baseJetable)
    {
        _base = baseJetable;
        _base.AssurerBase();
    }

    private static string Unique(string prefixe) => prefixe + Guid.NewGuid().ToString("N")[..8];

    private static Article NouvelArticle(string reference, string? codeBarre = null) => new()
    {
        Reference = reference, Libelle = "Article PostgreSQL", Quantite = 10, PrixVenteHT = 1m, TauxTVA = 19m, CodeBarre = codeBarre
    };

    // T3 — SQL Server ignorait les majuscules dans les index uniques : « REF-01 » et « ref-01 » sont la même référence.
    [PostgresFact]
    public async Task T3_une_reference_d_article_qui_ne_differe_que_par_les_majuscules_est_refusee_par_la_base()
    {
        var reference = Unique("REF-");
        using (var db = _base.NouveauContexte())
        {
            db.Articles.Add(NouvelArticle(reference));
            await db.SaveChangesAsync();
        }

        using var autre = _base.NouveauContexte();
        autre.Articles.Add(NouvelArticle(reference.ToLowerInvariant()));
        var erreur = await Assert.ThrowsAsync<DbUpdateException>(() => autre.SaveChangesAsync());
        Assert.Equal("23505", BasePostgresJetableFixture.ExtrairePostgresException(erreur)?.SqlState);
    }

    // T4 — Les recherches des pages (Contains, EF.Functions.Like) ignoraient les majuscules sur SQL Server.
    [PostgresFact]
    public async Task T4_rechercher_dupont_trouve_Dupont_avec_Contains_et_avec_Like()
    {
        var marqueur = Unique("x");
        using (var db = _base.NouveauContexte())
        {
            db.Clients.Add(new Client { Code = Unique("CLI-"), Nom = "Dupont" + marqueur });
            await db.SaveChangesAsync();
        }

        using var lecture = _base.NouveauContexte();
        var recherche = "dupont" + marqueur.ToUpperInvariant();
        Assert.Equal(1, await lecture.Clients.CountAsync(c => c.Nom.Contains(recherche)));
        Assert.Equal(1, await lecture.Clients.CountAsync(c => EF.Functions.Like(c.Nom, "%" + recherche + "%")));
        Assert.Equal(1, await lecture.Clients.CountAsync(c => c.Nom == "DUPONT" + marqueur));
    }

    // T5 (partie modèle) — Les index uniques filtrés fonctionnent avec la syntaxe PostgreSQL.
    [PostgresFact]
    public async Task T5_index_filtre_sur_le_code_barre_plusieurs_vides_acceptes_un_doublon_refuse()
    {
        using (var db = _base.NouveauContexte())
        {
            db.Articles.Add(NouvelArticle(Unique("SANS-CB-")));
            db.Articles.Add(NouvelArticle(Unique("SANS-CB-")));
            await db.SaveChangesAsync();   // deux codes-barres vides : acceptés
        }

        var codeBarre = Unique("619");
        using (var db = _base.NouveauContexte())
        {
            db.Articles.Add(NouvelArticle(Unique("CB-"), codeBarre));
            await db.SaveChangesAsync();
        }

        using var autre = _base.NouveauContexte();
        autre.Articles.Add(NouvelArticle(Unique("CB-"), codeBarre));
        var erreur = await Assert.ThrowsAsync<DbUpdateException>(() => autre.SaveChangesAsync());
        Assert.Equal("23505", BasePostgresJetableFixture.ExtrairePostgresException(erreur)?.SqlState);
    }

    // T5 (partie modèle) — Index filtré sur un booléen : une seule devise principale.
    [PostgresFact]
    public async Task T5_une_seconde_devise_principale_est_refusee_par_l_index_filtre()
    {
        using var db = _base.NouveauContexte();
        Assert.True(await db.Devises.AnyAsync(d => d.EstDevisePrincipale));   // TND, données initiales

        db.Devises.Add(new Devise { Code = "ZZP", Libelle = "Devise de test", Symbole = "Z", EstDevisePrincipale = true, Actif = true });
        var erreur = await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
        Assert.Equal("23505", BasePostgresJetableFixture.ExtrairePostgresException(erreur)?.SqlState);
    }

    // T6 — Le jeton de concurrence (rowversion sur SQL Server, xmin sur PostgreSQL) détecte une modification simultanée.
    [PostgresFact]
    public async Task T6_deux_modifications_simultanees_du_stock_d_un_article_la_seconde_est_refusee()
    {
        int id;
        using (var db = _base.NouveauContexte())
        {
            var article = NouvelArticle(Unique("CONC-"));
            db.Articles.Add(article);
            await db.SaveChangesAsync();
            id = article.ID;
        }

        using var premier = _base.NouveauContexte();
        using var second = _base.NouveauContexte();
        var a1 = await premier.Articles.SingleAsync(a => a.ID == id);
        var a2 = await second.Articles.SingleAsync(a => a.ID == id);

        a1.Quantite += 5;
        await premier.SaveChangesAsync();

        a2.Quantite -= 3;
        await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => second.SaveChangesAsync());

        using var lecture = _base.NouveauContexte();
        Assert.Equal(15, (await lecture.Articles.AsNoTracking().SingleAsync(a => a.ID == id)).Quantite);
    }

    // T7 — Les 114 DateTime.Now du code s'enregistrent sans exception et se relisent à l'identique (à la microseconde,
    // précision de PostgreSQL ; SQL Server datetime2 gardait 100 ns, sans usage métier).
    [PostgresFact]
    public async Task T7_une_date_locale_DateTime_Now_s_enregistre_et_se_relit_a_l_identique()
    {
        var maintenant = DateTime.Now;
        int id;
        using (var db = _base.NouveauContexte())
        {
            var article = NouvelArticle(Unique("DATE-"));
            article.DateCreation = maintenant;
            db.Articles.Add(article);
            await db.SaveChangesAsync();
            id = article.ID;
        }

        using var lecture = _base.NouveauContexte();
        var relue = (await lecture.Articles.AsNoTracking().SingleAsync(a => a.ID == id)).DateCreation;
        Assert.Equal(maintenant.Ticks / 10, relue.Ticks / 10);
    }

    // T8 — Un compte désactivé (LockoutEnd = DateTimeOffset.MaxValue) reste reconnu comme désactivé après relecture.
    [PostgresFact]
    public async Task T8_un_compte_desactive_le_reste_apres_relecture()
    {
        var email = Unique("u") + "@exemple.tn";
        using (var db = _base.NouveauContexte())
        {
            db.Users.Add(new IdentityUser { UserName = email, NormalizedUserName = email.ToUpperInvariant(), Email = email,
                                            LockoutEnabled = true, LockoutEnd = DateTimeOffset.MaxValue });
            await db.SaveChangesAsync();
        }

        using var lecture = _base.NouveauContexte();
        var relu = await lecture.Users.AsNoTracking().SingleAsync(u => u.Email == email);
        Assert.True(GestionComptes.EstDesactive(relu));
    }

    // T9 — Les données initiales imposent leurs identifiants : un ajout ultérieur ne doit pas entrer en collision avec elles.
    [PostgresFact]
    public async Task T9_ajouter_un_taux_de_tva_et_une_devise_apres_les_donnees_initiales_ne_cree_pas_de_collision()
    {
        using var db = _base.NouveauContexte();
        Assert.Equal(4, await db.TauxTva.CountAsync(t => t.ID <= 4));

        var taux = new TauxTva { Libelle = "TVA de test", Taux = 12m, Actif = true };
        var devise = new Devise { Code = "ZZT", Libelle = "Devise de test", Symbole = "T", EstDevisePrincipale = false, Actif = true };
        db.TauxTva.Add(taux);
        db.Devises.Add(devise);
        await db.SaveChangesAsync();

        Assert.True(taux.ID > 4);
        Assert.True(devise.Id > 3);
    }

    // T11 — Les montants à trois décimales (dinar) sont restitués exactement.
    [PostgresFact]
    public async Task T11_un_montant_a_trois_decimales_est_restitue_exactement()
    {
        int id;
        using (var db = _base.NouveauContexte())
        {
            var article = NouvelArticle(Unique("MNT-"));
            article.PrixVenteHT = 1234.567m;
            db.Articles.Add(article);
            await db.SaveChangesAsync();
            id = article.ID;
        }

        using var lecture = _base.NouveauContexte();
        Assert.Equal(1234.567m, (await lecture.Articles.AsNoTracking().SingleAsync(a => a.ID == id)).PrixVenteHT);
    }
}
