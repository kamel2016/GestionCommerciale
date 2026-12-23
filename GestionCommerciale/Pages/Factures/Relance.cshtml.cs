using System.ComponentModel.DataAnnotations;
using GestionCommerciale.Infrastructure;
using GestionCommerciale.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace GestionCommerciale.Pages.Factures
{
    /// <summary>S29 : relance d'un client : lettre PDF, e-mail (lettre et factures jointes) ou appel noté au journal.</summary>
    public class RelanceModel : PageModel
    {
        private readonly RelanceService _relances;
        private readonly IEnvoiCourriel _envoi;
        public RelanceModel(RelanceService relances, IEnvoiCourriel envoi) { _relances = relances; _envoi = envoi; }

        public DossierRelance Dossier { get; private set; } = default!;
        public bool EnvoiConfigure => _relances.EnvoiConfigure;
        public string? Expediteur => _envoi.Expediteur;

        [BindProperty, Display(Name = "À")] public string? A { get; set; }
        [BindProperty, Display(Name = "Copie à")] public string? Copie { get; set; }
        [BindProperty, Display(Name = "Objet")] public string? Objet { get; set; }
        [BindProperty, Display(Name = "Texte de la relance")] public string? Texte { get; set; }
        [BindProperty, Display(Name = "Compte rendu de l'appel")] public string? NoteAppel { get; set; }

        private async Task<bool> ChargerAsync(int clientId)
        {
            var d = await _relances.DossierAsync(clientId, DateTime.Today);
            if (d == null) return false;
            Dossier = d;
            return true;
        }

        public async Task<IActionResult> OnGetAsync(int clientId)
        {
            if (!await ChargerAsync(clientId)) return NotFound();
            A = Dossier.Client.Email;
            Objet = $"Relance – factures impayées – {Dossier.Societe.RaisonSociale}";
            Texte = RelanceService.TexteParDefaut(Dossier);
            return Page();
        }

        public async Task<IActionResult> OnPostLettreAsync(int clientId)
        {
            if (!await ChargerAsync(clientId)) return NotFound();
            if (Dossier.Factures.Count == 0) { ModelState.AddModelError(string.Empty, "Ce client n'a plus de facture en retard."); return Page(); }
            await _relances.NoterAsync(Dossier, "lettre PDF");
            return File(RelanceService.LettrePdf(Dossier, Texte ?? RelanceService.TexteParDefaut(Dossier), Dossier.Societe.LogoContenu),
                "application/pdf", $"Relance-{Dossier.Client.Nom}-{DateTime.Today:yyyy-MM-dd}.pdf");
        }

        public async Task<IActionResult> OnPostCourrielAsync(int clientId, CancellationToken ct)
        {
            if (!await ChargerAsync(clientId)) return NotFound();
            try
            {
                TempData["Succes"] = await _relances.EnvoyerAsync(Dossier, A ?? "", Copie, Objet ?? "Relance", Texte ?? "", ct);
                return RedirectToPage("Relances");
            }
            catch (InvalidOperationException ex)
            {
                ModelState.AddModelError(string.Empty, ex.Message);
                return Page();
            }
        }

        public async Task<IActionResult> OnPostAppelAsync(int clientId)
        {
            if (!await ChargerAsync(clientId)) return NotFound();
            var note = string.IsNullOrWhiteSpace(NoteAppel) ? "" : " : " + NoteAppel.Trim().ReplaceLineEndings(" ");
            await _relances.NoterAsync(Dossier, "appel téléphonique" + (note.Length > 400 ? note[..400] : note));
            TempData["Succes"] = $"Appel noté pour {Dossier.Client.Nom}.";
            return RedirectToPage("Relances");
        }
    }
}
