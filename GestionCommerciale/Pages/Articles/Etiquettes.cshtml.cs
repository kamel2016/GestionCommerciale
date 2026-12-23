using GestionCommerciale.Data;
using GestionCommerciale.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;

namespace GestionCommerciale.Pages.Articles;

/// <summary>
/// S44 : étiquettes code-barres. Pour les articles sans code-barres, l'application crée un code EAN-13 interne
/// (préfixe 20, réservé à l'usage en magasin) ; puis elle imprime des planches A4 d'étiquettes (désignation, référence,
/// prix TTC, code-barres) à coller sur les produits ou les étagères.
/// </summary>
public sealed class EtiquettesModel(ApplicationDbContext db, Securite.Journal journal) : PageModel
{
    public sealed record LigneEtiquette(int Id, string Reference, string Libelle, string? Categorie, string? CodeBarre, string? CodeBarreCarton, int? PiecesParCarton, decimal PrixTTC);

    [BindProperty(SupportsGet = true)] public string? Recherche { get; set; }
    [BindProperty(SupportsGet = true)] public bool SansCode { get; set; }
    public List<LigneEtiquette> Articles { get; private set; } = new();
    public int NbSansCode { get; private set; }
    public int Limite => 500;

    private IQueryable<Models.Article> Actifs() => db.Articles.AsNoTracking().Where(a => a.EstActif);

    private static IQueryable<LigneEtiquette> EnLignes(IQueryable<Models.Article> q) =>
        q.OrderBy(a => a.Category != null ? a.Category.Name : "~").ThenBy(a => a.Libelle)
         .Select(a => new LigneEtiquette(a.ID, a.Reference, a.Libelle, a.Category != null ? a.Category.Name : null, a.CodeBarre, a.CodeBarreCarton, a.PiecesParCarton, a.PrixVenteTTC));

    public async Task OnGetAsync()
    {
        var q = Actifs();
        if (!string.IsNullOrWhiteSpace(Recherche))
        {
            var m = Recherche.Trim().ToLower();
            q = q.Where(a => a.Reference.ToLower().Contains(m) || a.Libelle.ToLower().Contains(m) || (a.CodeBarre != null && a.CodeBarre.Contains(m)));
        }
        if (SansCode) q = q.Where(a => a.CodeBarre == null || a.CodeBarre == "");
        Articles = await EnLignes(q).Take(Limite).ToListAsync();
        NbSansCode = await Actifs().CountAsync(a => a.CodeBarre == null || a.CodeBarre == "");
    }

    /// <summary>Crée un code interne pour les articles cochés qui n'en ont pas (ou pour tous ceux qui n'en ont pas).</summary>
    public async Task<IActionResult> OnPostGenererAsync(int[]? ids, bool tous)
    {
        var q = db.Articles.Where(a => a.EstActif && (a.CodeBarre == null || a.CodeBarre == ""));
        if (!tous) { ids ??= Array.Empty<int>(); q = q.Where(a => ids.Contains(a.ID)); }
        var articles = await q.ToListAsync();
        var codes = articles.Select(a => CodesBarres.CodeInterne(a.ID)).ToList();
        var pris = (await db.Articles.Where(a => a.CodeBarre != null && codes.Contains(a.CodeBarre)).Select(a => a.CodeBarre!).ToListAsync())
            .Concat(await db.Articles.Where(a => a.CodeBarreCarton != null && codes.Contains(a.CodeBarreCarton)).Select(a => a.CodeBarreCarton!).ToListAsync())
            .ToHashSet();
        var crees = 0; var ignores = 0;
        foreach (var a in articles)
        {
            var code = CodesBarres.CodeInterne(a.ID);
            if (pris.Contains(code)) { ignores++; continue; }   // code saisi à la main sur un autre article : on n'y touche pas
            a.CodeBarre = code; crees++;
        }
        if (crees > 0)
        {
            await db.SaveChangesAsync();
            await journal.NoterAsync("Codes-barres", $"{crees} code(s) interne(s) créé(s)");
        }
        TempData["Succes"] = crees == 0 && ignores == 0 ? "Aucun article coché n'était sans code-barres."
            : $"{crees} code(s)-barres créé(s)." + (ignores > 0 ? $" {ignores} article(s) laissé(s) sans code : leur code interne est déjà pris, saisissez-en un à la main." : "");
        return RedirectToPage(new { Recherche, SansCode });
    }

    // ---------- Planche à imprimer ----------
    public sealed record Etiquette(string Libelle, string Reference, string Code, string? Prix, string? Mention);
    public List<Etiquette> Planche { get; private set; } = new();
    public string Format { get; private set; } = "3x8";

    /// <summary>ids = articles, n = exemplaires de chacun, carton = étiquette du carton au lieu de la pièce, prix = afficher le prix TTC.</summary>
    public async Task<IActionResult> OnGetImprimerAsync(int[]? ids, int n = 1, bool carton = false, bool prix = true, string format = "3x8")
    {
        ids ??= Array.Empty<int>();
        n = Math.Clamp(n, 1, 100);
        Format = format is "2x5" or "3x8" or "4x10" ? format : "3x8";
        var lignes = await EnLignes(Actifs().Where(a => ids.Contains(a.ID))).ToListAsync();
        var fmt = System.Globalization.CultureInfo.GetCultureInfo("fr-FR");
        foreach (var l in lignes)
        {
            var code = carton ? l.CodeBarreCarton : l.CodeBarre;
            if (string.IsNullOrEmpty(code)) continue;
            var mention = carton && l.PiecesParCarton is int p ? $"Carton de {p}" : null;
            var montant = carton && l.PiecesParCarton is int pp ? l.PrixTTC * pp : l.PrixTTC;
            for (var i = 0; i < n && Planche.Count < 2000; i++)
                Planche.Add(new Etiquette(l.Libelle, l.Reference, code, prix ? montant.ToString("N3", fmt) + " DT" : null, mention));
        }
        if (Planche.Count == 0)
        {
            TempData["Erreur"] = carton ? "Aucun article coché n'a de code-barres de carton." : "Aucun article coché n'a de code-barres : créez d'abord les codes manquants.";
            return RedirectToPage();
        }
        return Page();
    }

    /// <summary>Dessin du code : EAN-13 en barres vectorielles ; un autre code (Code 128, etc.) est imprimé en clair.</summary>
    public static string? Svg(string code) => CodesBarres.EstEan13(code) ? CodesBarres.Svg(code) : null;
}
