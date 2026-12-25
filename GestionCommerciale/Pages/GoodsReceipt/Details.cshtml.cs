using GestionCommerciale.Data;
using GestionCommerciale.Models;
using GestionCommerciale.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;

namespace GestionCommerciale.Pages.GoodsReceipt
{
    /// <summary>S20 : fiche d'un bon de réception, avec sa validation (entrée en stock) et son annulation.</summary>
    public class DetailsModel : PageModel
    {
        private readonly ApplicationDbContext _context;
        private readonly AchatService _achats;

        public DetailsModel(ApplicationDbContext context, AchatService achats)
        {
            _context = context;
            _achats = achats;
        }

        public BonReception Bon { get; set; } = default!;
        /// <summary>S70 : numéros des dossiers d'importation (repris ou à reprendre), par identifiant.</summary>
        public Dictionary<int, string> Dossiers { get; set; } = new();
        /// <summary>S70 : brouillon dont la commande a un dossier d'importation clôturé (articles concernés).</summary>
        public int ArticlesAvecDossier { get; set; }

        public async Task<IActionResult> OnGetAsync(int id)
        {
            var b = await _context.BonsReception.AsNoTracking()
                .Include(x => x.Fournisseur).Include(x => x.FactureAchat)
                .Include(x => x.CommandeFournisseur)
                .Include(x => x.Lignes).ThenInclude(l => l.Article)
                .FirstOrDefaultAsync(x => x.Id == id);
            if (b == null) return NotFound();
            Bon = b;
            var ids = b.Lignes.Where(l => l.DossierImportId != null).Select(l => l.DossierImportId!.Value).ToList();
            if (b.Statut == Enums.StatutBonReception.Brouillon)
            {
                var couts = await DossierImportService.CoutsPourCommandeAsync(_context, b.CommandeFournisseurId);
                ArticlesAvecDossier = b.Lignes.Count(l => couts.ContainsKey(l.ArticleId));
                ids.AddRange(couts.Values.Select(c => c.DossierId));
            }
            Dossiers = await _context.DossiersImport.AsNoTracking().Where(d => ids.Contains(d.Id)).ToDictionaryAsync(d => d.Id, d => d.Numero);
            return Page();
        }

        public async Task<IActionResult> OnPostValiderAsync(int id, decimal? fraisApproche, int? depotId = null)
        {
            var (succes, erreur) = await _achats.ValiderReceptionAsync(id, fraisApproche ?? 0m, depotId);
            TempData[succes ? "Succes" : "Erreur"] = succes ? "Bon de réception validé : le stock a été mis à jour." : erreur;
            return RedirectToPage(new { id });
        }

        public async Task<IActionResult> OnPostAnnulerAsync(int id)
        {
            var (succes, erreur) = await _achats.AnnulerReceptionAsync(id);
            TempData[succes ? "Succes" : "Erreur"] = succes ? "Bon de réception annulé." : erreur;
            return RedirectToPage(new { id });
        }
    }
}
