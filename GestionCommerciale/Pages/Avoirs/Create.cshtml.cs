using GestionCommerciale.Data;
using GestionCommerciale.Enums;
using GestionCommerciale.Models;
using GestionCommerciale.Services.Interface;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;

namespace GestionCommerciale.Pages.Avoirs
{
    /// <summary>Création d'un avoir depuis une facture validée : quantités à créditer par ligne et retour en stock au choix.</summary>
    public class CreateModel : PageModel
    {
        private readonly ApplicationDbContext _db;
        private readonly IAvoirService _service;

        public CreateModel(ApplicationDbContext db, IAvoirService service)
        {
            _db = db;
            _service = service;
        }

        public class Saisie
        {
            public int LigneFactureId { get; set; }
            public int? Quantite { get; set; }
            public bool RetourStock { get; set; }
        }

        public record LigneProposee(int LigneFactureId, string Designation, decimal Facturee, decimal DejaCreditee, decimal Restante,
            decimal PrixUnitaireHt, decimal RemisePourcent, decimal TauxTva);

        [BindProperty] public string? Motif { get; set; }
        [BindProperty] public List<Saisie> Saisies { get; set; } = new();

        public Facture Facture { get; set; } = null!;
        public List<LigneProposee> Lignes { get; set; } = new();
        public string? Erreur { get; set; }

        public async Task<IActionResult> OnGetAsync(int factureId)
            => await ChargerAsync(factureId) ? Page() : NotFound();

        public async Task<IActionResult> OnPostAsync(int factureId)
        {
            // Une ligne laissée vide (ou à 0) n'est pas créditée ; une quantité négative est transmise au service, qui la refuse.
            var demandees = (Saisies ?? new()).Where(s => s.Quantite is not (null or 0))
                .Select(s => (s.LigneFactureId, s.Quantite!.Value, s.RetourStock)).ToList();
            try
            {
                var avoir = await _service.CreerAsync(factureId, Motif, demandees);
                return RedirectToPage("Details", new { id = avoir.Id });
            }
            catch (InvalidOperationException ex)
            {
                Erreur = ex.Message;
            }
            return await ChargerAsync(factureId) ? Page() : NotFound();
        }

        private async Task<bool> ChargerAsync(int factureId)
        {
            var f = await _db.Factures.AsNoTracking().Include(x => x.Client).Include(x => x.Lignes)
                .FirstOrDefaultAsync(x => x.Id == factureId);
            if (f == null) return false;
            Facture = f;

            var deja = (await _db.LignesAvoir.AsNoTracking()
                    .Where(l => l.Avoir.FactureId == factureId && l.Avoir.Statut != StatutAvoir.Annule)
                    .Select(l => new { l.LigneFactureId, l.Quantite }).ToListAsync())
                .GroupBy(l => l.LigneFactureId).ToDictionary(g => g.Key, g => g.Sum(l => l.Quantite));

            Lignes = f.Lignes.OrderBy(l => l.Id).Select(l =>
            {
                var d = deja.GetValueOrDefault(l.Id);
                return new LigneProposee(l.Id, l.Designation, l.Quantite, d, Math.Max(0, l.Quantite - d), l.PrixUnitaireHt, l.RemisePourcent, l.TauxTva);
            }).ToList();
            return true;
        }
    }
}
