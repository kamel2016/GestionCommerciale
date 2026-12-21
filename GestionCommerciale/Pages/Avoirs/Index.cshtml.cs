using GestionCommerciale.Data;
using GestionCommerciale.Models;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;

namespace GestionCommerciale.Pages.Avoirs
{
    public class IndexModel : PageModel
    {
        private readonly ApplicationDbContext _db;
        public IndexModel(ApplicationDbContext db) => _db = db;

        public List<Avoir> Avoirs { get; set; } = new();

        public async Task OnGetAsync()
            => Avoirs = await _db.Avoirs.AsNoTracking()
                .Include(a => a.Facture).Include(a => a.Client)
                .OrderByDescending(a => a.Date).ThenByDescending(a => a.Id)
                .ToListAsync();
    }
}
