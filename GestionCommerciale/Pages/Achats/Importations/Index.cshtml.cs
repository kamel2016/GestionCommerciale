using GestionCommerciale.Data;
using GestionCommerciale.Models;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;

namespace GestionCommerciale.Pages.Achats.Importations
{
    /// <summary>S70 : liste des dossiers d'importation.</summary>
    public class IndexModel : PageModel
    {
        private readonly ApplicationDbContext _db;
        public IndexModel(ApplicationDbContext db) => _db = db;

        [BindProperty(SupportsGet = true)] public string? Recherche { get; set; }
        [BindProperty(SupportsGet = true)] public StatutDossierImport? Statut { get; set; }
        public List<Ligne> Dossiers { get; set; } = new();

        public record Ligne(int Id, string Numero, DateTime Date, string? Fournisseur, string? ModeChargement, string? Provenance,
            int Articles, decimal Valeur, decimal Cout, StatutDossierImport Statut)
        {
            public decimal Coefficient => Valeur > 0 ? Math.Round(Cout / Valeur, 4, MidpointRounding.AwayFromZero) : 0;
        }

        public async Task OnGetAsync()
        {
            var q = _db.DossiersImport.AsNoTracking();
            if (Statut != null) q = q.Where(d => d.Statut == Statut);
            if (!string.IsNullOrWhiteSpace(Recherche))
            {
                var r = Recherche.Trim();
                q = q.Where(d => d.Numero.Contains(r) || (d.ReferenceDouane != null && d.ReferenceDouane.Contains(r))
                              || (d.Fournisseur != null && d.Fournisseur.Nom.Contains(r)) || (d.Provenance != null && d.Provenance.Contains(r)));
            }
            Dossiers = await q.OrderByDescending(d => d.Date).ThenByDescending(d => d.Id).Take(500)
                .Select(d => new Ligne(d.Id, d.Numero, d.Date, d.Fournisseur != null ? d.Fournisseur.Nom : null, d.ModeChargement, d.Provenance,
                    d.Lignes.Count, d.Lignes.Sum(l => l.ValeurTnd), d.Lignes.Sum(l => l.CoutRevientTotal), d.Statut))
                .ToListAsync();
        }
    }
}
