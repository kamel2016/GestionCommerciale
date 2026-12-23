using GestionCommerciale.Models;
using GestionCommerciale.Services;
using Microsoft.EntityFrameworkCore;

namespace GestionCommerciale.Tests;

/// <summary>S44 : codes EAN-13 (clé, code interne, dessin), code du carton (unicité, recherche par code scanné).</summary>
public sealed class CodesBarresS44Tests : ArticleTestBase
{
    [Theory]
    [InlineData("400638133393", 1)]   // EAN-13 publié : 4006381333931
    [InlineData("590123412345", 7)]   // 5901234123457
    [InlineData("619000000000", 1)]   // préfixe tunisien 619 : 6+0+0+0+... → clé calculée
    public void Cle_ean13(string douze, int attendu)
    {
        if (douze == "619000000000") attendu = (10 - (6 + 1 * 3 + 9) % 10) % 10;
        Assert.Equal(attendu, CodesBarres.Cle(douze));
        Assert.True(CodesBarres.EstEan13(douze + attendu));
        Assert.False(CodesBarres.EstEan13(douze + (attendu + 1) % 10));
    }

    [Fact]
    public void Code_interne_commence_par_20_et_est_valide_et_unique_par_article()
    {
        var a = CodesBarres.CodeInterne(42);
        Assert.Equal(13, a.Length);
        Assert.StartsWith("200000000042", a);
        Assert.True(CodesBarres.EstEan13(a));
        Assert.NotEqual(a, CodesBarres.CodeInterne(43));
        Assert.True(CodesBarres.EstEan13(CodesBarres.CodeInterne(int.MaxValue)));
    }

    [Fact]
    public void Dessin_ean13_95_modules_avec_gardes()
    {
        var m = CodesBarres.Modules("4006381333931");
        Assert.Equal(95, m.Length);
        Assert.StartsWith("101", m);
        Assert.EndsWith("101", m);
        Assert.Equal("01010", m.Substring(45, 5));
        // 1er chiffre 4 → parité LGLLGG ; 2e chiffre 0 en L = 0001101.
        Assert.Equal("0001101", m.Substring(3, 7));
        Assert.Contains("<svg", CodesBarres.Svg("4006381333931"));
        Assert.Throws<ArgumentException>(() => CodesBarres.Modules("4006381333932"));
    }

    [Fact]
    public void Variantes_upc_a_et_ean13()
    {
        Assert.Equal(new[] { "036000291452", "0036000291452" }, CodesBarres.Variantes(" 036000291452 "));
        Assert.Equal(new[] { "0036000291452", "036000291452" }, CodesBarres.Variantes("0036000291452"));
        Assert.Equal(new[] { "ABC-1" }, CodesBarres.Variantes("ABC-1"));
    }

    [Fact]
    public async Task Code_carton_exige_pieces_par_carton_et_differe_du_code_piece()
    {
        var s = Saisie("CAR-1"); s.CodeBarre = "6191234567890"; s.CodeBarreCarton = "6191234567890"; s.PiecesParCarton = 12;
        var r = await Service.CreerAsync(s);
        Assert.Contains(r.Erreurs, e => e.Champ == nameof(Article.CodeBarreCarton) && e.Message.Contains("différent"));

        s = Saisie("CAR-2"); s.CodeBarreCarton = "16191234567897";
        r = await Service.CreerAsync(s);
        Assert.Contains(r.Erreurs, e => e.Champ == nameof(Article.CodeBarreCarton) && e.Message.Contains("pièces par carton"));
    }

    [Fact]
    public async Task Un_code_ne_designe_qu_un_article_piece_ou_carton()
    {
        var existant = Saisie("EAU"); existant.CodeBarre = "6190000000011"; existant.CodeBarreCarton = "16190000000018"; existant.PiecesParCarton = 6;
        Assert.True((await Service.CreerAsync(existant)).Succes);

        var s = Saisie("AUTRE"); s.CodeBarre = "16190000000018";   // = carton de EAU
        Assert.Contains((await Service.CreerAsync(s)).Erreurs, e => e.Champ == nameof(Article.CodeBarre));

        s = Saisie("AUTRE2"); s.PiecesParCarton = 10; s.CodeBarreCarton = "6190000000011";   // = pièce de EAU
        Assert.Contains((await Service.CreerAsync(s)).Erreurs, e => e.Champ == nameof(Article.CodeBarreCarton));

        s = Saisie("AUTRE3"); s.PiecesParCarton = 10; s.CodeBarreCarton = " 16190000000018 ";   // = carton de EAU
        Assert.Contains((await Service.CreerAsync(s)).Erreurs, e => e.Champ == nameof(Article.CodeBarreCarton));

        s = Saisie("JUS"); s.CodeBarre = "6190000000028"; s.PiecesParCarton = 24; s.CodeBarreCarton = " 16190000000025 ";
        Assert.True((await Service.CreerAsync(s)).Succes);
        Assert.Equal("16190000000025", (await Db.Articles.AsNoTracking().SingleAsync(a => a.Reference == "JUS")).CodeBarreCarton);
    }

    [Fact]
    public async Task Modifier_garde_le_code_carton_et_l_efface_si_vide()
    {
        var s = Saisie("MOD"); s.PiecesParCarton = 12; s.CodeBarreCarton = "16190000000032";
        var r = await Service.CreerAsync(s); Assert.True(r.Succes);
        var id = (await Db.Articles.AsNoTracking().SingleAsync(a => a.Reference == "MOD")).ID;
        Db.ChangeTracker.Clear();
        var m = Saisie("MOD"); m.ID = id; m.PiecesParCarton = 12; m.CodeBarreCarton = "  ";
        var rm = await Service.ModifierAsync(id, m);
        Assert.True(rm.Succes, string.Join(", ", rm.Erreurs));
        Assert.Null((await Db.Articles.AsNoTracking().SingleAsync(a => a.ID == id)).CodeBarreCarton);
    }

    [Fact]
    public async Task Trouver_un_code_scanne_piece_carton_upc_et_inactif()
    {
        Db.Articles.AddRange(
            new Article { Reference = "P1", Libelle = "Pièce", CodeBarre = "036000291452", CodeBarreCarton = "10036000291459", PiecesParCarton = 12 },
            new Article { Reference = "OLD", Libelle = "Ancien", CodeBarre = "6190000000035", EstActif = false });
        await Db.SaveChangesAsync();

        var p = await CodesBarres.TrouverAsync(Db, "036000291452");
        Assert.Equal((1, false), (p!.Quantite, p.Carton));
        Assert.Equal("P1", (await CodesBarres.TrouverAsync(Db, "0036000291452"))!.Reference);   // lu en EAN-13 par la douchette
        var c = await CodesBarres.TrouverAsync(Db, " 10036000291459 ");
        Assert.Equal((12, true), (c!.Quantite, c.Carton));
        Assert.Null(await CodesBarres.TrouverAsync(Db, "6190000000035"));
        Assert.Null(await CodesBarres.TrouverAsync(Db, ""));
    }
}
