using System.Net;
using GestionCommerciale.Data;
using GestionCommerciale.Enums;
using GestionCommerciale.Securite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace GestionCommerciale.Tests;

/// <summary>S43 : espace client en arabe (langue de la fiche, puis bouton), pages internes toujours en français, retour sûr.</summary>
public sealed partial class SecuriteTests
{
    [Fact]
    public async Task S43_le_portail_passe_en_arabe_et_le_bureau_reste_en_francais()
    {
        await CreerCompteAsync("revendeur-s43@test.tn", Roles.Client);
        var (a, _, _) = await PreparerTerrainAsync(null, "revendeur-s43@test.tn");
        using (var scope = _app.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            (await db.Clients.SingleAsync(x => x.Id == a)).Langue = LangueClient.Arabe;
            await db.SaveChangesAsync();
        }
        var c = Client();
        await EnvoyerAsync(c, "/Compte/Connexion", new() { ["Email"] = "revendeur-s43@test.tn", ["MotDePasse"] = MotDePasse });

        // Langue de la fiche : arabe, de droite à gauche, Bootstrap RTL.
        var page = WebUtility.HtmlDecode(await c.GetStringAsync("/Portail"));
        Assert.Contains("dir=\"rtl\"", page);
        Assert.Contains("bootstrap.rtl.min.css", page);
        Assert.Contains("المتبقي للدفع", page);
        Assert.Contains("Client Alpha", page);
        var commande = WebUtility.HtmlDecode(await c.GetStringAsync("/Portail/Commande"));
        Assert.Contains("إرسال الطلبية", commande);

        // Bouton « Français » : cookie, retour sur la même page.
        var r = await c.GetAsync("/langue/fr?retour=%2FPortail%2FCommande");
        Assert.Equal("/Portail/Commande", r.Headers.Location!.ToString());
        page = WebUtility.HtmlDecode(await c.GetStringAsync("/Portail"));
        Assert.Contains("dir=\"ltr\"", page);
        Assert.Contains("Reste à payer", page);
        Assert.Contains("العربية", page);   // bouton pour revenir à l'arabe

        // Retour vers un autre site refusé ; code inconnu sans effet.
        foreach (var faux in new[] { "//exemple.com", "https://exemple.com", "/\\exemple.com" })
            Assert.Equal("/", (await c.GetAsync("/langue/ar?retour=" + Uri.EscapeDataString(faux))).Headers.Location!.ToString());
        await c.GetAsync("/langue/xx?retour=%2F");
        Assert.Contains("dir=\"rtl\"", await c.GetStringAsync("/Portail"));
    }

    [Fact]
    public async Task S43_les_pages_internes_restent_en_francais_meme_avec_le_choix_arabe()
    {
        var c = await ConnecteAsync("vente-s43@test.tn", Roles.Vente);
        await c.GetAsync("/langue/ar?retour=%2F");
        var page = await c.GetStringAsync("/Clients");
        Assert.Contains("dir=\"ltr\"", page);
        Assert.DoesNotContain("bootstrap.rtl", page);
        Assert.Contains("dir=\"rtl\"", await c.GetStringAsync("/Terrain"));   // l'espace terrain suit le choix
    }
}
