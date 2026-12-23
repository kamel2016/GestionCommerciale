using GestionCommerciale.Data;
using GestionCommerciale.Enums;
using GestionCommerciale.Models;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;

namespace GestionCommerciale.Pages.Factures
{
    public class IndexModel : PageModel
    {
        private readonly ApplicationDbContext _db;
        public IndexModel(ApplicationDbContext db) => _db = db;

        public List<Facture> Factures { get; set; } = new();

        [BindProperty(SupportsGet = true)] public string? Recherche { get; set; }
        [BindProperty(SupportsGet = true)] public StatutFacture? Statut { get; set; }
        /// <summary>S23 : listes paginées (25 lignes par page), filtres conservés d'une page à l'autre.</summary>
        public const int TaillePage = 25;
        [BindProperty(SupportsGet = true)] public int? PageIndex { get; set; }
        public GestionCommerciale.Helpers.PaginationVue Pagination { get; set; } = default!;

        [TempData] public string? Message { get; set; }
        [TempData] public string? Erreur { get; set; }

        public async Task OnGetAsync()
        {
            var q = Requete();

            var total = await q.CountAsync();
            var page = GestionCommerciale.Helpers.PaginationVue.Borner(PageIndex, total, TaillePage);
            Factures = await q.Skip((page - 1) * TaillePage).Take(TaillePage)
                              .ToListAsync();
            Pagination = new GestionCommerciale.Helpers.PaginationVue(page, Math.Max(1, (int)Math.Ceiling(total / (double)TaillePage)), total,
                new Dictionary<string, string?> { ["Recherche"] = Recherche, ["Statut"] = Statut?.ToString() });
        }

        /// <summary>Filtres et tri de la liste (partagés avec l'export Excel).</summary>
        private IQueryable<Facture> Requete()
        {
            var q = _db.Factures.Include(f => f.Client).AsQueryable();
            if (!string.IsNullOrWhiteSpace(Recherche))
            {
                var r = Recherche.Trim();
                q = q.Where(f => (f.Numero != null && f.Numero.Contains(r))
                              || (f.Client != null && f.Client.Nom.Contains(r)));
            }
            if (Statut.HasValue)
                q = q.Where(f => f.Statut == Statut.Value);
            return q.OrderByDescending(f => f.Date).ThenByDescending(f => f.Id);
        }

        /// <summary>S33 : la liste filtrée, toutes pages, en Excel. Reste à payer : seulement pour une facture validée.</summary>
        public async Task<IActionResult> OnGetExcelAsync()
        {
            var factures = await Requete().AsNoTracking().Take(GestionCommerciale.Helpers.ExportListe.MaxLignes).ToListAsync();
            return GestionCommerciale.Helpers.ExportListe.Fichier("Factures", "Factures",
                new[] { "Numéro", "Date", "Échéance", "Client", "Statut", "Total HT", "TVA", "Total TTC", "Avoirs", "Encaissé", "Retenue reçue", "Reste à payer" },
                factures.Select(f => new object?[] { f.Numero ?? $"Brouillon n° {f.Id}", f.Date, f.DateEcheance, f.Client?.Nom, GestionCommerciale.Helpers.LibelleEnum.Libelle(f.Statut),
                    f.TotalHt, f.TotalTva, f.TotalTtc, f.TotalAvoirs, f.MontantRegle, f.RetenueRecue, f.Statut == StatutFacture.Validee ? f.ResteAPayer : null }).ToList());
        }
    }
}