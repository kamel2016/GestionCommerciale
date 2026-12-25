using GestionCommerciale.Data;
using GestionCommerciale.Helpers;
using GestionCommerciale.Models;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;
using System.ComponentModel.DataAnnotations;

namespace GestionCommerciale.Pages.Parametres
{
    public class IndexModel : PageModel
    {
        private readonly ApplicationDbContext _db;
        private readonly IWebHostEnvironment _env;

        public IndexModel(ApplicationDbContext db, IWebHostEnvironment env)
        {
            _db = db;
            _env = env;
        }

        [BindProperty]
        public ParametresSociete Parametres { get; set; } = new();

        [BindProperty]
        public IFormFile? LogoFile { get; set; }

        [BindProperty]
        public bool SupprimerLogo { get; set; }

        [TempData]
        public string? Message { get; set; }

        public async Task OnGetAsync()
        {
            Parametres = await _db.ParametresSociete.AsNoTracking().FirstOrDefaultAsync()
                         ?? new ParametresSociete();
        }

        public async Task<IActionResult> OnPostAsync()
        {
            // LogoPath n'est pas saisi dans le formulaire : on l'ignore à la validation
            ModelState.Remove("Parametres.LogoPath");

            // S18c : mentions obligatoires des factures (contrôle applicatif, pas de contrainte en base)
            Parametres.MatriculeFiscale = MatriculeFiscal.Normaliser(Parametres.MatriculeFiscale);
            if (string.IsNullOrWhiteSpace(Parametres.MatriculeFiscale))
                ModelState.AddModelError("Parametres.MatriculeFiscale", "Le matricule fiscal est obligatoire.");
            else if (!MatriculeFiscal.EstValide(Parametres.MatriculeFiscale))
                ModelState.AddModelError("Parametres.MatriculeFiscale", MatriculeFiscal.MessageFormatInvalide);
            if (string.IsNullOrWhiteSpace(Parametres.Adresse))
                ModelState.AddModelError("Parametres.Adresse", "L'adresse est obligatoire.");

            if (!ModelState.IsValid) return Page();

            var existant = await _db.ParametresSociete.FirstOrDefaultAsync();
            if (existant == null)
            {
                existant = new ParametresSociete();
                _db.ParametresSociete.Add(existant);
            }

            existant.RaisonSociale = Parametres.RaisonSociale;
            existant.MatriculeFiscale = Parametres.MatriculeFiscale;
            existant.RegistreCommerce = Parametres.RegistreCommerce;
            existant.Adresse = Parametres.Adresse;
            existant.Telephone = Parametres.Telephone;
            existant.Email = Parametres.Email;
            existant.TauxTVADefaut = Parametres.TauxTVADefaut;
            existant.FodecDefaut = Parametres.FodecDefaut;
            existant.BaseTvaInclutFodec = Parametres.BaseTvaInclutFodec;
            existant.TauxFodec = Parametres.TauxFodec;
            existant.TauxRetenueSource = Parametres.TauxRetenueSource;
            existant.TimbreFiscal = Parametres.TimbreFiscal;
            existant.RetenueActive = Parametres.RetenueActive;
            existant.SeuilAlerteEspeces = Parametres.SeuilAlerteEspeces;
            existant.RemiseClientAutomatique = Parametres.RemiseClientAutomatique;   // S34
            existant.GrillesTarifairesActives = Parametres.GrillesTarifairesActives;
            existant.PrixDegressifsActifs = Parametres.PrixDegressifsActifs;
            existant.PromotionsActives = Parametres.PromotionsActives;                             // S52
            existant.RemiseMaximaleVendeur = Parametres.RemiseMaximaleVendeur;
            existant.ControlePlafondCredit = Parametres.ControlePlafondCredit;   // S35
            existant.EncoursInclutEffets = Parametres.EncoursInclutEffets;
            existant.EncoursInclutCommandes = Parametres.EncoursInclutCommandes;
            existant.PrixAchatSuitDerniereReception = Parametres.PrixAchatSuitDerniereReception;   // S36
            if (Enum.IsDefined(Parametres.CleRepartitionImport)) existant.CleRepartitionImport = Parametres.CleRepartitionImport;   // S70
            existant.MultiDepotsActif = Parametres.MultiDepotsActif;                               // S37
            existant.VenteAuCartonActive = Parametres.VenteAuCartonActive;
            existant.TourneesActives = Parametres.TourneesActives;                                 // S38
            existant.SignatureLivraisonObligatoire = Parametres.SignatureLivraisonObligatoire;     // S45
            existant.PhotoLivraisonObligatoire = Parametres.PhotoLivraisonObligatoire;             // S45
            existant.RetourAvoirAutoValide = Parametres.RetourAvoirAutoValide;                     // S46
            existant.ReapproSelonVentes = Parametres.ReapproSelonVentes;                           // S51
            existant.ReapproJoursHistorique = Parametres.ReapproJoursHistorique;
            existant.ReapproJoursCouverture = Parametres.ReapproJoursCouverture;
            existant.ReapproJoursSecurite = Parametres.ReapproJoursSecurite;
            existant.ReapproArrondiCarton = Parametres.ReapproArrondiCarton;
            existant.TacheJoursRemise = Parametres.TacheJoursRemise;                             // S55
            existant.TacheJoursDevis = Parametres.TacheJoursDevis;
            existant.TacheJoursPaiementFournisseur = Parametres.TacheJoursPaiementFournisseur;
            existant.TacheJoursRelanceUrgente = Parametres.TacheJoursRelanceUrgente;
            existant.AlerteMatinActive = Parametres.AlerteMatinActive;
            existant.AlerteMatinHeure = Parametres.AlerteMatinHeure;
            existant.AlerteMatinDimanche = Parametres.AlerteMatinDimanche;
            existant.CommissionSurEncaisse = Parametres.CommissionSurEncaisse;                     // S39
            existant.JoursProduitDormant = Parametres.JoursProduitDormant;
            existant.JoursSansVisite = Parametres.JoursSansVisite;   // S63
            existant.PortailClientsActif = Parametres.PortailClientsActif;                         // S40
            existant.DocumentsBilingues = Parametres.DocumentsBilingues;                           // S43
            existant.WhatsAppActif = Parametres.WhatsAppActif;                                     // S42
            existant.WhatsAppLienDocument = Parametres.WhatsAppLienDocument;
            existant.WhatsAppDureeLienJours = Parametres.WhatsAppDureeLienJours;
            existant.IndicatifPays = Parametres.IndicatifPays;

            // Gestion du logo (S19 : gardé en base ; un ancien fichier éventuel est supprimé)
            if (SupprimerLogo)
            {
                if (!string.IsNullOrEmpty(existant.LogoPath))
                    SupprimerFichierLogo(existant.LogoPath);
                existant.LogoPath = null;
                existant.LogoContenu = null;
                existant.LogoTypeMime = null;
            }

            if (LogoFile != null && LogoFile.Length > 0)
            {
                if (LogoFile.Length > LogoSociete.TailleMaximale)
                {
                    ModelState.AddModelError("LogoFile", "Le logo ne doit pas dépasser 2 Mo.");
                    return Page();
                }

                using var memoire = new MemoryStream();
                await LogoFile.CopyToAsync(memoire);
                var contenu = memoire.ToArray();
                var typeMime = LogoSociete.TypeMime(contenu);
                if (typeMime == null)
                {
                    ModelState.AddModelError("LogoFile", "Format non supporté : le fichier doit être une image PNG ou JPG.");
                    return Page();
                }

                if (!string.IsNullOrEmpty(existant.LogoPath))
                    SupprimerFichierLogo(existant.LogoPath);
                existant.LogoPath = null;
                existant.LogoContenu = contenu;
                existant.LogoTypeMime = typeMime;
            }

            await _db.SaveChangesAsync();
            Message = "Paramètres enregistrés avec succès.";
            return RedirectToPage();
        }

        private void SupprimerFichierLogo(string logoPath)
        {
            if (_env.WebRootPath == null) return;
            var physique = Path.Combine(_env.WebRootPath, logoPath.TrimStart('/').Replace('/', Path.DirectorySeparatorChar));
            if (System.IO.File.Exists(physique))
                System.IO.File.Delete(physique);
        }
    }
}