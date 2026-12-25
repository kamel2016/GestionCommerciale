using GestionCommerciale.Data;
using GestionCommerciale.Enums;
using GestionCommerciale.Models;
using GestionCommerciale.Models.Enums;
using GestionCommerciale.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;

namespace GestionCommerciale.Pages.Factures
{
    public class IndexModel : PageModel
    {
        private readonly ApplicationDbContext _db;
        public IndexModel(ApplicationDbContext db) => _db = db;

        public List<Facture> Factures { get; set; } = new();

        [BindProperty(SupportsGet = true)] public string? Recherche { get; set; }
        [BindProperty(SupportsGet = true)] public StatutFacture? Statut { get; set; }
        /// <summary>S66 : paiement (factures validées seulement), échéance dépassée, période.</summary>
        [BindProperty(SupportsGet = true)] public StatutPaiement? Paiement { get; set; }
        [BindProperty(SupportsGet = true)] public bool EnRetard { get; set; }
        [BindProperty(SupportsGet = true)] public DateTime? Du { get; set; }
        [BindProperty(SupportsGet = true)] public DateTime? Au { get; set; }
        /// <summary>S23 : listes paginées (25 lignes par page), filtres conservés d'une page à l'autre.</summary>
        public const int TaillePage = 25;
        [BindProperty(SupportsGet = true)] public int? PageIndex { get; set; }
        public GestionCommerciale.Helpers.PaginationVue Pagination { get; set; } = default!;

        [TempData] public string? Message { get; set; }
        [TempData] public string? Erreur { get; set; }

        public bool FiltreActif => !string.IsNullOrWhiteSpace(Recherche) || Statut.HasValue || Paiement.HasValue || EnRetard || Du.HasValue || Au.HasValue;

        /// <summary>Filtres en cours (pagination, export Excel, retour après une action groupée).</summary>
        public Dictionary<string, string?> Filtres() => new()
        {
            ["Recherche"] = Recherche, ["Statut"] = Statut?.ToString(), ["Paiement"] = Paiement?.ToString(),
            ["EnRetard"] = EnRetard ? "true" : null, ["Du"] = Du?.ToString("yyyy-MM-dd"), ["Au"] = Au?.ToString("yyyy-MM-dd")
        };

        public async Task OnGetAsync()
        {
            var q = Requete();

            var total = await q.CountAsync();
            var page = GestionCommerciale.Helpers.PaginationVue.Borner(PageIndex, total, TaillePage);
            Factures = await q.Skip((page - 1) * TaillePage).Take(TaillePage)
                              .ToListAsync();
            Pagination = new GestionCommerciale.Helpers.PaginationVue(page, Math.Max(1, (int)Math.Ceiling(total / (double)TaillePage)), total, Filtres());
        }

        /// <summary>Filtres et tri de la liste (partagés avec l'export Excel).</summary>
        private IQueryable<Facture> Requete()
        {
            var q = _db.Factures.Include(f => f.Client).AsQueryable();
            if (!string.IsNullOrWhiteSpace(Recherche))
            {
                var r = Recherche.Trim();
                q = q.Where(f => (f.Numero != null && f.Numero.Contains(r))
                              || (f.Client != null && f.Client.Nom.Contains(r)));
            }
            if (Statut.HasValue)
                q = q.Where(f => f.Statut == Statut.Value);
            if (Paiement.HasValue)
                q = q.Where(f => f.Statut == StatutFacture.Validee && f.StatutPaiement == Paiement.Value);
            if (EnRetard)
            {
                var aujourdhui = DateTime.Today;
                q = q.Where(f => f.Statut == StatutFacture.Validee && f.StatutPaiement != StatutPaiement.Payee
                              && f.DateEcheance != null && f.DateEcheance < aujourdhui);
            }
            if (Du.HasValue) q = q.Where(f => f.Date >= Du.Value.Date);
            if (Au.HasValue) { var fin = Au.Value.Date.AddDays(1); q = q.Where(f => f.Date < fin); }
            return q.OrderByDescending(f => f.Date).ThenByDescending(f => f.Id);
        }

        /// <summary>S33 : la liste filtrée, toutes pages, en Excel. Reste à payer : seulement pour une facture validée.</summary>
        public async Task<IActionResult> OnGetExcelAsync() => Excel(await Requete().AsNoTracking().Take(GestionCommerciale.Helpers.ExportListe.MaxLignes).ToListAsync());

        private static FileContentResult Excel(List<Facture> factures)
            => GestionCommerciale.Helpers.ExportListe.Fichier("Factures", "Factures",
                new[] { "Numéro", "Date", "Échéance", "Client", "Statut", "Total HT", "TVA", "Total TTC", "Avoirs", "Encaissé", "Retenue reçue", "Reste à payer" },
                factures.Select(f => new object?[] { f.Numero ?? $"Brouillon n° {f.Id}", f.Date, f.DateEcheance, f.Client?.Nom, GestionCommerciale.Helpers.LibelleEnum.Libelle(f.Statut),
                    f.TotalHt, f.TotalTva, f.TotalTtc, f.TotalAvoirs, f.MontantRegle, f.RetenueRecue, f.Statut == StatutFacture.Validee ? f.ResteAPayer : null }).ToList());

        // ---- S66 : actions sur les factures cochées ----

        private IActionResult Retour(BilanGroupe bilan, string singulier, string pluriel)
        {
            Message = bilan.Message(singulier, pluriel);
            if (bilan.Refus.Count > 0) Erreur = string.Join("\n", bilan.Refus);
            return RedirectToPage(Filtres().Where(kv => kv.Value != null).ToDictionary(kv => kv.Key, kv => (object?)kv.Value));
        }

        public async Task<IActionResult> OnPostValiderAsync(int[] ids, [FromServices] ActionsGroupeesService groupe)
            => Retour(await groupe.ValiderFacturesAsync(ids), "facture validée", "factures validées");

        public async Task<IActionResult> OnPostEnvoyerAsync(int[] ids, [FromServices] ActionsGroupeesService groupe)
            => Retour(await groupe.EnvoyerFacturesAsync(ids, HttpContext.RequestAborted), "facture envoyée par e-mail", "factures envoyées par e-mail");

        public async Task<IActionResult> OnPostPdfAsync(int[] ids, [FromServices] ActionsGroupeesService groupe)
        {
            var (pdf, bilan) = await groupe.PdfFacturesAsync(ids);
            if (pdf == null) return Retour(bilan, "", "");
            return File(pdf, "application/pdf", $"Factures-{DateTime.Now:yyyyMMdd-HHmm}.pdf");
        }

        public async Task<IActionResult> OnPostExcelAsync(int[] ids)
        {
            var liste = ActionsGroupeesService.Selection(ids, out var erreur);
            if (liste == null) return Retour(BilanGroupe.Vide(erreur!), "", "");
            return Excel(await _db.Factures.Include(f => f.Client).AsNoTracking().Where(f => liste.Contains(f.Id))
                .OrderByDescending(f => f.Date).ThenByDescending(f => f.Id).ToListAsync());
        }
    }
}
