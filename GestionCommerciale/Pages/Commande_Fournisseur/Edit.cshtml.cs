using GestionCommerciale.Data;
using GestionCommerciale.Enums;
using GestionCommerciale.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;

namespace GestionCommerciale.Pages.Commande_Fournisseur
{
    /// <summary>S20 : modification d'un brouillon de commande (« En attente »), par AchatService.</summary>
    public class EditModel : PageModel
    {
        private readonly ApplicationDbContext _context;
        private readonly AchatService _achats;

        public EditModel(ApplicationDbContext context, AchatService achats)
        {
            _context = context;
            _achats = achats;
        }

        [BindProperty] public FormulaireCommande Saisie { get; set; } = new();
        public ListesCommande Listes { get; set; } = new();
        public string Numero { get; set; } = "";
        public string? Erreur { get; set; }

        public async Task<IActionResult> OnGetAsync(int id)
        {
            var c = await _context.CommandesFournisseur.AsNoTracking().Include(x => x.LignesCommande).FirstOrDefaultAsync(x => x.Id == id);
            if (c == null) return NotFound();
            if (c.Statut != StatutCommande.EnAttente)
            {
                TempData["Erreur"] = "Seule une commande en attente (brouillon) peut être modifiée.";
                return RedirectToPage("Details", new { id });
            }
            Numero = c.NumeroCommande;
            Saisie = new FormulaireCommande
            {
                FournisseurId = c.FournisseurId,
                DateLivraisonPrevue = c.DateLivraisonPrevue,
                Commentaire = c.Commentaire,
                Lignes = c.LignesCommande.OrderBy(l => l.Id)
                    .Select(l => new FormulaireCommande.Ligne { ArticleId = l.ArticleId, Quantite = l.Quantite, PrixUnitaireHT = l.PrixUnitaire }).ToList()
            };
            if (Saisie.Lignes.Count == 0) Saisie.Lignes.Add(new FormulaireCommande.Ligne { Quantite = 1 });
            Listes = await ListesCommande.ChargerAsync(_context, c.FournisseurId);
            return Page();
        }

        public async Task<IActionResult> OnPostAsync(int id)
        {
            var lignes = Saisie.Lignes.Where(l => l.ArticleId != null)
                .Select(l => new AchatService.LigneCommandeSaisie(l.ArticleId!.Value, l.Quantite ?? 0, l.PrixUnitaireHT ?? 0m)).ToList();
            var (succes, erreur) = await _achats.ModifierCommandeAsync(id, Saisie.FournisseurId ?? 0, Saisie.DateLivraisonPrevue, Saisie.Commentaire, lignes);
            if (succes)
            {
                TempData["Succes"] = "Commande modifiée.";
                return RedirectToPage("Details", new { id });
            }
            Erreur = erreur;
            Numero = await _context.CommandesFournisseur.Where(c => c.Id == id).Select(c => c.NumeroCommande).FirstOrDefaultAsync() ?? "";
            if (Saisie.Lignes.Count == 0) Saisie.Lignes.Add(new FormulaireCommande.Ligne { Quantite = 1 });
            Listes = await ListesCommande.ChargerAsync(_context, Saisie.FournisseurId);
            return Page();
        }
    }
}
