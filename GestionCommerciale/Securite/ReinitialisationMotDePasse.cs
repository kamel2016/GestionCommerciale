using System.Text;
using GestionCommerciale.Data;
using GestionCommerciale.Infrastructure;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace GestionCommerciale.Securite
{
    /// <summary>
    /// S33 : mot de passe oublié en libre-service. Un lien valable une heure est envoyé par e-mail ; la page de demande répond
    /// toujours la même chose (on ne révèle pas si une adresse a un compte). Un compte désactivé ne reçoit rien. Au plus un
    /// e-mail par compte toutes les 5 minutes. Le lien est construit sur l'adresse publique configurée, jamais sur l'en-tête Host.
    /// </summary>
    public class ReinitialisationMotDePasse
    {
        public const string ActionEnvoi = "Lien mot de passe envoyé";
        public static readonly TimeSpan DelaiEntreEnvois = TimeSpan.FromMinutes(5);
        private readonly UserManager<IdentityUser> _users;
        private readonly IEnvoiCourriel _envoi;
        private readonly ReglagesCourriel _reglages;
        private readonly ApplicationDbContext _db;
        private readonly Journal _journal;

        public ReinitialisationMotDePasse(UserManager<IdentityUser> users, IEnvoiCourriel envoi, IOptions<ReglagesCourriel> reglages, ApplicationDbContext db, Journal journal)
        {
            _users = users; _envoi = envoi; _reglages = reglages.Value; _db = db; _journal = journal;
        }

        public string? AdresseApplication
        {
            get
            {
                var a = _reglages.AdresseApplication;
                if (string.IsNullOrWhiteSpace(a)) a = Environment.GetEnvironmentVariable("RENDER_EXTERNAL_URL");
                return Uri.TryCreate(a?.Trim(), UriKind.Absolute, out var u) && (u.Scheme == Uri.UriSchemeHttps || u.Scheme == Uri.UriSchemeHttp)
                    ? u.GetLeftPart(UriPartial.Authority) : null;
            }
        }

        /// <summary>Vrai si le libre-service peut fonctionner : envoi d'e-mails configuré et adresse publique connue.</summary>
        public bool EstDisponible => _envoi.EstConfigure && AdresseApplication != null;

        /// <summary>Traite une demande. Ne dit jamais à l'appelant si l'adresse existe.</summary>
        public async Task DemanderAsync(string? email, CancellationToken ct = default)
        {
            email = email?.Trim() ?? "";
            if (!EstDisponible || !AdresseCourriel.EstValide(email)) return;
            var user = await _users.FindByEmailAsync(email);
            if (user == null || GestionComptes.EstDesactive(user))
            {
                await _journal.NoterAsync("Mot de passe oublié", "adresse sans compte actif", email);
                return;
            }
            var depuis = DateTime.Now - DelaiEntreEnvois;
            if (await _db.Journal.AnyAsync(j => j.Action == ActionEnvoi && j.Utilisateur == user.Email && j.Date >= depuis, ct)) return;

            var jeton = WebEncoders.Base64UrlEncode(Encoding.UTF8.GetBytes(await _users.GeneratePasswordResetTokenAsync(user)));
            var lien = $"{AdresseApplication}/Compte/Reinitialiser?email={Uri.EscapeDataString(user.Email!)}&jeton={jeton}";
            var texte = "Bonjour,\n\nUne demande de nouveau mot de passe a été faite pour votre compte de gestion commerciale.\n\n" +
                        $"Pour choisir un nouveau mot de passe, ouvrez ce lien (valable une heure, une seule fois) :\n{lien}\n\n" +
                        "Si vous n'êtes pas à l'origine de cette demande, ignorez ce message : votre mot de passe actuel reste valable.";
            try
            {
                await _envoi.EnvoyerAsync(new Courriel(user.Email!, null, "Nouveau mot de passe – gestion commerciale", texte, Array.Empty<PieceJointe>()), ct);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                await _journal.NoterAsync("Mot de passe oublié", "échec de l'envoi de l'e-mail", user.Email);
                return;
            }
            await _journal.NoterAsync(ActionEnvoi, "lien valable une heure", user.Email);
        }

        /// <summary>Change le mot de passe avec le jeton reçu. Renvoie null si c'est fait, sinon le message à afficher.</summary>
        public async Task<string?> ReinitialiserAsync(string? email, string? jeton, string? nouveau)
        {
            const string LienInvalide = "Ce lien n'est plus valable (plus d'une heure, déjà utilisé, ou incomplet). Refaites une demande.";
            var user = string.IsNullOrWhiteSpace(email) ? null : await _users.FindByEmailAsync(email.Trim());
            if (user == null || GestionComptes.EstDesactive(user) || string.IsNullOrWhiteSpace(jeton)) return LienInvalide;
            string decode;
            try { decode = Encoding.UTF8.GetString(WebEncoders.Base64UrlDecode(jeton)); }
            catch (FormatException) { return LienInvalide; }

            var r = await _users.ResetPasswordAsync(user, decode, nouveau ?? "");
            if (!r.Succeeded)
            {
                if (r.Errors.Any(e => e.Code == "InvalidToken")) return LienInvalide;
                return string.Join(" ", r.Errors.Select(e => GestionComptes.Traduire(e)));
            }
            await _users.ResetAccessFailedCountAsync(user);
            await _users.SetLockoutEndDateAsync(user, null);   // un blocage temporaire (trop d'essais) est levé ; un compte désactivé n'arrive pas ici
            await _journal.NoterAsync("Mot de passe réinitialisé", "par le lien envoyé par e-mail", user.Email);
            return null;
        }
    }
}
