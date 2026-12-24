using GestionCommerciale.Data;
using GestionCommerciale.Infrastructure;
using GestionCommerciale.Models;
using GestionCommerciale.Services;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;

namespace GestionCommerciale.Pages.Compte
{
    /// <summary>S55 : chaque utilisateur choisit de recevoir (ou non) l'alerte du matin, et peut s'envoyer un essai.</summary>
    public class AlerteMatinModel : PageModel
    {
        private readonly ApplicationDbContext _db;
        private readonly UserManager<IdentityUser> _users;
        private readonly AlerteMatinService _alerte;
        private readonly IEnvoiCourriel _envoi;
        private readonly Securite.Journal _journal;
        public AlerteMatinModel(ApplicationDbContext db, UserManager<IdentityUser> users, AlerteMatinService alerte, IEnvoiCourriel envoi, Securite.Journal journal)
        { _db = db; _users = users; _alerte = alerte; _envoi = envoi; _journal = journal; }

        public bool Abonne { get; private set; }
        public string? Email { get; private set; }
        public bool ServeurConfigure => _envoi.EstConfigure;
        public ParametresSociete Parametres { get; private set; } = new();

        private bool Concerne => AlerteMatinService.RolesConcernes.Any(User.IsInRole);

        public async Task<IActionResult> OnGetAsync()
        {
            if (!Concerne) return RedirectToPage("/Compte/AccesRefuse");
            await ChargerAsync();
            return Page();
        }

        public async Task<IActionResult> OnPostAsync(bool recevoir)
        {
            if (!Concerne) return RedirectToPage("/Compte/AccesRefuse");
            var id = _users.GetUserId(User)!;
            var a = await _db.AbonnementsAlerte.FirstOrDefaultAsync(x => x.UtilisateurId == id);
            if (recevoir && a == null)
                _db.AbonnementsAlerte.Add(new AbonnementAlerte { UtilisateurId = id });
            else if (!recevoir && a != null) _db.AbonnementsAlerte.Remove(a);
            await _db.SaveChangesAsync();
            await _journal.NoterAsync("Alerte du matin", recevoir ? "Abonnement" : "Désabonnement");
            TempData["Succes"] = recevoir ? "C'est noté : vous recevrez l'alerte chaque matin." : "Vous ne recevrez plus l'alerte du matin.";
            return RedirectToPage();
        }

        public async Task<IActionResult> OnPostEssaiAsync()
        {
            if (!Concerne) return RedirectToPage("/Compte/AccesRefuse");
            var user = await _users.GetUserAsync(User);
            if (user == null) return RedirectToPage("/Compte/AccesRefuse");
            if (!_envoi.EstConfigure) { TempData["Erreur"] = "L'envoi d'e-mails n'est pas configuré sur ce serveur."; return RedirectToPage(); }
            var courriel = await _alerte.ComposerAsync(user, AlerteMatinService.HeureTunis(DateTime.UtcNow).Date);
            if (courriel == null) { TempData["Succes"] = "Rien à signaler aujourd'hui : aucun e-mail n'aurait été envoyé."; return RedirectToPage(); }
            try
            {
                await _envoi.EnvoyerAsync(courriel);
                TempData["Succes"] = $"E-mail d'essai envoyé à {courriel.A}.";
            }
            catch (Exception)
            {
                TempData["Erreur"] = "L'e-mail n'a pas pu partir : vérifiez les réglages du serveur d'e-mails.";
            }
            return RedirectToPage();
        }

        private async Task ChargerAsync()
        {
            var id = _users.GetUserId(User)!;
            Abonne = await _db.AbonnementsAlerte.AnyAsync(x => x.UtilisateurId == id);
            Email = (await _users.GetUserAsync(User))?.Email;
            Parametres = await _db.ParametresSociete.AsNoTracking().FirstOrDefaultAsync() ?? new ParametresSociete();
        }
    }
}
