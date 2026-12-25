using System.Text.Json;
using GestionCommerciale.Data;
using GestionCommerciale.Enums;
using GestionCommerciale.Models;
using GestionCommerciale.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;

namespace GestionCommerciale.Pages.Achats.Importations
{
    /// <summary>S70 : saisie d'un dossier d'importation (création ou modification d'un brouillon).</summary>
    public class EditModel : PageModel
    {
        private readonly ApplicationDbContext _db;
        private readonly DossierImportService _service;
        public EditModel(ApplicationDbContext db, DossierImportService service) { _db = db; _service = service; }

        [BindProperty] public DossierImport Saisie { get; set; } = new();
        public string? Numero { get; set; }
        public string? Erreur { get; set; }
        public List<SelectListItem> Fournisseurs { get; set; } = new();
        public List<SelectListItem> Devises { get; set; } = new();
        public List<SelectListItem> Commandes { get; set; } = new();
        public List<ArticleProposition> Articles { get; set; } = new();
        public List<string> Provenances { get; set; } = new();
        public string DonneesJson { get; set; } = "{}";
        public CleRepartition CleDefaut { get; set; }

        public record ArticleProposition(int Id, string Libelle, string? CodeNgp, decimal PoidsUnitaire, decimal VolumeUnitaire,
            int? DeviseId, decimal? PrixDevise, decimal PrixAchatHT);

        public async Task<IActionResult> OnGetAsync(int? id)
        {
            if (id != null)
            {
                var d = await _db.DossiersImport.AsNoTracking().Include(x => x.Lignes).Include(x => x.Charges).FirstOrDefaultAsync(x => x.Id == id);
                if (d == null) return NotFound();
                if (d.Statut != StatutDossierImport.Brouillon) return RedirectToPage("Details", new { id });
                d.Charges = d.Charges.OrderBy(c => c.Ordre).ToList();
                d.Lignes = d.Lignes.OrderBy(l => l.Id).ToList();
                Saisie = d;
                Numero = d.Numero;
            }
            await ChargerAsync();
            return Page();
        }

        public async Task<IActionResult> OnPostAsync(int? id)
        {
            Saisie.Id = id ?? 0;
            // Lignes ou charges laissées vides dans le formulaire : ignorées.
            Saisie.Lignes = Saisie.Lignes.Where(l => l.ArticleId > 0).ToList();
            Saisie.Charges = Saisie.Charges.Where(c => !string.IsNullOrWhiteSpace(c.Libelle) || c.Montant != 0).ToList();
            var (succes, erreur, nouvelId) = await _service.EnregistrerAsync(Saisie);
            if (succes)
            {
                TempData["Succes"] = "Dossier enregistré et calculé.";
                return RedirectToPage("Details", new { id = nouvelId });
            }
            Erreur = erreur;
            if (id != null) Numero = await _db.DossiersImport.Where(d => d.Id == id).Select(d => d.Numero).FirstOrDefaultAsync();
            await ChargerAsync();
            return Page();
        }

        /// <summary>Lignes d'une commande fournisseur, à reprendre dans le dossier (prix dans la devise du dossier).</summary>
        public async Task<IActionResult> OnGetLignesCommandeAsync(int commandeId, int? deviseId, decimal cours)
        {
            var lignes = await _db.Set<LigneCommandeFournisseur>().AsNoTracking()
                .Where(l => l.CommandeFournisseurId == commandeId)
                .Select(l => new { l.ArticleId, l.Quantite, l.PrixUnitaire, l.Article.DeviseAchatId, l.Article.PrixAchatDevise })
                .ToListAsync();
            if (cours <= 0) cours = 1;
            return new JsonResult(lignes.Select(l => new
            {
                articleId = l.ArticleId,
                quantite = l.Quantite,
                // Article acheté dans la devise du dossier : son prix en devise ; sinon le prix de la commande (dinars) converti.
                prix = deviseId != null && l.DeviseAchatId == deviseId && l.PrixAchatDevise is { } pd ? pd
                     : deviseId == null ? l.PrixUnitaire : Math.Round(l.PrixUnitaire / cours, 3, MidpointRounding.AwayFromZero)
            }));
        }

        private async Task ChargerAsync()
        {
            CleDefaut = await _db.ParametresSociete.Select(p => p.CleRepartitionImport).FirstOrDefaultAsync();
            Fournisseurs = await _db.Fournisseurs.AsNoTracking().Where(f => f.EstActif || f.Id == Saisie.FournisseurId).OrderBy(f => f.Nom)
                .Select(f => new SelectListItem(f.Nom, f.Id.ToString())).ToListAsync();
            var devises = await _db.Devises.AsNoTracking().Where(d => (d.Actif && !d.EstDevisePrincipale) || d.Id == Saisie.DeviseId)
                .OrderBy(d => d.Code).Select(d => new { d.Id, d.Code, d.Libelle }).ToListAsync();
            Devises = devises.Select(d => new SelectListItem($"{d.Code} – {d.Libelle}", d.Id.ToString())).ToList();
            // Dernier cours connu de chaque devise (table courte : regroupement en mémoire).
            var cours = (await _db.Set<TauxChange>().AsNoTracking().Select(t => new { t.DeviseId, t.Date, t.Id, t.Taux }).ToListAsync())
                .GroupBy(t => t.DeviseId).Select(g => g.OrderByDescending(t => t.Date).ThenByDescending(t => t.Id).First()).ToList();
            var fermees = new[] { StatutCommande.Annulee };
            Commandes = await _db.CommandesFournisseur.AsNoTracking().Where(c => !fermees.Contains(c.Statut))
                .OrderByDescending(c => c.DateCommande).Take(200)
                .Select(c => new SelectListItem(c.NumeroCommande + " – " + c.Fournisseur.Nom, c.Id.ToString())).ToListAsync();
            var ids = Saisie.Lignes.Select(l => l.ArticleId).ToList();
            Articles = await _db.Articles.AsNoTracking().Where(a => a.EstActif || ids.Contains(a.ID)).OrderBy(a => a.Libelle)
                .Select(a => new ArticleProposition(a.ID, a.Reference + " – " + a.Libelle, a.CodeNgp, a.PoidsUnitaireKg ?? 0,
                    a.VolumeUnitaireM3 ?? 0, a.DeviseAchatId, a.PrixAchatDevise, a.PrixAchatHT)).ToListAsync();
            var ngp = await _db.CodesNgp.AsNoTracking().Include(n => n.Provenances).Where(n => n.Actif).OrderBy(n => n.Code).ToListAsync();
            Provenances = ngp.SelectMany(n => n.Provenances.Select(p => p.Provenance)).Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(p => p).ToList();
            DonneesJson = JsonSerializer.Serialize(new
            {
                cours = cours.ToDictionary(c => c.DeviseId.ToString(), c => c.Taux),
                ngp = ngp.GroupBy(n => n.Code.ToUpperInvariant()).Select(g => g.First()).ToDictionary(n => n.Code.ToUpperInvariant(), n => new
                {
                    libelle = n.Libelle,
                    taux = n.TauxDroits,
                    provenances = n.Provenances.GroupBy(p => p.Provenance.Trim().ToLowerInvariant()).ToDictionary(g => g.Key, g => g.First().TauxDroits)
                })
            });
        }
    }
}
