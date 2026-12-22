using GestionCommerciale.Data;
using GestionCommerciale.Models;
using GestionCommerciale.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;

namespace GestionCommerciale.Pages.Commande_Fournisseur
{
    /// <summary>S20 : fiche d'une commande fournisseur, ses réceptions, et ses actions selon le statut.</summary>
    public class DetailsModel : PageModel
    {
        private readonly ApplicationDbContext _context;
        private readonly AchatService _achats;

        public DetailsModel(ApplicationDbContext context, AchatService achats)
        {
            _context = context;
            _achats = achats;
        }

        public CommandeFournisseur Commande { get; set; } = default!;
        public List<BonReception> Receptions { get; set; } = new();
        public Dictionary<int, int> Reste { get; set; } = new();

        public async Task<IActionResult> OnGetAsync(int id)
        {
            var c = await _context.CommandesFournisseur.AsNoTracking()
                .Include(x => x.Fournisseur)
                .Include(x => x.LignesCommande).ThenInclude(l => l.Article)
                .FirstOrDefaultAsync(x => x.Id == id);
            if (c == null) return NotFound();
            Commande = c;
            Receptions = await _context.BonsReception.AsNoTracking()
                .Where(b => b.CommandeFournisseurId == id).OrderBy(b => b.Id).ToListAsync();
            Reste = await _achats.ResteAReceptionnerAsync(id);
            return Page();
        }

        public async Task<IActionResult> OnPostConfirmerAsync(int id)
        {
            var (succes, erreur) = await _achats.ConfirmerCommandeAsync(id);
            TempData[succes ? "Succes" : "Erreur"] = succes ? "Commande confirmée : les réceptions sont maintenant possibles." : erreur;
            return RedirectToPage(new { id });
        }
    }
}
