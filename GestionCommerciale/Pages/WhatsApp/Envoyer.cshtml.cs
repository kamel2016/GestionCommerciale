using System.ComponentModel.DataAnnotations;
using GestionCommerciale.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace GestionCommerciale.Pages.WhatsApp
{
    /// <summary>S42 : aperçu du message WhatsApp (numéro et texte modifiables), puis ouverture de WhatsApp ; l'envoi est noté au journal.</summary>
    public class EnvoyerModel : PageModel
    {
        private readonly WhatsAppService _whatsApp;
        private readonly RelanceService _relances;
        private readonly Securite.Journal _journal;
        public EnvoyerModel(WhatsAppService whatsApp, RelanceService relances, Securite.Journal journal) { _whatsApp = whatsApp; _relances = relances; _journal = journal; }

        public BrouillonWhatsApp Brouillon { get; private set; } = default!;
        [BindProperty, Display(Name = "Numéro WhatsApp")] public string? Telephone { get; set; }
        [BindProperty, Display(Name = "Message")] public string? Texte { get; set; }

        private string AdresseSite => $"{Request.Scheme}://{Request.Host}";

        private async Task<IActionResult?> ChargerAsync(DocumentWhatsApp type, int id)
        {
            try
            {
                var b = await _whatsApp.PreparerAsync(type, id, AdresseSite, DateTime.Today);
                if (b == null) return NotFound();
                Brouillon = b;
                return null;
            }
            catch (InvalidOperationException ex)
            {
                TempData[type == DocumentWhatsApp.Commande ? "Error" : "Erreur"] = ex.Message;
                return Redirect(type switch
                {
                    DocumentWhatsApp.Facture => $"/Factures/Details/{id}", DocumentWhatsApp.Avoir => $"/Avoirs/Details/{id}",
                    DocumentWhatsApp.Devis => $"/Devis/Details/{id}", DocumentWhatsApp.Commande => $"/Commande_Client/Details?id={id}",
                    DocumentWhatsApp.Releve => $"/clients/details/{id}",
                    _ => $"/Factures/Relance/{id}"
                });
            }
        }

        public async Task<IActionResult> OnGetAsync(DocumentWhatsApp type, int id)
        {
            var refus = await ChargerAsync(type, id);
            if (refus != null) return refus;
            Telephone = Brouillon.Numero != null ? "+" + Brouillon.Numero : null;
            Texte = Brouillon.Texte;
            return Page();
        }

        public async Task<IActionResult> OnPostAsync(DocumentWhatsApp type, int id)
        {
            var refus = await ChargerAsync(type, id);
            if (refus != null) return refus;
            var p = await _whatsApp.ParametresAsync();
            var numero = WhatsAppService.Numero(Telephone, p.IndicatifPays);
            if (numero == null) ModelState.AddModelError(nameof(Telephone), "Numéro invalide : saisissez le mobile du client (ex. : 22 333 444 ou +216 22 333 444).");
            if (string.IsNullOrWhiteSpace(Texte)) ModelState.AddModelError(nameof(Texte), "Le message est vide.");
            else if (Texte.Length > 3000) ModelState.AddModelError(nameof(Texte), "Message trop long (3 000 caractères au plus).");
            if (!ModelState.IsValid) return Page();

            if (type == DocumentWhatsApp.Relance && await _relances.DossierAsync(id, DateTime.Today) is { } dossier && dossier.Factures.Count > 0)
                await _relances.NoterAsync(dossier, $"WhatsApp au +{numero}");
            else
                await _journal.NoterAsync("WhatsApp", $"{Brouillon.Titre} ({Brouillon.Destinataire}) au +{numero}");
            return Redirect(WhatsAppService.LienWhatsApp(numero, Texte!.Replace("\r\n", "\n")));
        }
    }
}
