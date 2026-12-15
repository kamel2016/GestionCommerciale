using GestionCommerciale.Data;
using GestionCommerciale.Enums;
using GestionCommerciale.Models;
using GestionCommerciale.Services.Interface;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;

namespace GestionCommerciale.Pages.Factures
{
    /// <summary>Facture mensuelle d'un client en compte : on choisit le client et le mois, on coche les bons de livraison à regrouper.</summary>
    public class CreateMensuelleModel : PageModel
    {
        private readonly ApplicationDbContext _db;
        private readonly IFactureService _factureService;

        public CreateMensuelleModel(ApplicationDbContext db, IFactureService factureService)
        {
            _db = db;
            _factureService = factureService;
        }

        [BindProperty(SupportsGet = true)] public int? ClientId { get; set; }

        /// <summary>Mois choisi, au format « aaaa-MM » (champ HTML de type month). Par défaut : le mois précédent.</summary>
        [BindProperty(SupportsGet = true)] public string? Mois { get; set; }

        [BindProperty] public List<int> BlIds { get; set; } = new();

        public List<SelectListItem> Clients { get; set; } = new();
        public List<BonLivraison> Bons { get; set; } = new();
        public bool Recherche { get; set; }
        public string? Erreur { get; set; }

        public async Task OnGetAsync()
        {
            await ChargerClientsAsync();
            if (string.IsNullOrWhiteSpace(Mois)) Mois = DateTime.Today.AddMonths(-1).ToString("yyyy-MM");
            if (ClientId != null) await ChargerBonsAsync();
        }

        public async Task<IActionResult> OnPostAsync()
        {
            if (ClientId == null)
                Erreur = "Veuillez choisir un client.";
            else if (BlIds.Count == 0)
                Erreur = "Cochez au moins un bon de livraison.";
            else
            {
                try
                {
                    var facture = await _factureService.CreerMensuelleAsync(ClientId.Value, BlIds);
                    return RedirectToPage("Details", new { id = facture.Id });
                }
                catch (InvalidOperationException ex)
                {
                    Erreur = ex.Message;
                }
            }

            await ChargerClientsAsync();
            if (ClientId != null) await ChargerBonsAsync();
            return Page();
        }

        private async Task ChargerClientsAsync()
        {
            Clients = await _db.Clients.AsNoTracking()
                .Where(c => c.EstActif && c.ModeFacturation == ModeFacturation.EnCompte)
                .OrderBy(c => c.Nom)
                .Select(c => new SelectListItem { Value = c.Id.ToString(), Text = c.Code + " - " + c.Nom })
                .ToListAsync();
        }

        private async Task ChargerBonsAsync()
        {
            if (!DateTime.TryParseExact(Mois + "-01", "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture,
                    System.Globalization.DateTimeStyles.None, out var debut))
            {
                Erreur ??= "Mois invalide : choisissez un mois.";   // ne masque pas un refus déjà affiché
                return;
            }
            Recherche = true;
            Bons = await _factureService.BonsAFacturerAsync(ClientId!.Value, debut.Year, debut.Month);
        }
    }
}
