using GestionCommerciale.Enums;
using GestionCommerciale.Models;
using GestionCommerciale.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;

namespace GestionCommerciale.Tests;

/// <summary>S45 : preuve de livraison (signature, photo, remarque, position), obligations, PDF du bon signé.</summary>
public sealed class PreuveLivraisonS45Tests : ArticleTestBase
{
    public const string Jpeg = "data:image/jpeg;base64,/9j/4AAQSkZJRgABAQAAAQABAAD/2wBDAAgGBgcGBQgHBwcJCQgKDBQNDAsLDBkSEw8UHRofHh0aHBwgJC4nICIsIxwcKDcpLDAxNDQ0Hyc5PTgyPC4zNDL/2wBDAQkJCQwLDBgNDRgyIRwhMjIyMjIyMjIyMjIyMjIyMjIyMjIyMjIyMjIyMjIyMjIyMjIyMjIyMjIyMjIyMjIyMjL/wAARCAAGAAgDASIAAhEBAxEB/8QAHwAAAQUBAQEBAQEAAAAAAAAAAAECAwQFBgcICQoL/8QAtRAAAgEDAwIEAwUFBAQAAAF9AQIDAAQRBRIhMUEGE1FhByJxFDKBkaEII0KxwRVS0fAkM2JyggkKFhcYGRolJicoKSo0NTY3ODk6Q0RFRkdISUpTVFVWV1hZWmNkZWZnaGlqc3R1dnd4eXqDhIWGh4iJipKTlJWWl5iZmqKjpKWmp6ipqrKztLW2t7i5usLDxMXGx8jJytLT1NXW19jZ2uHi4+Tl5ufo6erx8vP09fb3+Pn6/8QAHwEAAwEBAQEBAQEBAQAAAAAAAAECAwQFBgcICQoL/8QAtREAAgECBAQDBAcFBAQAAQJ3AAECAxEEBSExBhJBUQdhcRMiMoEIFEKRobHBCSMzUvAVYnLRChYkNOEl8RcYGRomJygpKjU2Nzg5OkNERUZHSElKU1RVVldYWVpjZGVmZ2hpanN0dXZ3eHl6goOEhYaHiImKkpOUlZaXmJmaoqOkpaanqKmqsrO0tba3uLm6wsPExcbHyMnK0tPU1dbX2Nna4uPk5ebn6Onq8vP09fb3+Pn6/9oADAMBAAIRAxEAPwCeiiivkD6o/9k=";
    public const string Png = "data:image/png;base64,iVBORw0KGgoAAAANSUhEUgAAAAgAAAAECAYAAACzzX7wAAAAFUlEQVR4nGNkYGD4z4AHMOGTpI4CAIIUAQeqcFo1AAAAAElFTkSuQmCC";

    private readonly TourneeService _tournees;
    public PreuveLivraisonS45Tests() => _tournees = new TourneeService(Db, new NumerotationService(Db), new Securite.Journal(Db, new HttpContextAccessor()));

    private async Task<int> BonEnTourneeAsync()
    {
        var c = new Client { Nom = "Épicerie Lina", Ville = "Sousse" };
        var a = new Article { Reference = "P45-" + Guid.NewGuid().ToString("N")[..4], Libelle = "Sucre 1 kg", TauxTVA = 7m, Quantite = 50, EstActif = true };
        Db.AddRange(c, a);
        await Db.SaveChangesAsync();
        var bl = new BonLivraison { Numero = "BL-" + Guid.NewGuid().ToString("N")[..6], ClientId = c.Id, Statut = StatutBonLivraison.Valide, StatutLivraison = StatutLivraison.AFaire,
                                    Lignes = { new LigneBonLivraison { ArticleId = a.ID, Quantite = 5, PrixUnitaire = 1m } } };
        Db.BonsLivraison.Add(bl);
        await Db.SaveChangesAsync();
        Assert.Null(await _tournees.EnregistrerLivreurAsync(null, "Karim " + bl.ID, null, null, null, true));
        var livreur = (await Db.Livreurs.SingleAsync(l => l.Nom == "Karim " + bl.ID)).Id;
        var (t, e) = await _tournees.CreerAsync(DateTime.Today, livreur, null, null, new[] { bl.ID });
        Assert.Null(e);
        Db.ChangeTracker.Clear();
        return bl.ID;
    }

    [Fact]
    public void Image_verifie_type_signature_d_octets_et_taille()
    {
        Assert.NotNull(TourneeService.Image(Png, "image/png", 300_000));
        Assert.NotNull(TourneeService.Image(Jpeg, "image/jpeg", 300_000));
        Assert.Null(TourneeService.Image(Png, "image/jpeg", 300_000));                                  // type annoncé différent
        Assert.Null(TourneeService.Image("data:image/png;base64," + Convert.ToBase64String("<svg>"u8.ToArray()), "image/png", 300_000));   // pas un PNG
        Assert.Null(TourneeService.Image("data:image/png;base64,@@@", "image/png", 300_000));
        Assert.Null(TourneeService.Image(Jpeg, "image/jpeg", 100));                                     // trop grande
    }

    [Fact]
    public async Task Livraison_avec_signature_photo_remarque_et_position()
    {
        var bl = await BonEnTourneeAsync();
        var e = await _tournees.NoterLivraisonAsync(new SaisieLivraison(bl, true, "Mme Lina", null, null, null,
            new SaisiePreuve(Png, Jpeg, " Carton de sucre abîmé ", 35.8256, 10.6084, 12.4, "livreur@test.tn")));
        Assert.Null(e);
        var p = await Db.PreuvesLivraison.AsNoTracking().SingleAsync(x => x.BonLivraisonId == bl);
        Assert.NotNull(p.Signature); Assert.NotNull(p.Photo);
        Assert.Equal("Carton de sucre abîmé", p.Remarque);
        Assert.Equal((35.8256, 10.6084, 12d), (p.Latitude!.Value, p.Longitude!.Value, p.Precision!.Value));
        Assert.Contains(await Db.Journal.Select(j => j.Detail).ToListAsync(), d => d.Contains("signé, photo"));

        // Nouvelle saisie : la preuve est remplacée (une seule par bon) ; sans preuve, l'ancienne est retirée.
        Assert.Null(await _tournees.NoterLivraisonAsync(new SaisieLivraison(bl, true, "Mme Lina", null, null, null, new SaisiePreuve(Png, null, null, null, null, null))));
        p = await Db.PreuvesLivraison.AsNoTracking().SingleAsync(x => x.BonLivraisonId == bl);
        Assert.Null(p.Photo); Assert.Null(p.Latitude);
        Assert.Null(await _tournees.NoterLivraisonAsync(new SaisieLivraison(bl, true, "Mme Lina", null, null, null)));
        Assert.False(await Db.PreuvesLivraison.AnyAsync(x => x.BonLivraisonId == bl));
    }

    [Fact]
    public async Task Non_livre_garde_la_photo_mais_pas_de_signature()
    {
        var bl = await BonEnTourneeAsync();
        Assert.Null(await _tournees.NoterLivraisonAsync(new SaisieLivraison(bl, false, null, "Magasin fermé", null, null, new SaisiePreuve(Png, Jpeg, null, null, null, null))));
        var p = await Db.PreuvesLivraison.AsNoTracking().SingleAsync(x => x.BonLivraisonId == bl);
        Assert.Null(p.Signature); Assert.NotNull(p.Photo);
    }

    [Fact]
    public async Task Signature_et_photo_obligatoires_selon_le_reglage_et_images_refusees()
    {
        var bl = await BonEnTourneeAsync();
        Db.ParametresSociete.Add(new ParametresSociete { RaisonSociale = "Grossiste", SignatureLivraisonObligatoire = true, PhotoLivraisonObligatoire = true });
        await Db.SaveChangesAsync();
        Assert.Equal("La signature du client est obligatoire.", await _tournees.NoterLivraisonAsync(new SaisieLivraison(bl, true, null, null, null, null)));
        Assert.Equal("La photo de la livraison est obligatoire.", await _tournees.NoterLivraisonAsync(new SaisieLivraison(bl, true, null, null, null, null, new SaisiePreuve(Png, null, null, null, null, null))));
        Assert.Contains("signature", await _tournees.NoterLivraisonAsync(new SaisieLivraison(bl, true, null, null, null, null, new SaisiePreuve("data:image/png;base64,AAAA", Jpeg, null, null, null, null))));
        Assert.Contains("photo", await _tournees.NoterLivraisonAsync(new SaisieLivraison(bl, true, null, null, null, null, new SaisiePreuve(Png, Png, null, null, null, null))));
        Assert.Contains("300", await _tournees.NoterLivraisonAsync(new SaisieLivraison(bl, true, null, null, null, null, new SaisiePreuve(Png, Jpeg, new string('x', 301), null, null, null))));
        // Non livré : pas d'obligation.
        Assert.Null(await _tournees.NoterLivraisonAsync(new SaisieLivraison(bl, false, null, "Absent", null, null)));
        Assert.Null(await _tournees.NoterLivraisonAsync(new SaisieLivraison(bl, true, null, null, null, null, new SaisiePreuve(Png, Jpeg, null, 999, 10, null))));
        Assert.Null((await Db.PreuvesLivraison.AsNoTracking().SingleAsync(x => x.BonLivraisonId == bl)).Latitude);   // position impossible : ignorée
    }

    [Fact]
    public async Task Pdf_du_bon_signe()
    {
        QuestPDF.Settings.License = QuestPDF.Infrastructure.LicenseType.Community;
        var bl = await BonEnTourneeAsync();
        Assert.Null(await _tournees.NoterLivraisonAsync(new SaisieLivraison(bl, true, "Mme Lina", null, 5m, GestionCommerciale.Models.Enums.ModeReglement.Especes,
            new SaisiePreuve(Png, Jpeg, "RAS", 35.8, 10.6, 8, "x"))));
        var b = await Db.BonsLivraison.AsNoTracking().Include(x => x.Client).Include(x => x.Tournee).ThenInclude(t => t!.Livreur).Include(x => x.Lignes).ThenInclude(l => l.Article).SingleAsync(x => x.ID == bl);
        var p = await Db.PreuvesLivraison.AsNoTracking().SingleAsync(x => x.BonLivraisonId == bl);
        var pdf = TourneeService.PreuveLivraisonPdf(b, p, "Grossiste");
        Assert.True(pdf.Length > 1000);
        Assert.Equal("%PDF", System.Text.Encoding.ASCII.GetString(pdf, 0, 4));
        Assert.True(TourneeService.PreuveLivraisonPdf(b, null, "Grossiste").Length > 1000);
    }
}
