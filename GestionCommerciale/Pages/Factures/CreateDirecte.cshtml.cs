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
    /// <summary>Facture directe d'un client passager (sans bon de livraison). Le stock ne sort qu'à la validation de la facture.</summary>
    public class CreateDirecteModel : PageModel
    {
        private readonly ApplicationDbContext _db;
        private readonly IFactureService _factureService;
        private readonly IClientService _clientService;

        public CreateDirecteModel(ApplicationDbContext db, IFactureService factureService, IClientService clientService)
        {
            _db = db;
            _factureService = factureService;
            _clientService = clientService;
        }

        public class LigneSaisie
        {
            public int? ArticleId { get; set; }
            public int? Quantite { get; set; }
        }

        [BindProperty] public int? ClientId { get; set; }

        // Nouveau client passager saisi sur la page (utilisé seulement si aucun client existant n'est choisi).
        [BindProperty] public string? NouveauNom { get; set; }
        [BindProperty] public string? NouveauMatricule { get; set; }
        [BindProperty] public string? NouvelleAdresse { get; set; }
        [BindProperty] public List<LigneSaisie> Lignes { get; set; } = new() { new LigneSaisie { Quantite = 1 } };

        public List<SelectListItem> Clients { get; set; } = new();
        public List<SelectListItem> Articles { get; set; } = new();
        public string? Erreur { get; set; }

        public async Task OnGetAsync() => await ChargerListesAsync();

        public async Task<IActionResult> OnPostAsync()
        {
            // Les lignes vides (aucun article choisi) sont ignorées ; une ligne avec article mais sans quantité est refusée par le service.
            var saisies = (Lignes ?? new()).Where(l => l.ArticleId != null).Select(l => (l.ArticleId!.Value, l.Quantite ?? 0)).ToList();

            if (ClientId == null && string.IsNullOrWhiteSpace(NouveauNom))
                Erreur = "Choisissez un client passager ou saisissez le nom d'un nouveau client.";
            else
            {
                if (ClientId == null)
                {
                    // Client passager créé ici : le code CLI-xxxxx est généré par le service, jamais saisi.
                    var nouveau = new Client
                    {
                        Nom = NouveauNom!, ModeFacturation = ModeFacturation.Passager,
                        MatriculeFiscale = NouveauMatricule, Adresse = NouvelleAdresse
                    };
                    var creation = await _clientService.CreerAsync(nouveau);
                    if (!creation.Succes)
                    {
                        Erreur = string.Join(" ", creation.Erreurs.Select(e => e.Message));
                        await ChargerListesAsync();
                        if (Lignes == null || Lignes.Count == 0) Lignes = new() { new LigneSaisie { Quantite = 1 } };
                        return Page();
                    }
                    ClientId = nouveau.Id;   // si la facture est refusée, un nouvel envoi réutilise ce client (pas de doublon)
                }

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
