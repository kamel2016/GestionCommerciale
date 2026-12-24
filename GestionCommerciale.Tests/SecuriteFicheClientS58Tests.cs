using System.Net;
using GestionCommerciale.Data;
using GestionCommerciale.Enums;
using GestionCommerciale.Models;
using GestionCommerciale.Models.Enums;
using GestionCommerciale.Securite;
using GestionCommerciale.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace GestionCommerciale.Tests;

/// <summary>S58 : fiche client complète, notes internes, relevé de compte (calcul, PDF, lien WhatsApp).</summary>
public sealed partial class SecuriteTests
{
    private async Task<int> PreparerCompteClientAsync()
    {
        using var scope = _app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        if (!await db.ParametresSociete.AnyAsync()) db.ParametresSociete.Add(new ParametresSociete { RaisonSociale = "PME S58", MatriculeFiscale = "1234567/A/B/M/000", Adresse = "Sousse" });
        var client = new Client { Code = "C58", Nom = "Client S58" };
        db.Add(client);
        await db.SaveChangesAsync();
        // Ancienne facture impayée (avant la période), facture de la période réglée en partie, avoir, règlement annulé (ne compte pas).
        var ancienne = new Facture { Numero = "FAC-2025-00009", Date = new DateTime(2025, 11, 5), ClientId = client.Id, Statut = StatutFacture.Validee, TotalHt = 42.017m, TotalTtc = 50m };
        var f = new Facture { Numero = "FAC-2026-00001", Date = new DateTime(2026, 1, 10), DateEcheance = new DateTime(2026, 2, 10), ClientId = client.Id, Statut = StatutFacture.Validee,
            TotalHt = 84.034m, TotalTtc = 100m, MontantRegle = 40m, TotalAvoirs = 10m };
        db.Factures.AddRange(ancienne, f);
        await db.SaveChangesAsync();
        db.Reglements.Add(new Reglement { FactureId = f.Id, DateReglement = new DateTime(2026, 1, 15), Montant = 40m, Mode = ModeReglement.Cheque, Reference = "123456" });
        db.Reglements.Add(new Reglement { FactureId = f.Id, DateReglement = new DateTime(2026, 1, 16), Montant = 25m, Mode = ModeReglement.Especes, Annule = true });
        db.Avoirs.Add(new Avoir { Numero = "AV-2026-00001", Date = new DateTime(2026, 1, 20), FactureId = f.Id, ClientId = client.Id, Statut = StatutAvoir.Valide, TotalHt = 8.403m, TotalTtc = 10m });
        await db.SaveChangesAsync();
        return client.Id;
    }

    [Fact]
    public async Task S58_le_releve_part_du_solde_initial_et_retombe_sur_le_reste_a_payer()
    {
        var id = await PreparerCompteClientAsync();
        using var scope = _app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var r = (await new ReleveCompteService(db).ReleveAsync(id, new DateTime(2026, 1, 1), new DateTime(2026, 12, 31)))!;
        Assert.Equal(50m, r.SoldeInitial);
        Assert.Equal(new[] { "FAC-2026-00001", "FAC-2026-00001", "AV-2026-00001" }, r.Lignes.Select(l => l.Piece));   // facture (10/01), règlement (15/01), avoir (20/01)
        Assert.Equal(new[] { 150m, 110m, 100m }, r.Lignes.Select(l => l.Solde));
        Assert.Equal(100m, r.TotalDebit);
        Assert.Equal(50m, r.TotalCredit);
        Assert.Equal(100m, r.SoldeFinal);
        Assert.Equal((await db.Factures.Where(f => f.ClientId == id).ToListAsync()).Sum(f => f.ResteAPayer), r.SoldeFinal);
        Assert.Contains(r.Lignes, l => l.Libelle.Contains("Règlement chèque n° 123456"));
        Assert.DoesNotContain(r.Lignes, l => l.Credit == 25m);   // règlement annulé

        var pdf = (await new ReleveCompteService(db).PdfAsync(id, new DateTime(2026, 1, 1), new DateTime(2026, 12, 31)))!;
        Assert.Equal("%PDF", System.Text.Encoding.ASCII.GetString(pdf, 0, 4));
    }

    [Fact]
    public async Task S58_fiche_client_notes_releve_et_lien_whatsapp()
    {
        var id = await PreparerCompteClientAsync();
        var vente = await ConnecteAsync("vente-s58@test.tn", Roles.Vente);
        var page = WebUtility.HtmlDecode(await vente.GetStringAsync($"/clients/details/{id}"));
        Assert.Contains("Reste à payer", page);
        Assert.Contains("En retard (1 facture)", page);   // échéance du 10/02/2026 dépassée
        Assert.Contains("FAC-2026-00001", page);
        Assert.Contains("Relevé de compte", page);

        var r = await EnvoyerAsync(vente, $"/clients/details/{id}?handler=Notes", new() { ["Notes"] = "  Livrer le matin, demander M. Slim.  " }, $"/clients/details/{id}");
        Assert.Equal(HttpStatusCode.Redirect, r.StatusCode);
        Assert.Contains("Livrer le matin, demander M. Slim.</textarea>", WebUtility.HtmlDecode(await vente.GetStringAsync($"/clients/details/{id}")));

        var releve = await vente.GetAsync($"/clients/details/{id}?handler=Releve&Du=2026-01-01&Au=2026-12-31");
        Assert.Equal("application/pdf", releve.Content.Headers.ContentType!.MediaType);
        Assert.Equal("releve_C58_20261231.pdf", releve.Content.Headers.ContentDisposition!.FileNameStar ?? releve.Content.Headers.ContentDisposition.FileName);

        // Message WhatsApp avec lien signé, qui ouvre le relevé sans connexion.
        var wa = WebUtility.HtmlDecode(await vente.GetStringAsync($"/WhatsApp/Envoyer/Releve/{id}"));
        Assert.Contains("Voici votre relevé de compte du 01/01/", wa);
        var lien = System.Text.RegularExpressions.Regex.Match(wa, @"/Partage/Document\?t=[^\s""<]+").Value;
        Assert.NotEqual("", lien);
        var anonyme = _app.CreateClient(new() { AllowAutoRedirect = false, BaseAddress = new Uri("https://localhost") });
        Assert.Equal("application/pdf", (await anonyme.GetAsync(lien)).Content.Headers.ContentType!.MediaType);

        var stock = await ConnecteAsync("stock-s58@test.tn", Roles.Stock);
        Assert.Contains("AccesRefuse", (await stock.GetAsync($"/clients/details/{id}?handler=Releve")).Headers.Location!.ToString());
    }
}
