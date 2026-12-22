using GestionCommerciale.Data;
using GestionCommerciale.Enums;
using GestionCommerciale.Helpers;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;

namespace GestionCommerciale.Pages.Commande_Fournisseur
{
    /// <summary>S20 : liste des commandes fournisseur, filtrée et paginée (20 par page).</summary>
    public class IndexModel : PageModel
    {
        public const int TaillePage = 20;
        private readonly ApplicationDbContext _context;
        public IndexModel(ApplicationDbContext context) => _context = context;

        public sealed record LigneListe(int Id, string Numero, DateTime Date, string Fournisseur, StatutCommande Statut,
            decimal MontantTTC, DateTime? LivraisonPrevue);

        [BindProperty(SupportsGet = true)] public string? Recherche { get; set; }
        [BindProperty(SupportsGet = true)] public StatutCommande? Statut { get; set; }
        [BindProperty(SupportsGet = true)] public int? PageIndex { get; set; }

        public List<LigneListe> Commandes { get; set; } = new();
        public PaginationVue Pagination { get; set; } = default!;
        public Dictionary<StatutCommande, int> ParStatut { get; set; } = new();

        public async Task OnGetAsync()
        {
            var requete = _context.CommandesFournisseur.AsNoTracking().AsQueryable();
            if (!string.IsNullOrWhiteSpace(Recherche))
            {
                var r = Recherche.Trim();
                requete = requete.Where(c => c.NumeroCommande.Contains(r) || c.Fournisseur.Nom.Contains(r));
            }
            ParStatut = await requete.GroupBy(c => c.Statut).Select(g => new { g.Key, N = g.Count() }).ToDictionaryAsync(x => x.Key, x => x.N);
            if (Statut.HasValue) requete = requete.Where(c => c.Statut == Statut.Value);

            var total = await requete.CountAsync();
            var page = PaginationVue.Borner(PageIndex, total, TaillePage);
            Commandes = await requete
                .OrderByDescending(c => c.DateCommande).ThenByDescending(c => c.Id)
                .Skip((page - 1) * TaillePage).Take(TaillePage)
                .Select(c => new LigneListe(c.Id, c.NumeroCommande, c.DateCommande, c.Fournisseur.Nom, c.Statut, c.MontantTTC, c.DateLivraisonPrevue))
                .ToListAsync();
            Pagination = new PaginationVue(page, Math.Max(1, (int)Math.Ceiling(total / (double)TaillePage)), total,
                new Dictionary<string, string?> { ["Recherche"] = Recherche, ["Statut"] = Statut?.ToString() });
        }
    }
}
