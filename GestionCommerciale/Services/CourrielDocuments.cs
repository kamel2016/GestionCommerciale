using System.Globalization;
using GestionCommerciale.Data;
using GestionCommerciale.Enums;
using GestionCommerciale.Infrastructure;
using GestionCommerciale.Services.Interface;
using Microsoft.EntityFrameworkCore;

namespace GestionCommerciale.Services
{
    public enum DocumentEnvoye { Facture, Avoir, Devis }

    /// <summary>Ce que la page d'envoi propose : destinataire, objet et message préremplis, nom de la pièce jointe.</summary>
    public record BrouillonCourriel(DocumentEnvoye Type, int Id, string Numero, string? A, string Objet, string Texte, string NomPiece, string PageRetour);

    /// <summary>
    /// S28 : envoi d'une facture, d'un avoir ou d'un devis en PDF par e-mail. Seuls les documents définitifs partent : facture et
    /// avoir validés, devis qui n'est pas remplacé. Un devis en brouillon envoyé par e-mail passe à « Envoyé ». Chaque envoi est
    /// noté au journal (document, destinataire).
    /// </summary>
    public class CourrielDocuments
    {
        private static readonly CultureInfo Fr = CultureInfo.GetCultureInfo("fr-FR");
        private readonly ApplicationDbContext _db;
        private readonly IFacturePdfService _pdf;
        private readonly IEnvoiCourriel _envoi;
        private readonly IDevisService _devis;
        private readonly Securite.Journal _journal;

        public CourrielDocuments(ApplicationDbContext db, IFacturePdfService pdf, IEnvoiCourriel envoi, IDevisService devis, Securite.Journal journal)
        {
            _db = db; _pdf = pdf; _envoi = envoi; _devis = devis; _journal = journal;
        }

        public bool EstConfigure => _envoi.EstConfigure;
        public string? Expediteur => _envoi.Expediteur;

        /// <summary>Prépare l'e-mail ; null si le document n'existe pas. Lève InvalidOperationException si son statut interdit l'envoi.</summary>
        public async Task<BrouillonCourriel?> PreparerAsync(DocumentEnvoye type, int id)
        {
            var societe = (await _db.ParametresSociete.AsNoTracking().FirstOrDefaultAsync())?.RaisonSociale ?? "";
            string Signature(string phrase) => $"Bonjour,\n\n{phrase}\n\nNous restons à votre disposition pour toute question.\n\nCordialement,\n{societe}";

            switch (type)
            {
                case DocumentEnvoye.Facture:
                {
                    var f = await _db.Factures.AsNoTracking().Include(x => x.Client).FirstOrDefaultAsync(x => x.Id == id);
                    if (f == null) return null;
                    if (f.Statut != StatutFacture.Validee) throw new InvalidOperationException("Seule une facture validée peut être envoyée.");
                    var echeance = f.DateEcheance != null ? $", à régler avant le {f.DateEcheance:dd/MM/yyyy}" : "";
                    return new BrouillonCourriel(type, id, f.Numero!, f.Client?.Email, $"Facture {f.Numero} – {societe}",
                        Signature($"Veuillez trouver ci-joint notre facture {f.Numero} du {f.Date:dd/MM/yyyy}, d'un montant de {f.TotalTtc.ToString("N3", Fr)} DT{echeance}."),
                        $"Facture-{f.Numero}.pdf", $"/Factures/Details/{id}");
                }
                case DocumentEnvoye.Avoir:
                {
                    var a = await _db.Avoirs.AsNoTracking().Include(x => x.Client).Include(x => x.Facture).FirstOrDefaultAsync(x => x.Id == id);
                    if (a == null) return null;
                    if (a.Statut != StatutAvoir.Valide) throw new InvalidOperationException("Seul un avoir validé peut être envoyé.");
                    return new BrouillonCourriel(type, id, a.Numero!, a.Client?.Email, $"Avoir {a.Numero} – {societe}",
                        Signature($"Veuillez trouver ci-joint notre avoir {a.Numero} du {a.Date:dd/MM/yyyy}, d'un montant de {a.TotalTtc.ToString("N3", Fr)} DT, sur la facture {a.Facture.Numero}."),
                        $"Avoir-{a.Numero}.pdf", $"/Avoirs/Details/{id}");
                }
                default:
                {
                    var d = await _db.Devis.AsNoTracking().Include(x => x.Client).FirstOrDefaultAsync(x => x.Id == id);
                    if (d == null) return null;
                    if (d.Statut == StatutDevis.Remplace) throw new InvalidOperationException("Ce devis a été remplacé par une nouvelle version : envoyez plutôt celle-ci.");
                    return new BrouillonCourriel(type, id, d.NumeroComplet, d.Client?.Email ?? d.EmailProspect, $"Devis {d.NumeroComplet} – {societe}",
                        Signature($"Veuillez trouver ci-joint notre devis {d.NumeroComplet} d'un montant de {d.MontantTTC.ToString("N3", Fr)} DT TTC, valable jusqu'au {d.DateValidite:dd/MM/yyyy}."),
                        $"Devis-{d.NumeroComplet}.pdf", $"/Devis/Details/{id}");
                }
            }
        }

        /// <summary>Envoie le document (PDF joint). Message de réussite à afficher, ou InvalidOperationException avec la cause.</summary>
        public async Task<string> EnvoyerAsync(DocumentEnvoye type, int id, string a, string? copie, string objet, string texte, CancellationToken ct = default)
        {
            if (!_envoi.EstConfigure) throw new InvalidOperationException("L'envoi d'e-mails n'est pas configuré sur ce serveur : voir Paramètres de la société.");
            if (!AdresseCourriel.EstValide(a)) throw new InvalidOperationException("Adresse du destinataire invalide (une seule adresse).");
            if (!string.IsNullOrWhiteSpace(copie) && !AdresseCourriel.EstValide(copie)) throw new InvalidOperationException("Adresse en copie invalide (une seule adresse).");
            if (string.IsNullOrWhiteSpace(objet)) throw new InvalidOperationException("Saisissez l'objet de l'e-mail.");

            var brouillon = await PreparerAsync(type, id) ?? throw new InvalidOperationException("Document introuvable.");
            var pdf = type switch
            {
                DocumentEnvoye.Facture => await _pdf.GenererAsync(id),
                DocumentEnvoye.Avoir => await _pdf.GenererAvoirAsync(id),
                _ => await _pdf.GenererDevisAsync(id)
            };
            var repondreA = (await _db.ParametresSociete.AsNoTracking().FirstOrDefaultAsync())?.Email;

            try
            {
                await _envoi.EnvoyerAsync(new Courriel(a, copie, objet.Trim(), texte ?? "", new[] { new PieceJointe(brouillon.NomPiece, pdf) },
                    AdresseCourriel.EstValide(repondreA) ? repondreA : null), ct);
            }
            catch (Exception ex) when (ex is not InvalidOperationException and not OperationCanceledException)
            {
                // Serveur injoignable, identifiants refusés, adresse rejetée… : rien n'est changé, le message dit quoi vérifier.
                throw new InvalidOperationException("L'e-mail n'a pas pu être envoyé (serveur d'envoi injoignable ou adresse refusée). Réessayez ou vérifiez les réglages d'envoi.", ex);
            }

            await _journal.NoterAsync("Envoi par e-mail", $"{type} {brouillon.Numero} à {a.Trim()}{(string.IsNullOrWhiteSpace(copie) ? "" : $" (copie {copie.Trim()})")}");

            if (type == DocumentEnvoye.Devis)
            {
                var statut = await _db.Devis.AsNoTracking().Where(d => d.Id == id).Select(d => d.Statut).SingleAsync(ct);
                if (statut == StatutDevis.Brouillon)
                {
                    await _devis.EnvoyerAsync(id);
                    return $"Devis {brouillon.Numero} envoyé à {a.Trim()} et marqué comme envoyé.";
                }
            }
            return type == DocumentEnvoye.Facture
                ? $"Facture {brouillon.Numero} envoyée à {a.Trim()}."
                : $"{(type == DocumentEnvoye.Avoir ? "Avoir" : "Devis")} {brouillon.Numero} envoyé à {a.Trim()}.";
        }
    }
}
