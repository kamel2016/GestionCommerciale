using GestionCommerciale.Data;
using GestionCommerciale.Enums;
using GestionCommerciale.Helpers;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;

namespace GestionCommerciale.Pages.GoodsReceipt
{
    /// <summary>S20 : liste des bons de réception, filtrée et paginée (20 par page).</summary>
    public class IndexModel : PageModel
    {
        public const int TaillePage = 20;
        private readonly ApplicationDbContext _context;
        public IndexModel(ApplicationDbContext context) => _context = context;

        public sealed record LigneListe(int Id, string Numero, DateTime Date, string Fournisseur, string Commande, int CommandeId,
            string? ReferenceFournisseur, StatutBonReception Statut, decimal MontantTTC);

        [BindProperty(SupportsGet = true)] public string? Recherche { get; set; }
        [BindProperty(SupportsGet = true)] public StatutBonReception? Statut { get; set; }
        [BindProperty(SupportsGet = true)] public int? PageIndex { get; set; }

        public List<LigneListe> Bons { get; set; } = new();
        public PaginationVue Pagination { get; set; } = default!;
        public Dictionary<StatutBonReception, int> ParStatut { get; set; } = new();

        public async Task OnGetAsync()
        {
            var requete = _context.BonsReception.AsNoTracking().AsQueryable();
            if (!string.IsNullOrWhiteSpace(Recherche))
            {
                var r = Recherche.Trim();
                requete = requete.Where(b => b.NumeroInterne.Contains(r) || b.Fournisseur.Nom.Contains(r)
                    || b.CommandeFournisseur.NumeroCommande.Contains(r) || (b.ReferenceFournisseur != null && b.ReferenceFournisseur.Contains(r)));
            }
            ParStatut = await requete.GroupBy(b => b.Statut).Select(g => new { g.Key, N = g.Count() }).ToDictionaryAsync(x => x.Key, x => x.N);
            if (Statut.HasValue) requete = requete.Where(b => b.Statut == Statut.Value);

            var total = await requete.CountAsync();
            var page = PaginationVue.Borner(PageIndex, total, TaillePage);
            Bons = await requete
                .OrderByDescending(b => b.DateReception).ThenByDescending(b => b.Id)
                .Skip((page - 1) * TaillePage).Take(TaillePage)
                .Select(b => new LigneListe(b.Id, b.NumeroInterne, b.DateReception, b.Fournisseur.Nom, b.CommandeFournisseur.NumeroCommande,
                    b.CommandeFournisseurId, b.ReferenceFournisseur, b.Statut, b.MontantTTC))
                .ToListAsync();
            Pagination = new PaginationVue(page, Math.Max(1, (int)Math.Ceiling(total / (double)TaillePage)), total,
                new Dictionary<string, string?> { ["Recherche"] = Recherche, ["Statut"] = Statut?.ToString() });
        }
    }
}
