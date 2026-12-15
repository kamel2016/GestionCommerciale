using GestionCommerciale.Data;
using GestionCommerciale.Enums;
using GestionCommerciale.Services.Interface;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;

namespace GestionCommerciale.Pages.Factures
{
    /// <summary>Facture directe d'un client passager (sans bon de livraison). Le stock ne sort qu'à la validation de la facture.</summary>
    public class CreateDirecteModel : PageModel
    {
        private readonly ApplicationDbContext _db;
        private readonly IFactureService _factureService;

        public CreateDirecteModel(ApplicationDbContext db, IFactureService factureService)
        {
            _db = db;
            _factureService = factureService;
        }

        public class LigneSaisie
        {
            public int? ArticleId { get; set; }
            public int? Quantite { get; set; }
        }

        [BindProperty] public int? ClientId { get; set; }
        [BindProperty] public List<LigneSaisie> Lignes { get; set; } = new() { new LigneSaisie { Quantite = 1 } };

        public List<SelectListItem> Clients { get; set; } = new();
        public List<SelectListItem> Articles { get; set; } = new();
        public string? Erreur { get; set; }

        public async Task OnGetAsync() => await ChargerListesAsync();

        public async Task<IActionResult> OnPostAsync()
        {
            // Les lignes vides (aucun article choisi) sont ignorées ; une ligne avec article mais sans quantité est refusée par le service.
            var saisies = (Lignes ?? new()).Where(l => l.ArticleId != null).Select(l => (l.ArticleId!.Value, l.Quantite ?? 0)).ToList();

            if (ClientId == null)
                Erreur = "Veuillez choisir un client passager.";
            else
            {
                try
                {
                    var facture = await _factureService.CreerDirecteAsync(ClientId.Value, saisies);
                    return RedirectToPage("Details", new { id = facture.Id });
                }
                catch (InvalidOperationException ex)
                {
                    Erreur = ex.Message;
                }
            }

            await ChargerListesAsync();
            if (Lignes == null || Lignes.Count == 0) Lignes = new() { new LigneSaisie { Quantite = 1 } };
            return Page();
        }

        private async Task ChargerListesAsync()
        {
            Clients = await _db.Clients.AsNoTracking()
                .Where(c => c.EstActif && c.ModeFacturation == ModeFacturation.Passager)
                .OrderBy(c => c.Nom)
                .Select(c => new SelectListItem { Value = c.Id.ToString(), Text = c.Code + " - " + c.Nom })
                .ToListAsync();

            Articles = await _db.Articles.AsNoTracking()
                .Where(a => a.EstActif)
                .OrderBy(a => a.Libelle)
                .Select(a => new SelectListItem { Value = a.ID.ToString(), Text = a.Reference + " - " + a.Libelle + " (stock : " + a.Quantite + ")" })
                .ToListAsync();
        }
    }
}
