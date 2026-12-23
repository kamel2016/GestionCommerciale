using GestionCommerciale.Data;
using GestionCommerciale.Enums;
using GestionCommerciale.Helpers;
using GestionCommerciale.Models;
using GestionCommerciale.Services.Interface;
using Microsoft.EntityFrameworkCore;

namespace GestionCommerciale.Services
{
    /// <summary>Ligne de facture qu'on peut encore rendre : quantité facturée moins ce qui est déjà crédité ou en retour brouillon.</summary>
    public sealed record LigneRetournable(int LigneFactureId, int ArticleId, string Designation, decimal Facturee, decimal DejaRendue, decimal PrixNetHt)
    {
        public int Reste => (int)Math.Max(0, decimal.Truncate(Facturee - DejaRendue));
    }

    public sealed record SaisieLigneRetour(int LigneFactureId, int Quantite, MotifRetour Motif, DestinationRetour Destination);

    /// <summary>
    /// S46 : retours clients. Un retour porte sur une facture validée ; chaque ligne a un motif et une destination (remise en
    /// stock ou rebut). La validation numérote le retour (« RET ») et crée l'avoir : retour en stock pour les lignes remises en
    /// stock, aucune entrée pour le rebut (la marchandise était déjà sortie à la livraison). L'avoir est validé aussitôt si le
    /// réglage le demande ; s'il ne peut pas l'être (facture déjà réglée…), il reste en brouillon et le motif est rendu.
    /// </summary>
    public class RetourClientService
    {
        public const string TypeNumero = "RET";
        private readonly ApplicationDbContext _db;
        private readonly INumerotationService _numerotation;
        private readonly IAvoirService _avoirs;
        private readonly Securite.Journal _journal;

        public RetourClientService(ApplicationDbContext db, INumerotationService numerotation, IAvoirService avoirs, Securite.Journal journal)
        {
            _db = db; _numerotation = numerotation; _avoirs = avoirs; _journal = journal;
        }

        /// <summary>Lignes encore retournables d'une facture (déjà crédité par un avoir non annulé, ou réservé par un retour brouillon).</summary>
        public async Task<List<LigneRetournable>> LignesRetournablesAsync(int factureId, int? retourExclu = null)
        {
            var lignes = await _db.LignesFacture.AsNoTracking().Where(l => l.FactureId == factureId).OrderBy(l => l.Id).ToListAsync();
            var credite = await _db.LignesAvoir.AsNoTracking().Where(l => l.Avoir.FactureId == factureId && l.Avoir.Statut != StatutAvoir.Annule)
                .GroupBy(l => l.LigneFactureId).Select(g => new { g.Key, Q = g.Sum(x => x.Quantite) }).ToDictionaryAsync(x => x.Key, x => x.Q);
            var enCours = await _db.LignesRetourClient.AsNoTracking()
                .Where(l => l.RetourClient.FactureId == factureId && l.RetourClient.Statut == StatutRetour.Brouillon && l.RetourClientId != retourExclu)
                .GroupBy(l => l.LigneFactureId).Select(g => new { g.Key, Q = g.Sum(x => x.Quantite) }).ToDictionaryAsync(x => x.Key, x => (decimal)x.Q);
            return lignes.Select(l => new LigneRetournable(l.Id, l.ArticleId, l.Designation, l.Quantite,
                credite.GetValueOrDefault(l.Id) + enCours.GetValueOrDefault(l.Id),
                l.Quantite == 0 ? 0 : CalculTotaux.Arrondir(l.TotalHt / l.Quantite))).ToList();
        }

        public async Task<(RetourClient? Retour, string? Erreur)> CreerAsync(int factureId, string? commentaire, IReadOnlyList<SaisieLigneRetour> lignes, string utilisateur)
        {
            var facture = await _db.Factures.AsNoTracking().FirstOrDefaultAsync(f => f.Id == factureId);
            if (facture == null) return (null, "Facture introuvable.");
            if (facture.Statut != StatutFacture.Validee) return (null, "Un retour ne peut porter que sur une facture validée.");
            if (facture.RegleCalcul < 2) return (null, "Cette ancienne facture n'a pas de lignes exploitables pour un retour : voir le comptable.");
            commentaire = string.IsNullOrWhiteSpace(commentaire) ? null : commentaire.Trim();
            if (commentaire is { Length: > 250 }) return (null, "Le commentaire est limité à 250 caractères.");
            var demandees = lignes.Where(l => l.Quantite != 0).ToList();
            if (demandees.Count == 0) return (null, "Indiquez au moins une quantité rendue.");
            if (demandees.Any(l => l.Quantite < 0)) return (null, "Les quantités rendues doivent être positives.");
            if (demandees.Any(l => !Enum.IsDefined(l.Motif) || !Enum.IsDefined(l.Destination))) return (null, "Motif ou destination inconnu.");

            var retournables = (await LignesRetournablesAsync(factureId)).ToDictionary(l => l.LigneFactureId);
            var retour = new RetourClient { FactureId = facture.Id, ClientId = facture.ClientId, Commentaire = commentaire, Date = DateTime.Today, Utilisateur = utilisateur };
            foreach (var g in demandees.GroupBy(l => l.LigneFactureId))
            {
                if (!retournables.TryGetValue(g.Key, out var r)) return (null, "Une des lignes n'appartient pas à cette facture.");
                if (g.Sum(x => x.Quantite) > r.Reste)
                    return (null, $"« {r.Designation} » : {r.Facturee:0.###} facturé(s), {r.DejaRendue:0.###} déjà rendu(s) ou crédité(s) : {r.Reste} au plus.");
                foreach (var l in g)
                    retour.Lignes.Add(new LigneRetourClient { LigneFactureId = r.LigneFactureId, ArticleId = r.ArticleId, Designation = r.Designation,
                        Quantite = l.Quantite, Motif = l.Motif, Destination = l.Destination, ValeurHt = CalculTotaux.Arrondir(l.Quantite * r.PrixNetHt) });
            }
            _db.RetoursClients.Add(retour);
            await _db.SaveChangesAsync();
            return (retour, null);
        }

        /// <summary>Valide le retour : numéro, avoir (validé aussitôt si le réglage le demande). Rend un message d'information éventuel.</summary>
        public async Task<(bool Succes, string? Message)> ValiderAsync(int retourId)
        {
            int avoirId;
            RetourClient retour;
            await using (var tx = await _db.Database.BeginTransactionAsync())
            {
                retour = await _db.RetoursClients.Include(r => r.Lignes).Include(r => r.Facture).FirstOrDefaultAsync(r => r.Id == retourId)
                    ?? throw new InvalidOperationException("Retour introuvable.");
                if (retour.Statut != StatutRetour.Brouillon) return (false, "Ce retour est déjà validé ou annulé.");
                var motifs = string.Join(", ", retour.Lignes.Select(l => l.Motif.Libelle()).Distinct());
                Avoir avoir;
                try
                {
                    avoir = await _avoirs.CreerAsync(retour.FactureId, $"Retour de marchandise : {motifs}".Length > 250 ? "Retour de marchandise" : $"Retour de marchandise : {motifs}",
                        retour.Lignes.Select(l => (l.LigneFactureId, l.Quantite, l.Destination == DestinationRetour.RemiseEnStock)));
                }
                catch (InvalidOperationException e) { return (false, e.Message); }
                retour.Numero = await _numerotation.ProchainNumeroAsync(TypeNumero, DateTime.Today);
                retour.Date = DateTime.Today;
                retour.Statut = StatutRetour.Valide;
                retour.AvoirId = avoir.Id;
                await _db.SaveChangesAsync();
                await tx.CommitAsync();
                avoirId = avoir.Id;
            }
            var rebut = retour.Lignes.Where(l => l.Destination == DestinationRetour.Rebut).Sum(l => l.ValeurHt);
            await _journal.NoterAsync("Retour client", $"{retour.Numero} sur la facture {retour.Facture.Numero} : {retour.Lignes.Sum(l => l.Quantite)} pièce(s)"
                + (rebut > 0 ? $", {FormatMontants.Dinars(rebut)} DT HT au rebut" : ""));

            var auto = await _db.ParametresSociete.AsNoTracking().Select(p => p.RetourAvoirAutoValide).FirstOrDefaultAsync();
            if (!auto) return (true, "Retour validé. L'avoir est en brouillon : validez-le depuis la page Avoirs.");
            var (ok, erreur) = await _avoirs.ValiderAsync(avoirId);
            return ok ? (true, "Retour validé et avoir créé.")
                      : (true, "Retour validé. L'avoir n'a pas pu être validé et reste en brouillon : " + erreur);
        }

        public async Task<string?> AnnulerAsync(int retourId)
        {
            var r = await _db.RetoursClients.FirstOrDefaultAsync(x => x.Id == retourId);
            if (r == null) return "Retour introuvable.";
            if (r.Statut != StatutRetour.Brouillon) return "Seul un retour en brouillon peut être annulé (un retour validé a créé son avoir).";
            r.Statut = StatutRetour.Annule;
            await _db.SaveChangesAsync();
            return null;
        }
    }
}
