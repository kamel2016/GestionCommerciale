using System.Text;
using GestionCommerciale.Data;
using GestionCommerciale.Helpers;
using GestionCommerciale.Infrastructure;
using GestionCommerciale.Models;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace GestionCommerciale.Services
{
    /// <summary>
    /// S55 : alerte du matin. Chaque abonné reçoit par e-mail, une fois par jour à partir de l'heure réglée (heure de Tunis),
    /// sa liste « À faire aujourd'hui » (selon ses rôles) et, s'il y a lieu, les objectifs du mois. Texte simple, avec le lien
    /// de l'application. Rien n'est envoyé un jour où il n'y a rien à dire.
    /// </summary>
    public class AlerteMatinService
    {
        private readonly ApplicationDbContext _db;
        private readonly UserManager<IdentityUser> _users;
        private readonly TachesDuJourService _taches;
        private readonly ObjectifService _objectifs;
        private readonly IEnvoiCourriel _envoi;
        private readonly Securite.ReinitialisationMotDePasse _liens;
        private readonly ILogger<AlerteMatinService> _log;

        public AlerteMatinService(ApplicationDbContext db, UserManager<IdentityUser> users, TachesDuJourService taches, ObjectifService objectifs,
            IEnvoiCourriel envoi, Securite.ReinitialisationMotDePasse liens, ILogger<AlerteMatinService> log)
        { _db = db; _users = users; _taches = taches; _objectifs = objectifs; _envoi = envoi; _liens = liens; _log = log; }

        public static readonly string[] RolesConcernes = { Securite.Roles.Admin, Securite.Roles.Vente, Securite.Roles.Stock, Securite.Roles.Commercial };

        /// <summary>Heure de Tunis (UTC+1, sans heure d'été depuis 2009) ; repli sur UTC+1 si le fuseau n'est pas connu du serveur.</summary>
        public static DateTime HeureTunis(DateTime utc)
        {
            try { return TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utc, DateTimeKind.Utc), TimeZoneInfo.FindSystemTimeZoneById("Africa/Tunis")); }
            catch (TimeZoneNotFoundException) { return utc.AddHours(1); }
        }

        public bool EnvoiPossible => _envoi.EstConfigure;

        /// <summary>Le message du jour pour un utilisateur, ou null s'il n'y a rien à signaler.</summary>
        public async Task<Courriel?> ComposerAsync(IdentityUser user, DateTime jour)
        {
            if (string.IsNullOrWhiteSpace(user.Email) || !AdresseCourriel.EstValide(user.Email)) return null;
            var roles = await _users.GetRolesAsync(user);
            bool R(params string[] r) => r.Any(roles.Contains);
            var profil = new ProfilTaches(Ventes: R(Securite.Roles.Admin, Securite.Roles.Vente), Stock: R(Securite.Roles.Admin, Securite.Roles.Stock),
                Livraisons: R(Securite.Roles.Admin, Securite.Roles.Vente, Securite.Roles.Stock), Admin: R(Securite.Roles.Admin));
            var taches = profil.Ventes || profil.Stock ? await _taches.ListerAsync(jour, profil) : new List<TacheDuJour>();

            List<SuiviObjectif> objectifs = new();
            if (R(Securite.Roles.Admin))
                objectifs = (await _objectifs.SuiviAsync(jour.Year, jour.Month, jour)).Where(s => s.Objectif != null).ToList();
            else
            {
                var fiche = await _db.Commerciaux.AsNoTracking().FirstOrDefaultAsync(c => c.UtilisateurId == user.Id && c.EstActif);
                if (fiche != null) objectifs = (await _objectifs.SuiviAsync(jour.Year, jour.Month, jour, fiche.Id)).Where(s => s.Objectif != null).ToList();
            }
            if (taches.Count == 0 && objectifs.Count == 0) return null;

            var fr = new System.Globalization.CultureInfo("fr-FR");
            var adresse = _liens.AdresseApplication?.TrimEnd('/');
            var t = new StringBuilder();
            t.AppendLine($"Bonjour,").AppendLine();
            t.AppendLine($"Voici le point du {jour.ToString("dddd d MMMM yyyy", fr)}.").AppendLine();
            if (taches.Count > 0)
            {
                t.AppendLine("À FAIRE AUJOURD'HUI");
                foreach (var x in taches)
                {
                    t.Append(x.Urgence == UrgenceTache.Urgent ? "[URGENT] " : "- ").Append(x.Titre);
                    if (x.Montant is decimal m) t.Append($" — {FormatMontants.Dinars(m)} DT");
                    t.AppendLine().AppendLine($"  {x.Detail}");
                    if (adresse != null) t.AppendLine($"  {adresse}{x.Lien}");
                }
                t.AppendLine();
            }
            if (objectifs.Count > 0)
            {
                t.AppendLine($"OBJECTIFS DE {jour.ToString("MMMM", fr).ToUpperInvariant()}");
                foreach (var o in objectifs)
                {
                    t.Append($"- {o.Nom} : {FormatMontants.Dinars(o.Realise)} / {FormatMontants.Dinars(o.Objectif!.Value)} DT HT ({(o.Pourcent ?? 0).ToString("0", fr)} %)");
                    if (o.Projection is decimal p) t.Append($", fin de mois estimée {FormatMontants.Dinars(p)} DT");
                    t.AppendLine();
                }
                t.AppendLine();
            }
            if (adresse != null) t.AppendLine($"Ouvrir l'application : {adresse}/");
            t.AppendLine().AppendLine("Pour ne plus recevoir cet e-mail : menu, sous votre nom, « Alerte du matin ».");
            var urgents = taches.Count(x => x.Urgence == UrgenceTache.Urgent);
            var objet = $"À faire aujourd'hui : {taches.Count} point{(taches.Count > 1 ? "s" : "")}{(urgents > 0 ? $" dont {urgents} urgent{(urgents > 1 ? "s" : "")}" : "")}";
            if (taches.Count == 0) objet = "Vos objectifs du mois";
            return new Courriel(user.Email!, null, objet, t.ToString(), Array.Empty<PieceJointe>());
        }

        /// <summary>Envoie l'alerte aux abonnés qui ne l'ont pas encore reçue aujourd'hui, si l'heure est passée. Renvoie le nombre d'e-mails envoyés.</summary>
        public async Task<int> EnvoyerDuJourAsync(DateTime maintenantUtc, CancellationToken ct = default)
        {
            if (!_envoi.EstConfigure) return 0;
            var p = await _db.ParametresSociete.AsNoTracking().FirstOrDefaultAsync(ct);
            if (p == null || !p.AlerteMatinActive) return 0;
            var local = HeureTunis(maintenantUtc);
            if (local.Hour < p.AlerteMatinHeure || (local.DayOfWeek == DayOfWeek.Sunday && !p.AlerteMatinDimanche)) return 0;
            var jour = local.Date;

            var abonnes = await _db.AbonnementsAlerte.Where(a => a.DernierEnvoi == null || a.DernierEnvoi < jour).ToListAsync(ct);
            var envoyes = 0;
            foreach (var a in abonnes)
            {
                a.DernierEnvoi = jour;                                   // noté avant l'envoi : jamais deux e-mails le même jour
                await _db.SaveChangesAsync(ct);
                var user = await _users.FindByIdAsync(a.UtilisateurId);
                if (user == null || (user.LockoutEnd != null && user.LockoutEnd > DateTimeOffset.UtcNow)) continue;
                try
                {
                    var courriel = await ComposerAsync(user, jour);
                    if (courriel == null) continue;
                    await _envoi.EnvoyerAsync(courriel, ct);
                    envoyes++;
                }
                catch (Exception e) when (e is not OperationCanceledException)
                {
                    _log.LogWarning(e, "Alerte du matin non envoyée à l'utilisateur {Id}.", a.UtilisateurId);
                }
            }
            return envoyes;
        }
    }

    /// <summary>S55 : vérifie toutes les 5 minutes s'il faut envoyer l'alerte du matin. Ne fait rien sans serveur d'e-mails.</summary>
    public sealed class AlerteMatinTache : BackgroundService
    {
        private readonly IServiceScopeFactory _scopes;
        private readonly ILogger<AlerteMatinTache> _log;
        private readonly bool _coupee;
        public AlerteMatinTache(IServiceScopeFactory scopes, ILogger<AlerteMatinTache> log, IConfiguration config)
        { _scopes = scopes; _log = log; _coupee = string.Equals(config["AlerteMatin:Tache"], "non", StringComparison.OrdinalIgnoreCase); }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            if (_coupee) return;   // réglage AlerteMatin:Tache=non (tests)
            using var minuterie = new PeriodicTimer(TimeSpan.FromMinutes(5));
            do
            {
                try
                {
                    using var scope = _scopes.CreateScope();
                    var service = scope.ServiceProvider.GetRequiredService<AlerteMatinService>();
                    if (!service.EnvoiPossible) continue;
                    var n = await service.EnvoyerDuJourAsync(DateTime.UtcNow, stoppingToken);
                    if (n > 0) _log.LogInformation("Alerte du matin envoyée à {N} utilisateur(s).", n);
                }
                catch (Exception e) when (e is not OperationCanceledException)
                {
                    _log.LogWarning(e, "Alerte du matin : vérification impossible.");
                }
            } while (await minuterie.WaitForNextTickAsync(stoppingToken));
        }
    }
}
