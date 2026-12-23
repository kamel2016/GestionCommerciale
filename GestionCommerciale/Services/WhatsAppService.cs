using System.Globalization;
using GestionCommerciale.Data;
using GestionCommerciale.Enums;
using GestionCommerciale.Models;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;

namespace GestionCommerciale.Services
{
    public enum DocumentWhatsApp { Facture, Avoir, Devis, Relance, Commande }

    /// <summary>Message proposé : numéro (chiffres, indicatif compris), texte modifiable, page de retour.</summary>
    public sealed record BrouillonWhatsApp(DocumentWhatsApp Type, int Id, string Titre, string Destinataire, string? Numero, string Texte, string PageRetour, int? ClientId);

    /// <summary>
    /// S42 : envoi par WhatsApp sans compte ni abonnement : l'application prépare le message et ouvre WhatsApp (lien wa.me) sur
    /// le téléphone ou l'ordinateur de l'utilisateur, qui l'envoie lui-même. Le message peut contenir un lien qui ouvre le PDF
    /// du document sans connexion : lien signé (clés de protection de l'application, gardées en base), valable N jours
    /// (réglage), limité à CE document. Rien n'est envoyé à un service extérieur par le serveur.
    /// </summary>
    public class WhatsAppService
    {
        private static readonly CultureInfo Fr = CultureInfo.GetCultureInfo("fr-FR");
        public const string ButLien = "GestionCommerciale.Partage.v1";
        private readonly ApplicationDbContext _db;
        private readonly ITimeLimitedDataProtector _protecteur;

        public WhatsAppService(ApplicationDbContext db, IDataProtectionProvider protection)
        {
            _db = db;
            _protecteur = protection.CreateProtector(ButLien).ToTimeLimitedDataProtector();
        }

        public async Task<ParametresSociete> ParametresAsync() => await _db.ParametresSociete.AsNoTracking().FirstOrDefaultAsync() ?? new ParametresSociete();

        /// <summary>
        /// Numéro au format international sans « + » (ce qu'attend wa.me), ou null s'il n'est pas utilisable.
        /// « 22 333 444 » → 21622333444 ; « +216 22 333 444 », « 00216… » → 21622333444 ; « +33 6 12… » gardé tel quel.
        /// </summary>
        public static string? Numero(string? saisi, string indicatif = "216")
        {
            if (string.IsNullOrWhiteSpace(saisi)) return null;
            var t = saisi.Trim();
            var international = t.StartsWith('+') || t.StartsWith("00");
            var chiffres = new string(t.Where(char.IsDigit).ToArray());
            if (t.StartsWith("00")) chiffres = chiffres[2..];
            if (!international)
            {
                if (chiffres.StartsWith(indicatif) && chiffres.Length > 8) { /* déjà avec indicatif */ }
                else { chiffres = chiffres.TrimStart('0'); chiffres = indicatif + chiffres; }
            }
            return chiffres.Length is >= 10 and <= 15 ? chiffres : null;
        }

        /// <summary>Premier numéro utilisable : mobile d'abord (WhatsApp), puis téléphone.</summary>
        public static string? NumeroClient(Client? c, string indicatif) => Numero(c?.Mobile, indicatif) ?? Numero(c?.Telephone, indicatif);

        public static string LienWhatsApp(string? numero, string texte) =>
            "https://wa.me/" + (numero ?? "") + "?text=" + Uri.EscapeDataString(texte);

        // ---------- Liens de partage d'un PDF ----------
        public string Jeton(DocumentWhatsApp type, int id, int jours) =>
            _protecteur.Protect($"{(int)type}:{id}", TimeSpan.FromDays(jours));

        /// <summary>Document désigné par un jeton encore valable, sinon null (falsifié, expiré, autre application).</summary>
        public (DocumentWhatsApp Type, int Id)? Lire(string? jeton)
        {
            if (string.IsNullOrWhiteSpace(jeton) || jeton.Length > 1000) return null;
            try
            {
                var morceaux = _protecteur.Unprotect(jeton).Split(':');
                if (morceaux.Length == 2 && int.TryParse(morceaux[0], out var t) && Enum.IsDefined(typeof(DocumentWhatsApp), t) && int.TryParse(morceaux[1], out var id))
                    return ((DocumentWhatsApp)t, id);
            }
            catch (System.Security.Cryptography.CryptographicException) { }
            return null;
        }

        /// <summary>Prépare le message. <paramref name="adresseSite"/> : « https://hote » (lien vers le PDF).</summary>
        public async Task<BrouillonWhatsApp?> PreparerAsync(DocumentWhatsApp type, int id, string adresseSite, DateTime aujourdhui)
        {
            var p = await ParametresAsync();
            if (!p.WhatsAppActif) throw new InvalidOperationException("L'envoi par WhatsApp est désactivé dans les paramètres de la société.");
            var societe = string.IsNullOrWhiteSpace(p.RaisonSociale) ? "" : p.RaisonSociale.Trim();
            string Lien(DocumentWhatsApp t, int i) => p.WhatsAppLienDocument
                ? $"\n{adresseSite.TrimEnd('/')}/Partage/Document?t={Jeton(t, i, p.WhatsAppDureeLienJours)}"
                : "";
            var fin = $"\n\nCordialement,\n{societe}".TrimEnd();
            string Dt(decimal m) => m.ToString("N3", Fr) + " DT";

            switch (type)
            {
                case DocumentWhatsApp.Facture:
                {
                    var f = await _db.Factures.AsNoTracking().Include(x => x.Client).FirstOrDefaultAsync(x => x.Id == id);
                    if (f == null) return null;
                    if (f.Statut != StatutFacture.Validee) throw new InvalidOperationException("Seule une facture validée peut être envoyée.");
                    var echeance = f.DateEcheance != null ? $", à régler avant le {f.DateEcheance:dd/MM/yyyy}" : "";
                    return new(type, id, $"Facture {f.Numero}", f.Client?.Nom ?? "", NumeroClient(f.Client, p.IndicatifPays),
                        $"Bonjour,\nVoici notre facture {f.Numero} du {f.Date:dd/MM/yyyy} : {Dt(f.TotalTtc)}{echeance}.{Lien(type, id)}{fin}",
                        $"/Factures/Details/{id}", f.ClientId);
                }
                case DocumentWhatsApp.Avoir:
                {
                    var a = await _db.Avoirs.AsNoTracking().Include(x => x.Client).Include(x => x.Facture).FirstOrDefaultAsync(x => x.Id == id);
                    if (a == null) return null;
                    if (a.Statut != StatutAvoir.Valide) throw new InvalidOperationException("Seul un avoir validé peut être envoyé.");
                    return new(type, id, $"Avoir {a.Numero}", a.Client?.Nom ?? "", NumeroClient(a.Client, p.IndicatifPays),
                        $"Bonjour,\nVoici notre avoir {a.Numero} du {a.Date:dd/MM/yyyy} : {Dt(a.TotalTtc)}, sur la facture {a.Facture.Numero}.{Lien(type, id)}{fin}",
                        $"/Avoirs/Details/{id}", a.ClientId);
                }
                case DocumentWhatsApp.Devis:
                {
                    var d = await _db.Devis.AsNoTracking().Include(x => x.Client).FirstOrDefaultAsync(x => x.Id == id);
                    if (d == null) return null;
                    if (d.Statut == StatutDevis.Remplace) throw new InvalidOperationException("Ce devis a été remplacé par une nouvelle version : envoyez plutôt celle-ci.");
                    return new(type, id, $"Devis {d.NumeroComplet}", d.Client?.Nom ?? d.NomProspect ?? "", d.Client != null ? NumeroClient(d.Client, p.IndicatifPays) : Numero(d.TelephoneProspect, p.IndicatifPays),
                        $"Bonjour,\nVoici notre devis {d.NumeroComplet} : {Dt(d.MontantTTC)} TTC, valable jusqu'au {d.DateValidite:dd/MM/yyyy}.{Lien(type, id)}{fin}",
                        $"/Devis/Details/{id}", d.ClientId);
                }
                case DocumentWhatsApp.Commande:
                {
                    var c = await _db.CommandesClient.AsNoTracking().Include(x => x.Client).FirstOrDefaultAsync(x => x.Id == id);
                    if (c == null) return null;
                    if (c.Statut == StatutCommande.Annulee) throw new InvalidOperationException("Cette commande est annulée.");
                    var livraison = c.DateLivraison != null ? $" Livraison prévue le {c.DateLivraison:dd/MM/yyyy}." : "";
                    return new(type, id, $"Commande {c.NumeroCommande}", c.Client?.Nom ?? "", NumeroClient(c.Client, p.IndicatifPays),
                        $"Bonjour,\nNous confirmons votre commande {c.NumeroCommande} du {c.DateCommande:dd/MM/yyyy} : {Dt(c.MontantTTC)} TTC.{livraison}{fin}",
                        $"/Commande_Client/Details?id={id}", c.ClientId);
                }
                default:   // Relance : id = client
                {
                    var client = await _db.Clients.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id);
                    if (client == null) return null;
                    var factures = await _db.Factures.AsNoTracking()
                        .Where(f => f.ClientId == id && f.Statut == StatutFacture.Validee && f.DateEcheance < aujourdhui)
                        .OrderBy(f => f.DateEcheance).ToListAsync();
                    factures = factures.Where(f => f.ResteAPayer > 0).ToList();
                    if (factures.Count == 0) throw new InvalidOperationException("Ce client n'a aucune facture en retard.");
                    var lignes = string.Join("\n", factures.Select(f =>
                        $"- {f.Numero} du {f.Date:dd/MM/yyyy}, échue le {f.DateEcheance:dd/MM/yyyy} : reste {Dt(f.ResteAPayer)}{Lien(DocumentWhatsApp.Facture, f.Id).Replace("\n", " ")}"));
                    return new(type, id, $"Relance {client.Nom}", client.Nom, NumeroClient(client, p.IndicatifPays),
                        $"Bonjour,\nSauf erreur de notre part, les factures suivantes restent impayées :\n{lignes}\nTotal restant dû : {Dt(factures.Sum(f => f.ResteAPayer))}.\nMerci de nous indiquer la date de règlement prévue.{fin}",
                        $"/Factures/Relance/{id}", id);
                }
            }
        }
    }
}
