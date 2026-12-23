using MailKit.Net.Smtp;
using MailKit.Security;
using Microsoft.Extensions.Options;
using MimeKit;

namespace GestionCommerciale.Infrastructure
{
    /// <summary>
    /// S28 : réglages du serveur d'envoi (section « Courriel »). Rien n'est dans le dépôt : sur le serveur, variables
    /// d'environnement Courriel__Serveur, Courriel__Port, Courriel__Securite, Courriel__Utilisateur, Courriel__MotDePasse,
    /// Courriel__Expediteur, Courriel__NomExpediteur. Sans serveur ni expéditeur, l'envoi est simplement indisponible.
    /// </summary>
    public class ReglagesCourriel
    {
        public const string Section = "Courriel";

        public string? Serveur { get; set; }
        public int Port { get; set; } = 587;
        /// <summary>« starttls » (port 587, par défaut), « ssl » (port 465) ou « aucune » (serveur interne seulement).</summary>
        public string Securite { get; set; } = "starttls";
        public string? Utilisateur { get; set; }
        public string? MotDePasse { get; set; }
        public string? Expediteur { get; set; }
        public string? NomExpediteur { get; set; }
        /// <summary>S33 : adresse publique de l'application (ex. https://gestion.ma-societe.tn), pour les liens envoyés par e-mail.
        /// Si absente, on prend RENDER_EXTERNAL_URL (fourni par Render). Jamais l'adresse de la requête : elle peut être falsifiée.</summary>
        public string? AdresseApplication { get; set; }

        public bool EstConfigure => !string.IsNullOrWhiteSpace(Serveur) && !string.IsNullOrWhiteSpace(Expediteur);
    }

    public record PieceJointe(string Nom, byte[] Contenu, string TypeMime = "application/pdf");

    public record Courriel(string A, string? Copie, string Objet, string Texte, IReadOnlyList<PieceJointe> Pieces, string? RepondreA = null);

    public interface IEnvoiCourriel
    {
        bool EstConfigure { get; }
        /// <summary>Nom de l'expéditeur tel qu'il apparaîtra (pour l'afficher avant l'envoi).</summary>
        string? Expediteur { get; }
        Task EnvoyerAsync(Courriel courriel, CancellationToken ct = default);
    }

    /// <summary>Adresses : une seule adresse valide par champ (contrôle avant tout envoi).</summary>
    public static class AdresseCourriel
    {
        public static bool EstValide(string? adresse)
            => !string.IsNullOrWhiteSpace(adresse) && MailboxAddress.TryParse(adresse.Trim(), out var m) && m.Address.Contains('@')
               && !adresse.Contains(',') && !adresse.Contains(';');
    }

    public class EnvoiCourrielSmtp : IEnvoiCourriel
    {
        private readonly ReglagesCourriel _reglages;
        public EnvoiCourrielSmtp(IOptions<ReglagesCourriel> reglages) => _reglages = reglages.Value;

        public bool EstConfigure => _reglages.EstConfigure;
        public string? Expediteur => _reglages.EstConfigure ? $"{_reglages.NomExpediteur} <{_reglages.Expediteur}>".Trim() : null;

        public async Task EnvoyerAsync(Courriel courriel, CancellationToken ct = default)
        {
            if (!EstConfigure) throw new InvalidOperationException("L'envoi d'e-mails n'est pas configuré sur ce serveur.");

            var message = new MimeMessage();
            message.From.Add(new MailboxAddress(_reglages.NomExpediteur ?? "", _reglages.Expediteur));
            message.To.Add(MailboxAddress.Parse(courriel.A.Trim()));
            if (!string.IsNullOrWhiteSpace(courriel.Copie)) message.Cc.Add(MailboxAddress.Parse(courriel.Copie.Trim()));
            if (!string.IsNullOrWhiteSpace(courriel.RepondreA)) message.ReplyTo.Add(MailboxAddress.Parse(courriel.RepondreA.Trim()));
            message.Subject = courriel.Objet;

            var corps = new BodyBuilder { TextBody = courriel.Texte };
            foreach (var p in courriel.Pieces) corps.Attachments.Add(p.Nom, p.Contenu, ContentType.Parse(p.TypeMime));
            message.Body = corps.ToMessageBody();

            using var smtp = new SmtpClient { Timeout = 30_000 };
            var securite = _reglages.Securite?.Trim().ToLowerInvariant() switch
            {
                "ssl" => SecureSocketOptions.SslOnConnect,
                "aucune" => SecureSocketOptions.None,
                _ => SecureSocketOptions.StartTls
            };
            await smtp.ConnectAsync(_reglages.Serveur, _reglages.Port, securite, ct);
            if (!string.IsNullOrWhiteSpace(_reglages.Utilisateur))
                await smtp.AuthenticateAsync(_reglages.Utilisateur, _reglages.MotDePasse ?? "", ct);
            await smtp.SendAsync(FormatOptions.Default, new MailKit.SendRequest(message), ct);   // API de MailKit 5
            await smtp.DisconnectAsync(true, ct);
        }
    }
}
