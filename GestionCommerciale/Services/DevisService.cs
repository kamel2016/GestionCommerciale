using GestionCommerciale.Data;
using GestionCommerciale.Enums;
using GestionCommerciale.Helpers;
using GestionCommerciale.Models;
using GestionCommerciale.Services.Interface;
using Microsoft.EntityFrameworkCore;

namespace GestionCommerciale.Services
{
    /// <summary>
    /// Devis (S27). Un devis n'est pas un document fiscal : pas de FODEC ni de timbre (ajoutés le cas échéant sur la facture).
    /// Calcul : montant HT de chaque ligne (après sa remise), puis la règle unique de l'application (Helpers/CalculTotaux) : TVA
    /// arrondie par taux, comme sur une commande. Cycle : Brouillon → Envoyé → Accepté / Refusé / Expiré ; Accepté → Transformé
    /// (commande client) ; Envoyé, Refusé ou Expiré → nouvelle version (l'ancienne passe à Remplacé).
    /// </summary>
    public class DevisService : IDevisService
    {
        public const string TypeDocument = "DEV";
        public const string MessageArticleEnDouble = "Un même article figure sur deux lignes : regroupez-les sur une seule ligne.";
        private readonly ApplicationDbContext _context;
        private readonly INumerotationService _numerotation;

        public DevisService(ApplicationDbContext context, INumerotationService numerotation)
        {
            _context = context;
            _numerotation = numerotation;
        }

        // ---------- Calculs ----------
        private static void CalculerLigne(LigneDevis l)
        {
            l.MontantBrutHT = CalculTotaux.Arrondir(l.Quantite * l.PrixUnitaireHT);
            l.MontantRemise = CalculTotaux.Arrondir(l.MontantBrutHT * l.TauxRemise / 100m);
            l.MontantHT = l.MontantBrutHT - l.MontantRemise;
            l.MontantTVA = CalculTotaux.Arrondir(l.MontantHT * l.TauxTVA / 100m);   // indicatif : le total du devis suit la règle par taux
            l.MontantTTC = l.MontantHT + l.MontantTVA;
        }

        /// <summary>Recalcule lignes et totaux. Public pour l'aperçu et les tests.</summary>
        public static void CalculerTotaux(Devis d)
        {
            foreach (var l in d.Lignes) CalculerLigne(l);
            var totaux = CalculTotaux.CalculerTotaux(d.Lignes.Select(l => (l.MontantHT, l.TauxTVA)), 0m);
            d.MontantBrutHT = d.Lignes.Sum(l => l.MontantBrutHT);
            d.MontantRemise = d.Lignes.Sum(l => l.MontantRemise);
            d.MontantHT = totaux.TotalHTNet;
            d.MontantTVA = totaux.TotalTVA;
            d.MontantTTC = totaux.TotalTTC;
        }

        private static void ControlerLignes(Devis devis)
        {
            if (!devis.Lignes.Any())
                throw new InvalidOperationException("Le devis doit contenir au moins une ligne.");
            if (devis.Lignes.Any(l => l.Quantite <= 0))
                throw new InvalidOperationException("Chaque ligne doit avoir une quantité supérieure à 0.");
            if (devis.Lignes.Any(l => l.PrixUnitaireHT < 0))
                throw new InvalidOperationException("Un prix unitaire ne peut pas être négatif.");
            if (devis.Lignes.Any(l => l.TauxRemise < 0 || l.TauxRemise > 100))
                throw new InvalidOperationException("Une remise doit être comprise entre 0 et 100 %.");
            // Même règle qu'une commande (une ligne par article) : sinon le devis ne pourrait pas devenir une commande.
            if (devis.Lignes.GroupBy(l => l.ArticleId).Any(g => g.Count() > 1))
                throw new InvalidOperationException(MessageArticleEnDouble);
        }

        private static void ViderProspectSiClient(Devis devis)
        {
            if (devis.ClientId == null) return;
            devis.NomProspect = devis.TelephoneProspect = devis.EmailProspect = null;
            devis.AdresseProspect = devis.MatriculeFiscalProspect = null;
        }

        // ---------- Création ----------
        public async Task<Devis> CreerAsync(Devis devis, string utilisateur)
        {
            ControlerLignes(devis);
            ViderProspectSiClient(devis);

            await using var tx = await _context.Database.BeginTransactionAsync();

            devis.Numero = await _numerotation.ProchainNumeroAsync(TypeDocument, devis.DateDevis);
            devis.Version = 1;
            devis.Statut = StatutDevis.Brouillon;
            devis.CreatedBy = utilisateur;
            devis.DateCreation = DateTime.Now;

            int ordre = 1;
            foreach (var l in devis.Lignes) l.Ordre = ordre++;

            CalculerTotaux(devis);

            _context.Devis.Add(devis);
            await _context.SaveChangesAsync();
            await tx.CommitAsync();
            return devis;
        }

        // ---------- Modification (brouillon uniquement) ----------
        public async Task MettreAJourAsync(Devis saisie)
        {
            ControlerLignes(saisie);
            var devis = await ChargerAsync(saisie.Id);

            if (!devis.EstModifiable)
                throw new InvalidOperationException("Seul un devis en brouillon est modifiable. Créez une nouvelle version.");

            devis.DateDevis = saisie.DateDevis;
            devis.DateValidite = saisie.DateValidite;
            devis.ClientId = saisie.ClientId;
            devis.NomProspect = saisie.NomProspect;
            devis.TelephoneProspect = saisie.TelephoneProspect;
            devis.EmailProspect = saisie.EmailProspect;
            devis.AdresseProspect = saisie.AdresseProspect;
            devis.MatriculeFiscalProspect = saisie.MatriculeFiscalProspect;
            devis.Conditions = saisie.Conditions;
            devis.Notes = saisie.Notes;
            devis.DateModification = DateTime.Now;
            ViderProspectSiClient(devis);

            // Remplacement complet des lignes (simple et fiable pour un brouillon)
            _context.LigneDevis.RemoveRange(devis.Lignes);
            devis.Lignes.Clear();
            int ordre = 1;
            foreach (var l in saisie.Lignes)
            {
                l.Id = 0;
                l.DevisId = devis.Id;
                l.Ordre = ordre++;
                devis.Lignes.Add(l);
            }

            CalculerTotaux(devis);
            await _context.SaveChangesAsync();
        }

        // ---------- Changements de statut ----------
        private async Task<Devis> ChargerAsync(int id) =>
            await _context.Devis.Include(d => d.Lignes).FirstOrDefaultAsync(d => d.Id == id)
            ?? throw new InvalidOperationException("Devis introuvable.");

        private static void Exiger(Devis d, params StatutDevis[] autorises)
        {
            if (!autorises.Contains(d.Statut))
                throw new InvalidOperationException($"Action impossible : le devis est au statut « {d.Statut.Libelle()} ».");
        }

        public async Task EnvoyerAsync(int devisId)
        {
            var d = await ChargerAsync(devisId);
            Exiger(d, StatutDevis.Brouillon);
            d.Statut = StatutDevis.Envoye;
            d.DateModification = DateTime.Now;
            await _context.SaveChangesAsync();
        }

        /// <summary>Accord du client. Accepté aussi depuis le brouillon (devis remis en main propre sans passer par « Envoyé »).</summary>
        public async Task AccepterAsync(int devisId)
        {
            var d = await ChargerAsync(devisId);
            Exiger(d, StatutDevis.Brouillon, StatutDevis.Envoye);
            if (d.DateValidite.Date < DateTime.Today)
                throw new InvalidOperationException("Ce devis est expiré. Créez une nouvelle version.");
            d.Statut = StatutDevis.Accepte;
            d.DateModification = DateTime.Now;
            await _context.SaveChangesAsync();
        }

        public async Task RefuserAsync(int devisId)
        {
            var d = await ChargerAsync(devisId);
            Exiger(d, StatutDevis.Brouillon, StatutDevis.Envoye);
            d.Statut = StatutDevis.Refuse;
            d.DateModification = DateTime.Now;
            await _context.SaveChangesAsync();
        }

        // ---------- Nouvelle version ----------
        public async Task<Devis> NouvelleVersionAsync(int devisId, string utilisateur)
        {
            var source = await ChargerAsync(devisId);
            Exiger(source, StatutDevis.Envoye, StatutDevis.Refuse, StatutDevis.Expire);

            // Les prix sont recopiés depuis le devis source, PAS depuis l'article : modifiables tant que la nouvelle version est en brouillon.
            var nouvelle = new Devis
            {
                Numero = source.Numero,      // même numéro, version +1
                Version = await _context.Devis.Where(d => d.Numero == source.Numero).MaxAsync(d => d.Version) + 1,
                DevisParentId = source.Id,
                DateDevis = DateTime.Today,
                DateValidite = DateTime.Today.AddDays(Math.Max(1, (source.DateValidite.Date - source.DateDevis.Date).Days)),
                ClientId = source.ClientId,
                NomProspect = source.NomProspect,
                TelephoneProspect = source.TelephoneProspect,
                EmailProspect = source.EmailProspect,
                AdresseProspect = source.AdresseProspect,
                MatriculeFiscalProspect = source.MatriculeFiscalProspect,
                Conditions = source.Conditions,
                Notes = source.Notes,
                CreatedBy = utilisateur,
                DateCreation = DateTime.Now,
                Lignes = source.Lignes.OrderBy(l => l.Ordre).Select(l => new LigneDevis
                {
                    ArticleId = l.ArticleId,
                    Designation = l.Designation,
                    Quantite = l.Quantite,
                    PrixUnitaireHT = l.PrixUnitaireHT,
                    TauxRemise = l.TauxRemise,
                    TauxTVA = l.TauxTVA,
                    Ordre = l.Ordre
                }).ToList()
            };

            CalculerTotaux(nouvelle);
            source.Statut = StatutDevis.Remplace;
            source.DateModification = DateTime.Now;

            _context.Devis.Add(nouvelle);
            await _context.SaveChangesAsync();
            return nouvelle;
        }

        // ---------- Transformation en commande ----------
        /// <param name="clientIdExistant">
        /// Pour un prospect : le client (fiche déjà créée) auquel rattacher le devis. Aucune fiche n'est créée automatiquement : une fiche
        /// client exige un matricule fiscal et une adresse valides, saisis sur sa page.
        /// </param>
        public async Task<CommandeClient> TransformerEnCommandeAsync(int devisId, int? clientIdExistant, string utilisateur)
        {
            var devis = await ChargerAsync(devisId);
            Exiger(devis, StatutDevis.Accepte);

            var clientId = devis.ClientId ?? clientIdExistant
                ?? throw new InvalidOperationException("Choisissez le client auquel rattacher ce devis (créez d'abord sa fiche s'il n'existe pas).");
            if (!await _context.Clients.AnyAsync(c => c.Id == clientId && c.EstActif))
                throw new InvalidOperationException("Ce client est introuvable ou désactivé.");

            await using var tx = await _context.Database.BeginTransactionAsync();
            devis.ClientId = clientId;   // le devis est désormais rattaché au client

            var commande = new CommandeClient
            {
                DateCommande = DateTime.Today,
                ClientId = clientId,
                Statut = StatutCommande.EnAttente,
                Commentaire = $"Issue du devis {devis.NumeroComplet}",
                DateCreation = DateTime.Now,
                LignesCommande = devis.Lignes.OrderBy(l => l.Ordre).Select(l => new LigneCommandeClient
                {
                    ArticleId = l.ArticleId,
                    Quantite = l.Quantite,
                    // La ligne de commande n'a pas de remise : on y reporte le prix unitaire net de la remise du devis.
                    PrixUnitaire = l.TauxRemise == 0 ? l.PrixUnitaireHT : CalculTotaux.Arrondir(l.MontantHT / l.Quantite),
                    TauxTVA = l.TauxTVA,
                    QuantiteLivree = 0
                }).ToList()
            };
            commande.RecalculerTotaux();   // règle unique : mêmes totaux qu'une commande saisie à la main
            commande.NumeroCommande = await _numerotation.ProchainNumeroAsync("CC", DateTime.Today);
            _context.CommandesClient.Add(commande);
            await _context.SaveChangesAsync();

            devis.CommandeClientId = commande.Id;
            devis.Statut = StatutDevis.Transforme;
            devis.DateModification = DateTime.Now;
            await _context.SaveChangesAsync();
            await tx.CommitAsync();

            // Aucun mouvement de stock : seul le bon de livraison validé fait sortir le stock.
            return commande;
        }

        // ---------- Expiration automatique ----------
        public async Task<int> MarquerExpiresAsync()
        {
            var aujourdhui = DateTime.Today;
            var expires = await _context.Devis.Where(d => d.Statut == StatutDevis.Envoye && d.DateValidite < aujourdhui).ToListAsync();
            foreach (var d in expires) { d.Statut = StatutDevis.Expire; d.DateModification = DateTime.Now; }
            if (expires.Count > 0) await _context.SaveChangesAsync();
            return expires.Count;
        }
    }
}
