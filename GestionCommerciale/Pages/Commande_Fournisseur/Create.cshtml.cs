using GestionCommerciale.Data;
using GestionCommerciale.Enums;
using GestionCommerciale.Models;
using GestionCommerciale.Services.Interface;
using GestionCommerciale.ViewModel;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;

namespace GestionCommerciale.Pages.Commande_Fournisseur
{
    public class CreateModel : PageModel
    {
        private readonly ApplicationDbContext _context;
        private readonly INumerotationService _numerotation;

        public CreateModel(ApplicationDbContext context, INumerotationService numerotation)
        {
            _context = context;
            _numerotation = numerotation;
        }

        [BindProperty]
        public CommandeFournisseur CommandeFournisseur { get; set; } = default!;

        [BindProperty]
        public List<LigneCommandeFournisseurViewModel> LignesCommande { get; set; } = new();

        public SelectList Fournisseurs { get; set; } = default!;
        public List<Article> Articles { get; set; } = new();

        public async Task<IActionResult> OnGetAsync()
        {
            CommandeFournisseur = new CommandeFournisseur
            {
                DateCommande = DateTime.Now,
                Statut = StatutCommande.EnAttente
            };

            await LoadDataAsync();
            return Page();
        }

        public async Task<IActionResult> OnPostAsync()
        {
            // Les propriétés de navigation ne viennent pas du formulaire
            ModelState.Remove("CommandeFournisseur.Fournisseur");
            ModelState.Remove("CommandeFournisseur.LignesCommande");
            ModelState.Remove("CommandeFournisseur.BonsReception");
            // Le numéro n'est jamais saisi ni posté : il est attribué à l'enregistrement par le service de numérotation (plan a, lot 2).
            ModelState.Remove("CommandeFournisseur.NumeroCommande");

            if (!ModelState.IsValid)
            {
                await LoadDataAsync();
                return Page();
            }

            if (LignesCommande == null || !LignesCommande.Any())
            {
                ModelState.AddModelError("", "Veuillez ajouter au moins un article à la commande.");
                await LoadDataAsync();
                return Page();
            }

            CommandeFournisseur.MontantHT = LignesCommande.Sum(l => l.MontantLigne);
            CommandeFournisseur.MontantTVA = CommandeFournisseur.MontantHT * 0.20m;
            CommandeFournisseur.MontantTTC = CommandeFournisseur.MontantHT + CommandeFournisseur.MontantTVA;
            CommandeFournisseur.DateCreation = DateTime.Now;

            CommandeFournisseur.LignesCommande = LignesCommande.Select(l => new LigneCommandeFournisseur
            {
                ArticleId = l.ArticleId,
                Quantite = l.Quantite,
                PrixUnitaire = l.PrixUnitaire,
                MontantLigne = l.MontantLigne
            }).ToList();

            // Numéro attribué ICI (le numéro posté par le navigateur est ignoré), dans la même transaction que la commande :
            // annulé avec elle si l'enregistrement échoue (pas de trou).
            try
            {
                await using var transaction = await _context.Database.BeginTransactionAsync();
                CommandeFournisseur.NumeroCommande = await _numerotation.ProchainNumeroAsync("CF", DateTime.Today);
                _context.CommandesFournisseur.Add(CommandeFournisseur);
                await _context.SaveChangesAsync();
                await transaction.CommitAsync();
            }
            catch (Exception ex) when (Helpers.ErreursSql.EstInterblocage(ex))
            {
                // Victime d'un interblocage SQL Server (1205) : la transaction est annulée (rien n'est enregistré, le numéro est rendu).
                _context.ChangeTracker.Clear();
                ModelState.AddModelError(string.Empty, Helpers.ErreursSql.MessageInterblocage);
                await LoadDataAsync();
                return Page();
            }

            TempData["Success"] = "Commande fournisseur créée avec succès !";
            return RedirectToPage("./Index");
        }

        private async Task LoadDataAsync()
        {
            var fournisseurs = await _context.Fournisseurs
                .OrderBy(f => f.Nom)
                .ToListAsync();

            Fournisseurs = new SelectList(fournisseurs, "Id", "Nom");

            Articles = await _context.Articles
                .Where(a => a.EstActif)
                .OrderBy(a => a.Libelle)
                .ToListAsync();
        }

    }
}