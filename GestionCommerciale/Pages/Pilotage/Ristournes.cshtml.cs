using GestionCommerciale.Data;
using GestionCommerciale.Helpers;
using GestionCommerciale.Models;
using GestionCommerciale.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;

namespace GestionCommerciale.Pages.Pilotage
{
    /// <summary>S53 : paliers de ristourne, suivi du chiffre d'affaires annuel par client, ristournes accordées.</summary>
    public class RistournesModel : PageModel
    {
        private readonly ApplicationDbContext _db;
        private readonly RistourneService _service;
        private readonly Securite.Journal _journal;
        public RistournesModel(ApplicationDbContext db, RistourneService service, Securite.Journal journal) { _db = db; _service = service; _journal = journal; }

        [BindProperty(SupportsGet = true)] public int Annee { get; set; } = DateTime.Today.Year;

        public List<PalierRistourne> Paliers { get; private set; } = new();
        public List<LigneRistourne> Lignes { get; private set; } = new();
        public decimal TotalAcquis => Lignes.Where(l => l.Accordee == null).Sum(l => l.MontantHt);
        public decimal TotalAccorde => Lignes.Where(l => l.Accordee != null).Sum(l => l.Accordee!.MontantHt);
        public bool AnneeTerminee => Annee < DateTime.Today.Year;

        [BindProperty] public decimal? Seuil { get; set; }
        [BindProperty] public decimal? Pourcent { get; set; }
        [BindProperty] public VersementRistourne Versement { get; set; } = VersementRistourne.Avoir;
        [BindProperty] public string? Note { get; set; }

        public async Task OnGetAsync() => await ChargerAsync();

        public async Task<IActionResult> OnPostPalierAsync()
        {
            if (Seuil is not (> 0 and < 1_000_000_000)) ModelState.AddModelError(nameof(Seuil), "Saisissez un chiffre d'affaires annuel HT supérieur à zéro.");
            if (Pourcent is not (> 0 and < 100)) ModelState.AddModelError(nameof(Pourcent), "La ristourne doit être comprise entre 0 et 100 % (exclus).");
            if (!ModelState.IsValid) { await ChargerAsync(); return Page(); }
            var seuil = Math.Round(Seuil!.Value, 3); var pct = Math.Round(Pourcent!.Value, 2);
            var existant = await _db.PaliersRistourne.FirstOrDefaultAsync(p => p.Seuil == seuil);
            if (existant != null) existant.Pourcent = pct; else _db.PaliersRistourne.Add(new PalierRistourne { Seuil = seuil, Pourcent = pct });
            await _db.SaveChangesAsync();
            await _journal.NoterAsync("Ristournes", $"Palier : dès {seuil:0.###} DT HT, {pct:0.##} %");
            TempData["Succes"] = $"Palier enregistré : dès {Helpers.FormatMontants.Dinars(seuil)} DT HT, {pct.ToString("0.##", Fr)} %.";
            return RedirectToPage(new { Annee });
        }

        public async Task<IActionResult> OnPostSupprimerPalierAsync(int id)
        {
            var p = await _db.PaliersRistourne.FirstOrDefaultAsync(x => x.Id == id);
            if (p != null)
            {
                _db.PaliersRistourne.Remove(p);
                await _db.SaveChangesAsync();
                await _journal.NoterAsync("Ristournes", $"Palier supprimé (dès {p.Seuil:0.###} DT HT, {p.Pourcent:0.##} %)");
                TempData["Succes"] = "Palier supprimé.";
            }
            return RedirectToPage(new { Annee });
        }

        public async Task<IActionResult> OnPostAccorderAsync(int clientId)
        {
            var (r, erreur) = await _service.AccorderAsync(clientId, Annee, Versement, Note, User.Identity?.Name);
            if (r == null) { TempData["Erreur"] = erreur; return RedirectToPage(new { Annee }); }
            await _journal.NoterAsync("Ristournes", $"Ristourne {r.Annee} accordée au client n° {r.ClientId} : {r.MontantHt:0.000} DT HT ({r.Pourcent:0.##} %), {r.Versement.Libelle()}");
            TempData["Succes"] = $"Ristourne {r.Annee} enregistrée : {Helpers.FormatMontants.Dinars(r.MontantHt)} DT HT. Établissez maintenant le document de versement ({Versement.Libelle().ToLowerInvariant()}).";
            return RedirectToPage(new { Annee });
        }

        private static readonly System.Globalization.CultureInfo Fr = new("fr-FR");

        private async Task ChargerAsync()
        {
            if (Annee < 2000 || Annee > DateTime.Today.Year) Annee = DateTime.Today.Year;
            Paliers = await _service.PaliersAsync();
            Lignes = await _service.ListerAsync(Annee);
        }
    }
}
