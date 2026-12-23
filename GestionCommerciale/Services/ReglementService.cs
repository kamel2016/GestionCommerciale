using GestionCommerciale.Helpers;
using GestionCommerciale.Data;
using GestionCommerciale.Enums;
using GestionCommerciale.Models;
using GestionCommerciale.Models.Enums;
using GestionCommerciale.Services.Interface;
using Microsoft.EntityFrameworkCore;

namespace GestionCommerciale.Services
{
    /// <summary>
    /// Règlements d'une facture. Le montant ENCAISSÉ et la retenue à la source REÇUE (montant du certificat du client, saisi) sont deux
    /// montants distincts du règlement ; la facture est soldée quand encaissé + retenue = total TTC. La retenue n'est jamais déduite du
    /// total de la facture. Chaque ajout ou suppression met à jour la facture dans le MÊME enregistrement, et la facture est toujours
    /// réécrite (contrôle de version) : deux règlements simultanés ne peuvent pas dépasser ensemble le reste dû.
    /// </summary>
    /// <summary>Le cumul des règlements en espèces dépasse le seuil d'alerte : l'enregistrement demande une confirmation explicite.</summary>
    public class ConfirmationEspecesRequiseException : InvalidOperationException
    {
        public ConfirmationEspecesRequiseException(string message) : base(message) { }
    }

    public class ReglementService : IReglementService
    {
        private readonly ApplicationDbContext _db;

        public ReglementService(ApplicationDbContext db)
        {
            _db = db;
        }

        public const decimal SeuilEspecesParDefaut = 5000.000m;

        private const string MessageConflit =
            "Cette facture vient d'être modifiée par une autre opération (autre règlement, validation...). Rien n'a été enregistré : rechargez la page et recommencez.";

        public async Task<List<Reglement>> GetByFactureAsync(int factureId)
        {
            return await _db.Reglements
                .AsNoTracking()
                .Where(r => r.FactureId == factureId)
                .OrderByDescending(r => r.DateReglement)
                .ThenByDescending(r => r.Id)
                .ToListAsync();
        }

        public async Task<Reglement> AjouterAsync(Reglement reglement)
        {
            var facture = await _db.Factures
                .FirstOrDefaultAsync(f => f.Id == reglement.FactureId)
                ?? throw new InvalidOperationException("Facture introuvable.");

            if (facture.Statut == StatutFacture.Brouillon)
                throw new InvalidOperationException("Un règlement ne s'enregistre que sur une facture validée : validez d'abord la facture.");
            if (facture.Statut == StatutFacture.Annulee)
                throw new InvalidOperationException("Cette facture est annulée : aucun règlement n'est possible.");

            if (reglement.Montant < 0 || reglement.MontantRetenueSource < 0)
                throw new InvalidOperationException("Les montants ne peuvent pas être négatifs.");
            if (decimal.Round(reglement.Montant, 3) != reglement.Montant || decimal.Round(reglement.MontantRetenueSource, 3) != reglement.MontantRetenueSource)
                throw new InvalidOperationException("Les montants s'expriment au millime : trois décimales au plus.");
            var total = reglement.Montant + reglement.MontantRetenueSource;
            if (total <= 0)
                throw new InvalidOperationException("Saisissez un montant encaissé ou une retenue à la source supérieure à zéro.");

            var (dejaRegle, dejaRetenu) = await SommesAsync(facture.Id, exclu: null);
            var reste = facture.TotalTtc - facture.TotalAvoirs - dejaRegle - dejaRetenu;
            if (reste <= 0)
                throw new InvalidOperationException("Cette facture est déjà entièrement réglée.");
            if (total > reste)
                throw new InvalidOperationException(
                    $"Le règlement (encaissé + retenue à la source = {FormatMontants.Dinars(total)} DT) dépasse le reste à payer ({FormatMontants.Dinars(reste)} DT).");

            if (reglement.Mode == ModeReglement.Especes && reglement.Montant > 0 && !reglement.DepassementEspecesConfirme)
            {
                var seuil = await _db.ParametresSociete.AsNoTracking().Select(p => (decimal?)p.SeuilAlerteEspeces).FirstOrDefaultAsync()
                            ?? SeuilEspecesParDefaut;
                if (seuil > 0)
                {
                    var dejaEnEspeces = (await _db.Reglements.AsNoTracking()
                        .Where(r => r.FactureId == facture.Id && !r.Annule && r.Mode == ModeReglement.Especes)
                        .Select(r => r.Montant).ToListAsync()).Sum();
                    var cumul = dejaEnEspeces + reglement.Montant;
                    if (cumul > seuil)
                        throw new ConfirmationEspecesRequiseException(
                            $"Le cumul des règlements en espèces de cette facture ({FormatMontants.Dinars(cumul)} DT) dépasse le seuil d'alerte de {FormatMontants.Dinars(seuil)} DT. " +
                            "Cochez la confirmation pour l'enregistrer malgré tout.");
                }
            }

            // S35 : un chèque ou une traite entre en portefeuille, avec son échéance (par défaut la date du règlement).
            if (reglement.Mode is ModeReglement.Cheque or ModeReglement.Traite)
            {
                reglement.Etat = EtatEffet.EnPortefeuille;
                reglement.DateEcheance = (reglement.DateEcheance ?? reglement.DateReglement).Date;
                if (reglement.DateEcheance < reglement.DateReglement.Date)
                    throw new InvalidOperationException("L'échéance ne peut pas précéder la date du règlement.");
            }
            else
            {
                reglement.Etat = null;
                reglement.DateEcheance = null;
            }
            reglement.DateRemise = null; reglement.NumeroRemise = null; reglement.BanqueRemise = null; reglement.DateEncaissement = null;

            reglement.DateCreation = DateTime.Now;
            _db.Reglements.Add(reglement);
            Appliquer(facture, dejaRegle + reglement.Montant, dejaRetenu + reglement.MontantRetenueSource);
            await EnregistrerAsync();
            return reglement;
        }

        public async Task AnnulerAsync(int reglementId, string? motif)
        {
            var reglement = await ChargerPourAnnulationAsync(reglementId);
            if (reglement.Annule)
                throw new InvalidOperationException("Ce règlement est déjà annulé.");
            motif = motif?.Trim();
            if (string.IsNullOrEmpty(motif))
                throw new InvalidOperationException("Indiquez le motif de l'annulation.");
            if (motif.Length > 250)
                throw new InvalidOperationException("Le motif est limité à 250 caractères.");

            await AppliquerAnnulationAsync(reglement, motif, impaye: false);
        }

        public async Task DeclarerImpayeAsync(int reglementId, string? motif)
        {
            var reglement = await ChargerPourAnnulationAsync(reglementId);
            if (reglement.Annule)
                throw new InvalidOperationException("Ce règlement est déjà annulé.");
            if (reglement.Mode != ModeReglement.Cheque && reglement.Mode != ModeReglement.Traite)
                throw new InvalidOperationException("Seul un règlement par chèque ou une traite peut être déclaré impayé.");
            motif = string.IsNullOrWhiteSpace(motif) ? "Impayé" : motif.Trim();
            if (motif.Length > 250)
                throw new InvalidOperationException("Le motif est limité à 250 caractères.");

            await AppliquerAnnulationAsync(reglement, motif, impaye: true);
        }

        /// <summary>
        /// La facture est lue AVANT le règlement : toute annulation concurrente est alors soit visible dans le règlement relu, soit détectée
        /// par le contrôle de version de la facture. Lu dans l'autre ordre, deux annulations simultanées pouvaient réussir toutes les deux.
        /// </summary>
        private async Task<Reglement> ChargerPourAnnulationAsync(int reglementId)
        {
            var factureId = await _db.Reglements.AsNoTracking().Where(r => r.Id == reglementId).Select(r => (int?)r.FactureId).FirstOrDefaultAsync()
                ?? throw new InvalidOperationException("Règlement introuvable.");
            await _db.Factures.FirstAsync(f => f.Id == factureId);
            return await _db.Reglements.FirstAsync(r => r.Id == reglementId);
        }

        private async Task AppliquerAnnulationAsync(Reglement reglement, string motif, bool impaye)
        {
            var facture = await _db.Factures.FirstAsync(f => f.Id == reglement.FactureId);

            var (regle, retenu) = await SommesAsync(facture.Id, exclu: reglement.Id);
            reglement.Annule = true;
            reglement.Impaye = impaye;
            reglement.MotifAnnulation = motif;
            reglement.DateAnnulation = DateTime.Now;
            Appliquer(facture, regle, retenu);
            await EnregistrerAsync();
        }

        public async Task RecalculerFactureAsync(int factureId)
        {
            var facture = await _db.Factures.FirstOrDefaultAsync(f => f.Id == factureId);
            if (facture == null) return;

            var (regle, retenu) = await SommesAsync(factureId, exclu: null);
            Appliquer(facture, regle, retenu);
            await EnregistrerAsync();
        }

        /// <summary>Encaissé et retenue reçue déjà enregistrés pour la facture (hors le règlement exclu).</summary>
        private async Task<(decimal Regle, decimal Retenu)> SommesAsync(int factureId, int? exclu)
        {
            var lignes = await _db.Reglements.AsNoTracking()
                .Where(r => r.FactureId == factureId && r.Id != exclu && !r.Annule)
                .Select(r => new { r.Montant, r.MontantRetenueSource })
                .ToListAsync();
            return (lignes.Sum(r => r.Montant), lignes.Sum(r => r.MontantRetenueSource));
        }

        /// <summary>Statut de paiement : soldée quand encaissé + retenue reçue atteint le TTC diminué des avoirs validés.</summary>
        public static StatutPaiement StatutPour(decimal totalTtc, decimal totalAvoirs, decimal regle, decimal retenu)
        {
            var acquitte = regle + retenu;
            return acquitte <= 0 ? StatutPaiement.Impayee
                 : acquitte >= totalTtc - totalAvoirs ? StatutPaiement.Payee
                 : StatutPaiement.PartiellementPayee;
        }

        /// <summary>Pose les totaux et le statut de paiement : soldée quand encaissé + retenue reçue atteint le total TTC.</summary>
        private void Appliquer(Facture facture, decimal regle, decimal retenu)
        {
            facture.MontantRegle = regle;
            facture.RetenueRecue = retenu;
            facture.StatutPaiement = StatutPour(facture.TotalTtc, facture.TotalAvoirs, regle, retenu);
            // Force l'écriture de la facture (donc le contrôle de version) même si ses totaux semblent inchangés.
            _db.Entry(facture).Property(f => f.MontantRegle).IsModified = true;
        }

        private async Task EnregistrerAsync()
        {
            try
            {
                await _db.SaveChangesAsync();
            }
            catch (DbUpdateConcurrencyException)
            {
                throw new InvalidOperationException(MessageConflit);
            }
        }
    }
}
