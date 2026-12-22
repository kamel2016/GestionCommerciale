using GestionCommerciale.Data;
using GestionCommerciale.Models;
using GestionCommerciale.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;

namespace GestionCommerciale.Pages.Commande_Fournisseur
{
    /// <summary>S20 : annulation d'une commande fournisseur (jamais de suppression : la commande reste dans l'historique).</summary>
    public class DeleteModel : PageModel
    {
        private readonly ApplicationDbContext _context;
        private readonly AchatService _achats;

        public DeleteModel(ApplicationDbContext context, AchatService achats)
        {
            _context = context;
            _achats = achats;
        }

        public CommandeFournisseur Commande { get; set; } = default!;

        public async Task<IActionResult> OnGetAsync(int id)
        {
            var c = await _context.CommandesFournisseur.AsNoTracking().Include(x => x.Fournisseur).FirstOrDefaultAsync(x => x.Id == id);
            if (c == null) return NotFound();
            Commande = c;
            return Page();
        }

        public async Task<IActionResult> OnPostAsync(int id)
        {
            var (succes, erreur) = await _achats.AnnulerCommandeAsync(id);
            TempData[succes ? "Succes" : "Erreur"] = succes ? "Commande annulée." : erreur;
            return RedirectToPage("Details", new { id });
        }
    }
}
