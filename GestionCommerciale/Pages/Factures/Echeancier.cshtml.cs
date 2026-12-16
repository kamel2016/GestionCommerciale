using GestionCommerciale.Data;
using GestionCommerciale.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;

namespace GestionCommerciale.Pages.Factures
{
    /// <summary>Échéancier : factures validées non soldées, par retard décroissant, avec totaux par tranche. Lecture seule.</summary>
    public class EcheancierModel : PageModel
    {
        private readonly ApplicationDbContext _db;
        private readonly EcheancierService _service;

        public EcheancierModel(ApplicationDbContext db, EcheancierService service)
        {
            _db = db;
            _service = service;
        }

        [BindProperty(SupportsGet = true)] public int? ClientId { get; set; }

        public EcheancierResultat Resultat { get; set; } = new();
        public List<SelectListItem> Clients { get; set; } = new();
        public DateTime Aujourdhui { get; set; }

        public async Task OnGetAsync()
        {
            Aujourdhui = DateTime.Today;
            Resultat = await _service.ListerAsync(Aujourdhui, ClientId);
            Clients = await _db.Clients.AsNoTracking().OrderBy(c => c.Nom)
                .Select(c => new SelectListItem { Value = c.Id.ToString(), Text = c.Code + " - " + c.Nom }).ToListAsync();
        }

        public static string Libelle(TrancheRetard t) => t switch
        {
            TrancheRetard.NonEchue => "Non échues",
            TrancheRetard.De1A30 => "1 à 30 jours",
            TrancheRetard.De31A60 => "31 à 60 jours",
            TrancheRetard.De61A90 => "61 à 90 jours",
            _ => "Plus de 90 jours"
        };
    }
}
