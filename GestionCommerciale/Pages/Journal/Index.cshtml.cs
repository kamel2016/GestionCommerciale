using GestionCommerciale.Data;
using GestionCommerciale.Models;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;

namespace GestionCommerciale.Pages.Journal
{
    /// <summary>Consultation du journal (Admin). Aucune action d'écriture.</summary>
    public class IndexModel : PageModel
    {
        public const int ParPage = 100;
        private readonly ApplicationDbContext _db;
        public IndexModel(ApplicationDbContext db) => _db = db;

        [BindProperty(SupportsGet = true)] public DateTime? Du { get; set; }
        [BindProperty(SupportsGet = true)] public DateTime? Au { get; set; }
        [BindProperty(SupportsGet = true)] public string? Utilisateur { get; set; }
        [BindProperty(SupportsGet = true)] public string? Action { get; set; }
        [BindProperty(SupportsGet = true)] public int Numero { get; set; } = 1;

        public List<JournalAction> Lignes { get; set; } = new();
        public List<string> Actions { get; set; } = new();
        public bool ASuivante { get; set; }

        public async Task OnGetAsync()
        {
            Numero = Math.Max(1, Numero);
            var q = _db.Journal.AsNoTracking();
            if (Du != null) q = q.Where(j => j.Date >= Du.Value.Date);
            if (Au != null) { var fin = Au.Value.Date.AddDays(1); q = q.Where(j => j.Date < fin); }
            if (!string.IsNullOrWhiteSpace(Utilisateur)) q = q.Where(j => j.Utilisateur.Contains(Utilisateur.Trim()));
            if (!string.IsNullOrEmpty(Action)) q = q.Where(j => j.Action == Action);

            var page = await q.OrderByDescending(j => j.Id).Skip((Numero - 1) * ParPage).Take(ParPage + 1).ToListAsync();
            ASuivante = page.Count > ParPage;
            Lignes = page.Take(ParPage).ToList();
            Actions = await _db.Journal.Select(j => j.Action).Distinct().OrderBy(a => a).ToListAsync();
        }
    }
}
