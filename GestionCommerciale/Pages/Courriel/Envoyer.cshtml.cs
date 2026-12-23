using System.ComponentModel.DataAnnotations;
using GestionCommerciale.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace GestionCommerciale.Pages.Courriel
{
    /// <summary>S28 : envoi d'une facture, d'un avoir ou d'un devis par e-mail, PDF joint. Destinataire, objet et message modifiables.</summary>
    public class EnvoyerModel : PageModel
    {
        private readonly CourrielDocuments _courriel;
        public EnvoyerModel(CourrielDocuments courriel) => _courriel = courriel;

        public BrouillonCourriel Brouillon { get; private set; } = default!;
        public bool EstConfigure => _courriel.EstConfigure;
        public string? Expediteur => _courriel.Expediteur;

        [BindProperty, Display(Name = "À")] public string? A { get; set; }
        [BindProperty, Display(Name = "Copie à")] public string? Copie { get; set; }
        [BindProperty, Display(Name = "Objet")] public string? Objet { get; set; }
        [BindProperty, Display(Name = "Message")] public string? Texte { get; set; }

        private async Task<IActionResult?> ChargerAsync(DocumentEnvoye type, int id)
        {
            try
            {
                var b = await _courriel.PreparerAsync(type, id);
                if (b == null) return NotFound();
                Brouillon = b;
                return null;
            }
            catch (InvalidOperationException ex)
            {
                TempData["Erreur"] = ex.Message;
                return Redirect(type switch { DocumentEnvoye.Facture => $"/Factures/Details/{id}", DocumentEnvoye.Avoir => $"/Avoirs/Details/{id}", _ => $"/Devis/Details/{id}" });
            }
        }

        public async Task<IActionResult> OnGetAsync(DocumentEnvoye type, int id)
        {
            var refus = await ChargerAsync(type, id);
            if (refus != null) return refus;
            A = Brouillon.A; Objet = Brouillon.Objet; Texte = Brouillon.Texte;
            return Page();
        }

        public async Task<IActionResult> OnPostAsync(DocumentEnvoye type, int id, CancellationToken ct)
        {
            var refus = await ChargerAsync(type, id);
            if (refus != null) return refus;
            try
            {
                var message = await _courriel.EnvoyerAsync(type, id, A ?? "", Copie, Objet ?? "", Texte ?? "", ct);
                TempData[type == DocumentEnvoye.Devis ? "Succes" : "Message"] = message;
                return Redirect(Brouillon.PageRetour);
            }
            catch (InvalidOperationException ex)
            {
                ModelState.AddModelError(string.Empty, ex.Message);
                return Page();
            }
        }
    }
}
