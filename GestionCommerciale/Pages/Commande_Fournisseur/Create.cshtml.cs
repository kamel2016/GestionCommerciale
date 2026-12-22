using GestionCommerciale.Data;
using GestionCommerciale.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace GestionCommerciale.Pages.Commande_Fournisseur
{
    /// <summary>S20 : création d'une commande fournisseur (brouillon « En attente »), par AchatService.</summary>
    public class CreateModel : PageModel
    {
        private readonly ApplicationDbContext _context;
        private readonly AchatService _achats;

        public CreateModel(ApplicationDbContext context, AchatService achats)
        {
            _context = context;
            _achats = achats;
        }

        [BindProperty] public FormulaireCommande Saisie { get; set; } = new();
        public ListesCommande Listes { get; set; } = new();
        public string? Erreur { get; set; }

        public async Task OnGetAsync(int? fournisseurId)
        {
            Saisie.FournisseurId = fournisseurId;
            Listes = await ListesCommande.ChargerAsync(_context);
        }

        public async Task<IActionResult> OnPostAsync()
        {
            var lignes = Saisie.Lignes.Where(l => l.ArticleId != null)
                .Select(l => new AchatService.LigneCommandeSaisie(l.ArticleId!.Value, l.Quantite ?? 0, l.PrixUnitaireHT ?? 0m)).ToList();
            var (commande, erreur) = await _achats.CreerCommandeAsync(Saisie.FournisseurId ?? 0, Saisie.DateLivraisonPrevue, Saisie.Commentaire, lignes);
            if (commande != null)
            {
                TempData["Succes"] = $"Commande {commande.NumeroCommande} créée. Confirmez-la quand elle est envoyée au fournisseur.";
                return RedirectToPage("Details", new { id = commande.Id });
            }
            Erreur = erreur;
            if (Saisie.Lignes.Count == 0) Saisie.Lignes.Add(new FormulaireCommande.Ligne { Quantite = 1 });
            Listes = await ListesCommande.ChargerAsync(_context);
            return Page();
        }
    }
}
