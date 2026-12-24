using GestionCommerciale.Data;
using GestionCommerciale.Services;
using GestionCommerciale.Services.Interface;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace GestionCommerciale.Pages.Clients
{
    /// <summary>Fiche client : coordonnées, conditions, et (S58) chiffre d'affaires, impayés, documents, ristourne, notes, relevé de compte.</summary>
    public class ClientDetailsModel : PageModel
    {
        private readonly IClientService _clientService;
        private readonly EncoursService? _encours;
        private readonly ApplicationDbContext? _db;
        private readonly Securite.Journal? _journal;

        public ClientDetailsModel(IClientService clientService, EncoursService? encours = null, ApplicationDbContext? db = null, Securite.Journal? journal = null)
        {
            _clientService = clientService;
            _encours = encours;
            _db = db;
            _journal = journal;
        }

        /// <summary>S35 : encours du client (null si le service n'est pas disponible).</summary>
        public Encours? Encours { get; private set; }
        /// <summary>S58 : vue d'ensemble (null hors application, dans de vieux tests).</summary>
        public VueClient? Vue { get; private set; }

        [BindProperty(SupportsGet = true)]
        public int? Id { get; set; }

        [BindProperty(SupportsGet = true)] public DateTime? Du { get; set; }
        [BindProperty(SupportsGet = true)] public DateTime? Au { get; set; }
        [BindProperty] public string? Notes { get; set; }

        public FicheClient Fiche { get; private set; } = null!;
        /// <summary>Nom du commercial attitré, s'il y en a un.</summary>
        public string? Commercial { get; private set; }
        public (DateTime Du, DateTime Au) Periode { get; private set; }

        public async Task<IActionResult> OnGetAsync(CancellationToken cancellationToken)
        {
            if (Id == null || Id <= 0)
            {
                TempData["ErrorMessage"] = "Client introuvable.";
                return RedirectToPage("./Index");
            }

            var fiche = await _clientService.ObtenirFicheAsync(Id.Value, cancellationToken);
            if (fiche == null)
            {
                TempData["ErrorMessage"] = "Client introuvable.";
                return RedirectToPage("./Index");
            }

            Fiche = fiche;
            Notes = fiche.Client.Notes;
            Periode = ReleveCompteService.PeriodeParDefaut(DateTime.Today);
            if (_encours != null) Encours = await _encours.EncoursAsync(Id.Value);
            if (_db != null)
            {
                Vue = await new FicheClientService(_db).VueAsync(Id.Value, DateTime.Today);
                if (fiche.Client.CommercialId is int cid)
                    Commercial = await Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions.FirstOrDefaultAsync(
                        _db.Commerciaux.Where(x => x.Id == cid).Select(x => x.Nom));
            }
            return Page();
        }

        /// <summary>Relevé de compte en PDF sur la période choisie (par défaut : depuis le 1er janvier).</summary>
        public async Task<IActionResult> OnGetReleveAsync()
        {
            if (_db == null || Id is not int id) return NotFound();
            var (du, au) = ReleveCompteService.PeriodeParDefaut(DateTime.Today);
            var service = new ReleveCompteService(_db);
            var releve = await service.ReleveAsync(id, Du ?? du, Au ?? au);
            if (releve == null) return NotFound();
            var pdf = QuestPDF.Fluent.GenerateExtensions.GeneratePdf(ReleveCompteService.Composer(releve));
            return File(pdf, "application/pdf", ReleveCompteService.NomFichier(releve));
        }

        public async Task<IActionResult> OnPostNotesAsync()
        {
            if (_db == null || Id is not int id) return NotFound();
            var client = await _db.Clients.FindAsync(id);
            if (client == null) return NotFound();
            var texte = string.IsNullOrWhiteSpace(Notes) ? null : Notes.Trim();
            if (texte?.Length > 2000) { TempData["ErrorMessage"] = "Notes trop longues : 2 000 caractères au plus."; return Redirect($"/clients/details/{id}#notes"); }
            client.Notes = texte;
            client.DateModification = DateTime.Now;
            await _db.SaveChangesAsync();
            if (_journal != null) await _journal.NoterAsync("Notes client", $"{client.Code} – {client.Nom}");
            TempData["SuccessMessage"] = "Notes enregistrées.";
            return Redirect($"/clients/details/{id}#notes");
        }
    }
}
