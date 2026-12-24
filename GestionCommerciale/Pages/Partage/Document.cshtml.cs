using GestionCommerciale.Data;
using GestionCommerciale.Enums;
using GestionCommerciale.Services;
using GestionCommerciale.Services.Interface;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;

namespace GestionCommerciale.Pages.Partage
{
    /// <summary>
    /// S42 : PDF d'un document ouvert depuis le lien d'un message WhatsApp, sans connexion. Le jeton est signé par l'application,
    /// limité dans le temps et à un seul document ; un document annulé ou remplacé n'est plus servi.
    /// </summary>
    [AllowAnonymous]
    public class DocumentModel : PageModel
    {
        private readonly ApplicationDbContext _db;
        private readonly WhatsAppService _whatsApp;
        private readonly IFacturePdfService _pdf;
        public DocumentModel(ApplicationDbContext db, WhatsAppService whatsApp, IFacturePdfService pdf) { _db = db; _whatsApp = whatsApp; _pdf = pdf; }

        public string? Societe { get; private set; }

        public async Task<IActionResult> OnGetAsync(string? t)
        {
            Response.Headers["X-Robots-Tag"] = "noindex, nofollow";
            Response.Headers["Referrer-Policy"] = "no-referrer";
            var doc = _whatsApp.Lire(t);
            if (doc is { } d)
            {
                var (type, id) = d;
                if (type == DocumentWhatsApp.Facture && await _db.Factures.AnyAsync(f => f.Id == id && f.Statut == StatutFacture.Validee))
                    return File(await _pdf.GenererAsync(id), "application/pdf");
                if (type == DocumentWhatsApp.Avoir && await _db.Avoirs.AnyAsync(a => a.Id == id && a.Statut == StatutAvoir.Valide))
                    return File(await _pdf.GenererAvoirAsync(id), "application/pdf");
                if (type == DocumentWhatsApp.Devis && await _db.Devis.AnyAsync(x => x.Id == id && x.Statut != StatutDevis.Remplace))
                    return File(await _pdf.GenererDevisAsync(id), "application/pdf");
                if (type == DocumentWhatsApp.Releve)   // S58 : relevé à la date d'ouverture du lien
                {
                    var (du, au) = ReleveCompteService.PeriodeParDefaut(DateTime.Today);
                    if (await new ReleveCompteService(_db).PdfAsync(id, du, au) is byte[] releve) return File(releve, "application/pdf");
                }
            }
            Societe = await _db.ParametresSociete.AsNoTracking().Select(p => p.RaisonSociale).FirstOrDefaultAsync();
            Response.StatusCode = StatusCodes.Status404NotFound;
            return Page();
        }
    }
}
