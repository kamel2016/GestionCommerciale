using GestionCommerciale.Data;
using GestionCommerciale.Models;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;

namespace GestionCommerciale.Pages.Avoirs
{
    public class IndexModel : PageModel
    {
        private readonly ApplicationDbContext _db;
        public IndexModel(ApplicationDbContext db) => _db = db;

        public List<Avoir> Avoirs { get; set; } = new();

        /// <summary>S23 : listes paginées (25 lignes par page), filtres conservés d'une page à l'autre.</summary>
        public const int TaillePage = 25;
        [BindProperty(SupportsGet = true)] public int? PageIndex { get; set; }
        public GestionCommerciale.Helpers.PaginationVue Pagination { get; set; } = default!;

        public async Task OnGetAsync()
        {
            var total = await _db.Avoirs.CountAsync();
            var page = GestionCommerciale.Helpers.PaginationVue.Borner(PageIndex, total, TaillePage);
            Avoirs = await _db.Avoirs.AsNoTracking()
                .Include(a => a.Facture).Include(a => a.Client)
                .OrderByDescending(a => a.Date).ThenByDescending(a => a.Id)
                .Skip((page - 1) * TaillePage).Take(TaillePage)
                .ToListAsync();
            Pagination = new GestionCommerciale.Helpers.PaginationVue(page, Math.Max(1, (int)Math.Ceiling(total / (double)TaillePage)), total,
                new Dictionary<string, string?>());
        }
    }
}
