// Pages/BonsLivraison/Index.cshtml.cs
using GestionCommerciale.Data;
using GestionCommerciale.Enums;
using GestionCommerciale.Models;
using GestionCommerciale.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;

namespace GestionCommerciale.Pages.BonsLivraison
{
    public class IndexModel : PageModel
    {
        private readonly ApplicationDbContext _context;
        public IndexModel(ApplicationDbContext context)
        {
            _context = context;
        }

        [TempData] public string? SuccessMessage { get; set; }
        [TempData] public string? ErrorMessage { get; set; }

        /// <summary>Filtres en cours (pagination, retour après une action groupée).</summary>
        public Dictionary<string, string?> Filtres() => new() { ["Recherche"] = Recherche, ["Statut"] = Statut?.ToString() };

        /// <summary>
        /// S66 : une facture (brouillon) par bon de livraison validé coché, comme « Nouvelle facture » à l'unité. Les
        /// factures créées s'ouvrent ensuite dans la liste des factures, filtrée sur les brouillons, pour être validées ensemble.
        /// </summary>
        public async Task<IActionResult> OnPostFacturerAsync(int[] ids, [FromServices] ActionsGroupeesService groupe)
        {
            var bilan = await groupe.FacturerBonsAsync(ids);
            if (bilan.Refus.Count > 0) ErrorMessage = string.Join(" ; ", bilan.Refus);
            if (bilan.Reussis > 0)
            {
                TempData["Message"] = $"{bilan.Message("facture créée", "factures créées")} Vérifiez-les puis validez-les : cochez-les et choisissez « Valider les brouillons ».";
                if (bilan.Refus.Count > 0) TempData["Erreur"] = string.Join("\n", bilan.Refus);
                return RedirectToPage("/Factures/Index", new { Statut = StatutFacture.Brouillon });
            }
            return RedirectToPage(Filtres().Where(kv => kv.Value != null).ToDictionary(kv => kv.Key, kv => (object?)kv.Value));
        }

        public List<BonLivraison> BonsLivraison { get; set; } = new();

        [BindProperty(SupportsGet = true)] public string? Recherche { get; set; }
        [BindProperty(SupportsGet = true)] public StatutBonLivraison? Statut { get; set; }
        /// <summary>S23 : listes paginées (25 lignes par page), filtres conservés d'une page à l'autre.</summary>
        public const int TaillePage = 25;
        [BindProperty(SupportsGet = true)] public int? PageIndex { get; set; }
        public GestionCommerciale.Helpers.PaginationVue Pagination { get; set; } = default!;

        public async Task OnGetAsync()
        {
            var query = _context.BonsLivraison
                .Include(b => b.Client)
                .Include(b => b.Lignes)
                .AsQueryable();

            if (!string.IsNullOrWhiteSpace(Recherche))
                query = query.Where(b => b.Numero.Contains(Recherche) ||
                                         b.Client!.Nom.Contains(Recherche));

            if (Statut.HasValue)
                query = query.Where(b => b.Statut == Statut.Value);

            var total = await query.CountAsync();
            var page = GestionCommerciale.Helpers.PaginationVue.Borner(PageIndex, total, TaillePage);
            BonsLivraison = await query.OrderByDescending(b => b.Date).ThenByDescending(b => b.ID)
                .Skip((page - 1) * TaillePage).Take(TaillePage).ToListAsync();
            Pagination = new GestionCommerciale.Helpers.PaginationVue(page, Math.Max(1, (int)Math.Ceiling(total / (double)TaillePage)), total, Filtres());
        }
    }
}