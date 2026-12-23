using GestionCommerciale.Data;
using GestionCommerciale.Enums;
using GestionCommerciale.Services.Interface;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;

namespace GestionCommerciale.Pages.Devis
{
    public class DetailsModel : PageModel
    {
        private readonly ApplicationDbContext _db;
        private readonly IDevisService _devis;
        public DetailsModel(ApplicationDbContext db, IDevisService devis) { _db = db; _devis = devis; }

        public Models.Devis Devis { get; private set; } = default!;
        public List<Models.Devis> Versions { get; private set; } = new();
        public SelectList Clients { get; private set; } = default!;
        /// <summary>Client à présélectionner pour un prospect (retour de la création de sa fiche).</summary>
        [BindProperty(SupportsGet = true)] public int? Client { get; set; }

        public bool EstExpireNonMarque => Devis.Statut is StatutDevis.Brouillon && Devis.DateValidite.Date < DateTime.Today;

        public async Task<IActionResult> OnGetAsync(int id)
        {
            await _devis.MarquerExpiresAsync();
            var d = await _db.Devis.AsNoTracking()
                .Include(x => x.Client).Include(x => x.CommandeClient).Include(x => x.Lignes).ThenInclude(l => l.Article)
                .FirstOrDefaultAsync(x => x.Id == id);
            if (d == null) return NotFound();
            Devis = d;
            Versions = await _db.Devis.AsNoTracking().Where(x => x.Numero == d.Numero && x.Id != d.Id).OrderBy(x => x.Version).ToListAsync();
            if (d.ClientId == null && d.Statut == StatutDevis.Accepte)
            {
                var clients = await _db.Clients.AsNoTracking().Where(c => c.EstActif).OrderBy(c => c.Nom).Select(c => new { c.Id, c.Nom }).ToListAsync();
                Clients = new SelectList(clients, "Id", "Nom", Client);
            }
            return Page();
        }

        private async Task<IActionResult> ExecuterAsync(int id, Func<Task> action, string message)
        {
            try
            {
                await action();
                TempData["Succes"] = message;
            }
            catch (InvalidOperationException ex)
            {
                TempData["Erreur"] = ex.Message;
            }
            return RedirectToPage(new { id });
        }

        public Task<IActionResult> OnPostEnvoyerAsync(int id) => ExecuterAsync(id, () => _devis.EnvoyerAsync(id), "Devis marqué comme envoyé au client.");
        public Task<IActionResult> OnPostAccepterAsync(int id) => ExecuterAsync(id, () => _devis.AccepterAsync(id), "Devis accepté. Vous pouvez le transformer en commande.");
        public Task<IActionResult> OnPostRefuserAsync(int id) => ExecuterAsync(id, () => _devis.RefuserAsync(id), "Devis marqué comme refusé.");

        public async Task<IActionResult> OnPostNouvelleVersionAsync(int id)
        {
            try
            {
                var v = await _devis.NouvelleVersionAsync(id, User.Identity?.Name ?? "");
                TempData["Succes"] = $"Nouvelle version {v.NumeroComplet} créée en brouillon : modifiez-la puis envoyez-la.";
                return RedirectToPage(new { id = v.Id });
            }
            catch (InvalidOperationException ex)
            {
                TempData["Erreur"] = ex.Message;
                return RedirectToPage(new { id });
            }
        }

        public async Task<IActionResult> OnPostTransformerAsync(int id, int? clientId)
        {
            try
            {
                var c = await _devis.TransformerEnCommandeAsync(id, clientId, User.Identity?.Name ?? "");
                TempData["Success"] = $"Commande {c.NumeroCommande} créée depuis le devis. Vérifiez-la puis confirmez-la.";
                return RedirectToPage("/Commande_Client/Details", new { id = c.Id });
            }
            catch (InvalidOperationException ex)
            {
                TempData["Erreur"] = ex.Message;
                return RedirectToPage(new { id });
            }
        }
    }
}
