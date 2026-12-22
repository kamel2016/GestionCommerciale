using GestionCommerciale.Helpers;
using GestionCommerciale.Models;

namespace GestionCommerciale.Tests;

public class TriStableTests
{
    private static readonly Client[] Clients =
    {
        new() { Id = 3, Nom = "Ben Salah" }, new() { Id = 1, Nom = "Trabelsi" },
        new() { Id = 2, Nom = "Ben Salah" }, new() { Id = 4, Nom = "Ben Salah" },
    };

    [Fact]
    public void S24_a_nom_egal_l_identifiant_departage_les_lignes()
    {
        var ids = Clients.AsQueryable().OrderBy(c => c.Nom).OrderByIdEnDernier().Select(c => c.Id).ToList();
        Assert.Equal(new[] { 2, 3, 4, 1 }, ids); // le tri par nom est conservé
    }

    [Fact]
    public void S24_sans_tri_prealable_l_identifiant_sert_de_tri()
    {
        var ids = Clients.AsQueryable().Where(c => c.Nom != "").OrderByIdEnDernier().Select(c => c.Id).ToList();
        Assert.Equal(new[] { 1, 2, 3, 4 }, ids);
    }

    [Fact]
    public void S24_deux_pages_consecutives_ne_repetent_ni_ne_sautent_aucune_ligne()
    {
        var tous = Enumerable.Range(1, 30).Select(i => new Client { Id = 31 - i, Nom = "Même nom" }).ToList();
        IQueryable<Client> Trie() => tous.AsQueryable().OrderBy(c => c.Nom).OrderByIdEnDernier();
        var page1 = Trie().Take(25).Select(c => c.Id).ToList();
        var page2 = Trie().Skip(25).Take(25).Select(c => c.Id).ToList();
        Assert.Equal(Enumerable.Range(1, 30), page1.Concat(page2));
    }
}
