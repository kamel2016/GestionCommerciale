using GestionCommerciale.Data;
using GestionCommerciale.Enums;
using GestionCommerciale.Helpers;
using GestionCommerciale.Models;
using GestionCommerciale.Models.Enums;
using GestionCommerciale.Services.Interface;
using Microsoft.EntityFrameworkCore;

namespace GestionCommerciale.Services
{
    public sealed record SaisieFactureAchat(int FournisseurId, string? ReferenceFournisseur, DateTime DateFacture, DateTime? DateEcheance,
        IReadOnlyCollection<int> BonsReception, decimal? MontantTtcFournisseur, bool AppliquerTimbre, string? Commentaire);

    public sealed record LigneDette(int Id, string Numero, string Reference, int FournisseurId, string Fournisseur, DateTime DateFacture,
        DateTime DateEcheance, decimal NetAPayer, decimal Reste);

    /// <summary>
    /// S36 : factures fournisseurs et leurs paiements. Une facture reprend des bons de réception validés du même fournisseur
    /// (ils deviennent « Liquidé » et ne peuvent plus être annulés) ; ses montants sont recalculés ici, jamais saisis.
    /// </summary>
    public class FactureAchatService
    {
        private readonly ApplicationDbContext _db;
        private readonly INumerotationService _numerotation;
        private readonly Securite.Journal _journal;

        public FactureAchatService(ApplicationDbContext db, INumerotationService numerotation, Securite.Journal journal)
        {
            _db = db; _numerotation = numerotation; _journal = journal;
        }

        public Task<List<BonReception>> BonsAFacturerAsync(int fournisseurId) => _db.BonsReception.AsNoTracking()
            .Where(b => b.FournisseurId == fournisseurId && b.Statut == StatutBonReception.Valide && b.FactureAchatId == null)
            .OrderBy(b => b.DateReception).ThenBy(b => b.Id).ToListAsync();

        public async Task<(FactureAchat? Facture, string? Erreur)> CreerAsync(SaisieFactureAchat s)
        {
            var reference = s.ReferenceFournisseur?.Trim();
            if (string.IsNullOrEmpty(reference)) return (null, "Indiquez le numéro de la facture du fournisseur.");
            if (reference.Length > 50) return (null, "Le numéro de facture du fournisseur ne doit pas dépasser 50 caractères.");
            if (s.DateFacture.Date > DateTime.Today) return (null, "La date de la facture ne peut pas être dans le futur.");
            if (s.DateEcheance is { } e && e.Date < s.DateFacture.Date) return (null, "L'échéance ne peut pas précéder la date de la facture.");
            if (s.MontantTtcFournisseur is < 0) return (null, "Le montant de la facture du fournisseur ne peut pas être négatif.");
            var commentaire = string.IsNullOrWhiteSpace(s.Commentaire) ? null : s.Commentaire.Trim();
            if (commentaire is { Length: > 1000 }) return (null, "Le commentaire ne doit pas dépasser 1 000 caractères.");
            if (s.BonsReception.Count == 0) return (null, "Cochez au moins un bon de réception.");

            var fournisseur = await _db.Fournisseurs.FindAsync(s.FournisseurId);
            if (fournisseur == null) return (null, "Fournisseur introuvable.");
            if (await _db.FacturesAchat.AnyAsync(f => f.FournisseurId == s.FournisseurId && f.ReferenceFournisseur == reference && f.Statut != StatutFactureAchat.Annulee))
                return (null, $"La facture n° {reference} de ce fournisseur est déjà enregistrée.");

            await using var tx = await _db.Database.BeginTransactionAsync();
            var ids = s.BonsReception.Distinct().ToList();
            var bons = await _db.BonsReception.Where(b => ids.Contains(b.Id)).ToListAsync();
            if (bons.Count != ids.Count || bons.Any(b => b.FournisseurId != s.FournisseurId))
                return (null, "Un des bons choisis n'appartient pas à ce fournisseur.");
            var pris = bons.FirstOrDefault(b => b.Statut != StatutBonReception.Valide || b.FactureAchatId != null);
            if (pris != null) return (null, $"Le bon {pris.NumeroInterne} n'est plus à facturer (déjà facturé, annulé ou encore brouillon).");

            var timbre = s.AppliquerTimbre
                ? await _db.ParametresSociete.Select(p => p.TimbreFiscal).FirstOrDefaultAsync()
                : 0m;
            var facture = new FactureAchat
            {
                FournisseurId = s.FournisseurId,
                ReferenceFournisseur = reference,
                DateFacture = s.DateFacture.Date,
                DateEcheance = (s.DateEcheance ?? s.DateFacture.AddDays(Math.Max(0, fournisseur.DelaiPaiement))).Date,
                MontantHT = bons.Sum(b => b.MontantHT),
                MontantTVA = bons.Sum(b => b.MontantTVA),
                TimbreFiscal = timbre,
                MontantRetenueSource = bons.Sum(b => b.MontantRetenueSource),
                MontantTtcFournisseur = s.MontantTtcFournisseur is { } m ? CalculTotaux.Arrondir(m) : null,
                Commentaire = commentaire,
                DateCreation = DateTime.Now
            };
            facture.MontantTTC = bons.Sum(b => b.MontantTTC) + timbre;
            facture.NetAPayer = facture.MontantTTC - facture.MontantRetenueSource;

            try
            {
                facture.Numero = await _numerotation.ProchainNumeroAsync("FF", facture.DateFacture);
                _db.FacturesAchat.Add(facture);
                foreach (var b in bons)
                {
                    b.FactureAchat = facture;
                    b.Statut = StatutBonReception.Liquide;
                    b.DateModification = DateTime.Now;
                }
                await _db.SaveChangesAsync();
            }
            catch (DbUpdateException)
            {
                _db.ChangeTracker.Clear();
                return (null, AchatService.MessageEchecEnregistrement);
            }
            await tx.CommitAsync();
            await _journal.NoterAsync("Facture fournisseur", $"{facture.Numero} (n° {reference}) – {fournisseur.Nom} – {FormatMontants.Dinars(facture.MontantTTC)} DT TTC, {bons.Count} bon(s)");
            return (facture, null);
        }

        /// <summary>Annule une facture sans paiement actif : ses bons redeviennent « Validé » (à facturer).</summary>
        public async Task<string?> AnnulerAsync(int id, string? motif)
        {
            motif = motif?.Trim();
            if (string.IsNullOrEmpty(motif)) return "Indiquez le motif de l'annulation.";
            if (motif.Length > 250) return "Le motif ne doit pas dépasser 250 caractères.";
            var f = await _db.FacturesAchat.Include(x => x.BonsReception).Include(x => x.Paiements).FirstOrDefaultAsync(x => x.Id == id);
            if (f == null) return "Facture introuvable.";
            if (f.Statut == StatutFactureAchat.Annulee) return "Cette facture est déjà annulée.";
            if (f.Paiements.Any(p => !p.Annule)) return "Annulez d'abord les paiements de cette facture.";
            f.Statut = StatutFactureAchat.Annulee;
            f.MotifAnnulation = motif;
            foreach (var b in f.BonsReception)
            {
                b.FactureAchatId = null; b.Statut = StatutBonReception.Valide; b.DateModification = DateTime.Now;
            }
            await _db.SaveChangesAsync();
            await _journal.NoterAsync("Facture fournisseur annulée", $"{f.Numero} (n° {f.ReferenceFournisseur}) : {motif}");
            return null;
        }

        public async Task<string?> PayerAsync(PaiementFournisseur p)
        {
            var f = await _db.FacturesAchat.Include(x => x.Fournisseur).FirstOrDefaultAsync(x => x.Id == p.FactureAchatId);
            if (f == null) return "Facture introuvable.";
            if (f.Statut != StatutFactureAchat.Enregistree) return "Cette facture est annulée.";
            p.Montant = CalculTotaux.Arrondir(p.Montant);
            if (p.Montant <= 0) return "Le montant doit être supérieur à zéro.";
            if (p.Montant > f.ResteAPayer) return $"Le montant dépasse le reste à payer ({FormatMontants.Dinars(f.ResteAPayer)} DT).";
            if (p.DatePaiement.Date > DateTime.Today) return "La date du paiement ne peut pas être dans le futur.";
            if (!Enum.IsDefined(p.Mode)) return "Mode de paiement inconnu.";
            p.Reference = string.IsNullOrWhiteSpace(p.Reference) ? null : p.Reference.Trim();
            p.Banque = string.IsNullOrWhiteSpace(p.Banque) ? null : p.Banque.Trim();
            p.Note = string.IsNullOrWhiteSpace(p.Note) ? null : p.Note.Trim();
            if (p.Reference is { Length: > 50 } || p.Banque is { Length: > 100 } || p.Note is { Length: > 250 })
                return "Référence (50), banque (100) ou note (250) trop longue.";
            if (p.Mode is ModeReglement.Cheque or ModeReglement.Traite)
            {
                p.DateEcheance = (p.DateEcheance ?? p.DatePaiement).Date;
                if (p.DateEcheance < p.DatePaiement.Date) return "L'échéance ne peut pas précéder la date du paiement.";
            }
            else p.DateEcheance = null;
            p.Id = 0; p.Annule = false; p.MotifAnnulation = null; p.DateAnnulation = null;
            p.DatePaiement = p.DatePaiement.Date; p.DateCreation = DateTime.Now;

            _db.PaiementsFournisseur.Add(p);
            f.MontantPaye += p.Montant;
            try { await _db.SaveChangesAsync(); }
            catch (DbUpdateConcurrencyException) { _db.ChangeTracker.Clear(); return "La facture a été modifiée entre-temps. Rechargez la page."; }
            await _journal.NoterAsync("Paiement fournisseur", $"{f.Numero} – {f.Fournisseur.Nom} – {FormatMontants.Dinars(p.Montant)} DT ({p.Mode.Libelle()})");
            return null;
        }

        public async Task<string?> AnnulerPaiementAsync(int paiementId, string? motif)
        {
            motif = motif?.Trim();
            if (string.IsNullOrEmpty(motif)) return "Indiquez le motif de l'annulation.";
            if (motif.Length > 250) return "Le motif ne doit pas dépasser 250 caractères.";
            var p = await _db.PaiementsFournisseur.Include(x => x.FactureAchat).FirstOrDefaultAsync(x => x.Id == paiementId);
            if (p == null) return "Paiement introuvable.";
            if (p.Annule) return "Ce paiement est déjà annulé.";
            p.Annule = true; p.MotifAnnulation = motif; p.DateAnnulation = DateTime.Now;
            p.FactureAchat.MontantPaye = Math.Max(0, p.FactureAchat.MontantPaye - p.Montant);
            try { await _db.SaveChangesAsync(); }
            catch (DbUpdateConcurrencyException) { _db.ChangeTracker.Clear(); return "La facture a été modifiée entre-temps. Rechargez la page."; }
            await _journal.NoterAsync("Paiement fournisseur annulé", $"{p.FactureAchat.Numero} – {FormatMontants.Dinars(p.Montant)} DT : {motif}");
            return null;
        }

        /// <summary>Factures fournisseurs restant à payer, de la plus ancienne échéance à la plus récente.</summary>
        public async Task<List<LigneDette>> DettesAsync(int? fournisseurId = null)
        {
            var q = _db.FacturesAchat.AsNoTracking().Where(f => f.Statut == StatutFactureAchat.Enregistree);
            if (fournisseurId != null) q = q.Where(f => f.FournisseurId == fournisseurId);
            var liste = await q.OrderBy(f => f.DateEcheance).ThenBy(f => f.Id)
                .Select(f => new { f.Id, f.Numero, f.ReferenceFournisseur, f.FournisseurId, f.Fournisseur.Nom, f.DateFacture, f.DateEcheance, f.NetAPayer, f.MontantPaye })
                .ToListAsync();
            return liste.Where(f => f.NetAPayer - f.MontantPaye > 0)
                .Select(f => new LigneDette(f.Id, f.Numero, f.ReferenceFournisseur, f.FournisseurId, f.Nom, f.DateFacture, f.DateEcheance, f.NetAPayer, f.NetAPayer - f.MontantPaye))
                .ToList();
        }
    }
}
