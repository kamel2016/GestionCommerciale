using GestionCommerciale.Data;
using GestionCommerciale.Enums;
using GestionCommerciale.Helpers;
using GestionCommerciale.Services.Interface;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;

namespace GestionCommerciale.Pages.Devis
{
    public class IndexModel : PageModel
    {
        private readonly ApplicationDbContext _db;
        private readonly IDevisService _devis;
        public IndexModel(ApplicationDbContext db, IDevisService devis) { _db = db; _devis = devis; }

        public const int TaillePage = 25;
        [BindProperty(SupportsGet = true)] public string? Recherche { get; set; }
        [BindProperty(SupportsGet = true)] public StatutDevis? Statut { get; set; }
        [BindProperty(SupportsGet = true)] public int? PageIndex { get; set; }

        public List<Models.Devis> Devis { get; private set; } = new();
        public Dictionary<StatutDevis, int> Compteurs { get; private set; } = new();
        public int Total { get; private set; }
        public PaginationVue Pagination { get; private set; } = default!;

        /// <summary>Les versions remplacées ne figurent que sur la fiche du devis qui les remplace.</summary>
        public static readonly StatutDevis[] Onglets =
            { StatutDevis.Brouillon, StatutDevis.Envoye, StatutDevis.Accepte, StatutDevis.Transforme, StatutDevis.Refuse, StatutDevis.Expire };

        public async Task OnGetAsync()
        {
            await _devis.MarquerExpiresAsync();

            Compteurs = await _db.Devis.Where(d => d.Statut != StatutDevis.Remplace)
                .GroupBy(d => d.Statut).Select(g => new { g.Key, N = g.Count() }).ToDictionaryAsync(x => x.Key, x => x.N);
            Total = Compteurs.Values.Sum();

            var q = _db.Devis.AsNoTracking().Include(d => d.Client).Where(d => d.Statut != StatutDevis.Remplace);
            if (Statut.HasValue) q = q.Where(d => d.Statut == Statut.Value);
            if (!string.IsNullOrWhiteSpace(Recherche))
            {
                var r = Recherche.Trim().ToLower();
                q = q.Where(d => d.Numero.ToLower().Contains(r)
                              || (d.Client != null && d.Client.Nom.ToLower().Contains(r))
                              || (d.NomProspect != null && d.NomProspect.ToLower().Contains(r)));
            }

            var total = await q.CountAsync();
            var page = PaginationVue.Borner(PageIndex, total, TaillePage);
            Devis = await q.OrderByDescending(d => d.DateDevis).ThenByDescending(d => d.Id)
                .Skip((page - 1) * TaillePage).Take(TaillePage).ToListAsync();
            Pagination = new PaginationVue(page, Math.Max(1, (int)Math.Ceiling(total / (double)TaillePage)), total,
                new Dictionary<string, string?> { ["Recherche"] = Recherche, ["Statut"] = Statut?.ToString() });
        }

        public static string ClasseStatut(StatutDevis s) => s switch
        {
            StatutDevis.Accepte => "statut statut-ok",
            StatutDevis.Transforme => "statut statut-info",
            StatutDevis.Envoye => "statut statut-attente",
            StatutDevis.Refuse or StatutDevis.Expire => "statut statut-annule",
            _ => "statut statut-neutre"
        };

        public static string ClasseCachet(StatutDevis s) => s switch
        {
            StatutDevis.Accepte => "cachet cachet-ok",
            StatutDevis.Transforme or StatutDevis.Envoye => "cachet cachet-info",
            StatutDevis.Refuse or StatutDevis.Expire => "cachet cachet-annule",
            _ => "cachet"
        };
    }
}
