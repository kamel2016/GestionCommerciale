using GestionCommerciale.Data;
using GestionCommerciale.Models;
using GestionCommerciale.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;

namespace GestionCommerciale.Pages.GoodsReceipt
{
    /// <summary>
    /// S20 : saisie d'une réception à partir d'une commande confirmée. Le bon est créé en brouillon : le stock n'entre qu'à sa validation.
    /// Prix et TVA viennent de la commande ; seules les quantités reçues sont saisies.
    /// </summary>
    public class CreateModel : PageModel
    {
        private readonly ApplicationDbContext _context;
        private readonly AchatService _achats;

        public CreateModel(ApplicationDbContext context, AchatService achats)
        {
            _context = context;
            _achats = achats;
        }

        public sealed record CommandeChoix(int Id, string Numero, string Fournisseur, DateTime Date);
        public sealed record LigneAffichee(int LigneId, string Article, int Commandee, int Recue, int Reste, decimal PrixUnitaire, decimal TauxTVA);

        [BindProperty(SupportsGet = true)] public int? CommandeId { get; set; }
        [BindProperty] public DateTime DateReception { get; set; } = DateTime.Today;
        [BindProperty] public string? ReferenceFournisseur { get; set; }
        [BindProperty] public string? Commentaire { get; set; }
        /// <summary>Quantité reçue par ligne de commande (clé : identifiant de la ligne).</summary>
        [BindProperty] public Dictionary<int, int?> Quantites { get; set; } = new();

        public List<CommandeChoix> Commandes { get; set; } = new();
        public CommandeFournisseur? Commande { get; set; }
        public List<LigneAffichee> Lignes { get; set; } = new();
        public string? Erreur { get; set; }

        public async Task<IActionResult> OnGetAsync()
        {
            await ChargerAsync(initialiserQuantites: true);
            return CommandeId != null && Commande == null ? NotFound() : Page();
        }

        public async Task<IActionResult> OnPostAsync()
        {
            if (CommandeId == null) return RedirectToPage();
            var saisies = Quantites.Where(q => q.Value is not null and not 0)
                .Select(q => new AchatService.LigneReceptionSaisie(q.Key, q.Value!.Value)).ToList();
            var (bon, erreur) = await _achats.CreerReceptionAsync(CommandeId.Value, DateReception, ReferenceFournisseur, Commentaire, saisies,
                User.Identity?.Name ?? "Système");
            if (bon != null)
            {
                TempData["Succes"] = $"Bon de réception {bon.NumeroInterne} créé en brouillon. Vérifiez-le puis validez-le pour faire entrer le stock.";
                return RedirectToPage("Details", new { id = bon.Id });
            }
            Erreur = erreur;
            await ChargerAsync(initialiserQuantites: false);
            return Page();
        }

        private async Task ChargerAsync(bool initialiserQuantites)
        {
            Commandes = await _context.CommandesFournisseur.AsNoTracking()
                .Where(c => AchatService.StatutsAutorisantUneReception.Contains(c.Statut))
                .OrderBy(c => c.Fournisseur.Nom).ThenBy(c => c.DateCommande)
                .Select(c => new CommandeChoix(c.Id, c.NumeroCommande, c.Fournisseur.Nom, c.DateCommande))
                .ToListAsync();
            if (CommandeId == null) return;

            Commande = await _context.CommandesFournisseur.AsNoTracking()
                .Include(c => c.Fournisseur)
                .Include(c => c.LignesCommande).ThenInclude(l => l.Article)
                .FirstOrDefaultAsync(c => c.Id == CommandeId);
            if (Commande == null) return;

            var reste = await _achats.ResteAReceptionnerAsync(Commande.Id);
            Lignes = Commande.LignesCommande.OrderBy(l => l.Id)
                .Select(l => new LigneAffichee(l.Id, l.Article.Reference + " - " + l.Article.Libelle, l.Quantite, l.QuantiteRecue,
                    reste.GetValueOrDefault(l.Id), l.PrixUnitaire, l.TauxTVA))
                .ToList();
            if (initialiserQuantites)
                Quantites = Lignes.ToDictionary(l => l.LigneId, l => (int?)l.Reste);   // par défaut : tout le reste est reçu
        }
    }
}
