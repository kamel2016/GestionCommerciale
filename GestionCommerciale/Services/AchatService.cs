using GestionCommerciale.Data;
using GestionCommerciale.Enums;
using GestionCommerciale.Helpers;
using GestionCommerciale.Models;
using GestionCommerciale.Services.Interface;
using Microsoft.EntityFrameworkCore;

namespace GestionCommerciale.Services
{
    /// <summary>
    /// S20 : cycle d'achat complet, seul endroit qui crée ou modifie une commande fournisseur ou un bon de réception.
    /// <para>Commande : brouillon « En attente » (modifiable) → « Confirmée » (envoyée au fournisseur, réceptions possibles)
    /// → « Partiellement reçue » → « Reçue ». « Annulée » tant que rien n'a été reçu.</para>
    /// <para>Réception : brouillon (aucun effet sur le stock) → « Validé » (entrée en stock, quantité reçue cumulée sur la commande)
    /// → « Annulé » (sortie de stock inverse si le bon était validé).</para>
    /// <para>Les prix et la TVA ne viennent jamais du navigateur pour les montants : chaque ligne est recalculée ici, au millime
    /// (CalculTotaux). La TVA d'une ligne est celle de l'article au moment de la commande, figée ensuite.</para>
    /// </summary>
    public class AchatService
    {
        public const string SourceBonReception = "BonReception";
        public const int QuantiteMaximale = 9_999_999;
        public const decimal PrixMaximal = 9_999_999.999m;
        public const string MessageEchecEnregistrement = "L'enregistrement a échoué (rien n'a été enregistré). Réessayez ; si le problème persiste, prévenez l'administrateur.";

        public sealed record LigneCommandeSaisie(int ArticleId, int Quantite, decimal PrixUnitaireHT);
        public sealed record LigneReceptionSaisie(int LigneCommandeFournisseurId, int Quantite);

        private readonly ApplicationDbContext _context;
        private readonly IStockService _stock;
        private readonly INumerotationService _numerotation;
        private readonly IRetenueSourceService _retenue;

        public AchatService(ApplicationDbContext context, IStockService stock, INumerotationService numerotation, IRetenueSourceService retenue)
        {
            _context = context;
            _stock = stock;
            _numerotation = numerotation;
            _retenue = retenue;
        }

        // ------------------------------------------------------------------ libellés

        /// <summary>Libellé d'un statut de commande FOURNISSEUR (le statut « En préparation » y signifie « partiellement reçue »).</summary>
        public static string LibelleStatutCommande(StatutCommande statut) => statut switch
        {
            StatutCommande.EnAttente => "En attente (brouillon)",
            StatutCommande.Confirmee => "Confirmée",
            StatutCommande.EnPreparation => "Partiellement reçue",
            StatutCommande.Livree => "Reçue",
            StatutCommande.Annulee => "Annulée",
            _ => statut.ToString()
        };

        public static string ClasseStatutCommande(StatutCommande statut) => statut switch
        {
            StatutCommande.EnAttente => "bg-secondary",
            StatutCommande.Confirmee => "bg-primary",
            StatutCommande.EnPreparation => "bg-warning text-dark",
            StatutCommande.Livree => "bg-success",
            StatutCommande.Annulee => "bg-danger",
            _ => "bg-light text-dark"
        };

        public static string LibelleStatutReception(StatutBonReception statut) => statut switch
        {
            StatutBonReception.Brouillon => "Brouillon",
            StatutBonReception.Valide => "Validé (en stock)",
            StatutBonReception.Liquide => "Liquidé",
            StatutBonReception.Annule => "Annulé",
            _ => statut.ToString()
        };

        public static string ClasseStatutReception(StatutBonReception statut) => statut switch
        {
            StatutBonReception.Brouillon => "bg-secondary",
            StatutBonReception.Valide => "bg-success",
            StatutBonReception.Liquide => "bg-info text-dark",
            StatutBonReception.Annule => "bg-danger",
            _ => "bg-light text-dark"
        };

        /// <summary>Statuts de commande pour lesquels une réception peut être saisie.</summary>
        public static readonly StatutCommande[] StatutsAutorisantUneReception = { StatutCommande.Confirmee, StatutCommande.EnPreparation };

        // ------------------------------------------------------------------ commandes

        public async Task<(CommandeFournisseur? Commande, string? Erreur)> CreerCommandeAsync(
            int fournisseurId, DateTime? dateLivraisonPrevue, string? commentaire, IReadOnlyList<LigneCommandeSaisie> lignes)
        {
            var commande = new CommandeFournisseur
            {
                DateCommande = DateTime.Today,
                DateCreation = DateTime.Now,
                Statut = StatutCommande.EnAttente
            };
            var erreur = await RemplirCommandeAsync(commande, fournisseurId, dateLivraisonPrevue, commentaire, lignes);
            if (erreur != null) return (null, erreur);

            await using var tx = await _context.Database.BeginTransactionAsync();
            try
            {
                commande.NumeroCommande = await _numerotation.ProchainNumeroAsync("CF", DateTime.Today);
                _context.CommandesFournisseur.Add(commande);
                await _context.SaveChangesAsync();
            }
            catch (Exception ex) when (ErreursSql.EstInterblocage(ex))
            {
                // Victime d'un interblocage : la transaction est annulée (rien n'est enregistré, le numéro est rendu).
                _context.ChangeTracker.Clear();
                return (null, ErreursSql.MessageInterblocage);
            }
            catch (DbUpdateException)
            {
                _context.ChangeTracker.Clear();   // transaction annulée à la sortie : ni commande, ni numéro consommé
                return (null, MessageEchecEnregistrement);
            }
            await tx.CommitAsync();
            return (commande, null);
        }

        /// <summary>Modifie un brouillon (« En attente ») : fournisseur, dates, commentaire et lignes (remplacées).</summary>
        public async Task<(bool Succes, string? Erreur)> ModifierCommandeAsync(
            int commandeId, int fournisseurId, DateTime? dateLivraisonPrevue, string? commentaire, IReadOnlyList<LigneCommandeSaisie> lignes)
        {
            var commande = await _context.CommandesFournisseur.Include(c => c.LignesCommande)
                .FirstOrDefaultAsync(c => c.Id == commandeId);
            if (commande == null) return (false, "Commande introuvable.");
            if (commande.Statut != StatutCommande.EnAttente)
                return (false, $"Seule une commande « {LibelleStatutCommande(StatutCommande.EnAttente)} » peut être modifiée " +
                               $"(statut actuel : {LibelleStatutCommande(commande.Statut)}).");
            if (await _context.BonsReception.AnyAsync(b => b.CommandeFournisseurId == commandeId))
                return (false, "Un bon de réception existe déjà pour cette commande : elle ne peut plus être modifiée.");

            var anciennes = commande.LignesCommande.ToList();
            commande.LignesCommande.Clear();
            var erreur = await RemplirCommandeAsync(commande, fournisseurId, dateLivraisonPrevue, commentaire, lignes);
            if (erreur != null)
            {
                foreach (var l in anciennes) commande.LignesCommande.Add(l);
                return (false, erreur);
            }
            _context.LignesCommandeFournisseur.RemoveRange(anciennes);
            commande.DateModification = DateTime.Now;
            await _context.SaveChangesAsync();
            return (true, null);
        }

        private async Task<string?> RemplirCommandeAsync(CommandeFournisseur commande, int fournisseurId, DateTime? dateLivraisonPrevue,
            string? commentaire, IReadOnlyList<LigneCommandeSaisie> lignes)
        {
            var fournisseur = await _context.Fournisseurs.AsNoTracking().FirstOrDefaultAsync(f => f.Id == fournisseurId);
            if (fournisseur == null) return "Choisissez un fournisseur.";
            if (!fournisseur.EstActif) return $"Le fournisseur « {fournisseur.Nom} » est inactif.";

            if (dateLivraisonPrevue.HasValue && dateLivraisonPrevue.Value.Date < commande.DateCommande.Date)
                return "La date de livraison prévue ne peut pas être antérieure à la date de la commande.";

            commentaire = string.IsNullOrWhiteSpace(commentaire) ? string.Empty : commentaire.Trim();
            if (commentaire.Length > 1000) return "Le commentaire ne doit pas dépasser 1 000 caractères.";

            if (lignes.Count == 0) return "Ajoutez au moins un article à la commande.";
            var doublon = lignes.GroupBy(l => l.ArticleId).FirstOrDefault(g => g.Count() > 1);
            var ids = lignes.Select(l => l.ArticleId).Distinct().ToList();
            var articles = await _context.Articles.AsNoTracking().Where(a => ids.Contains(a.ID)).ToDictionaryAsync(a => a.ID);
            if (doublon != null)
                return $"L'article « {articles.GetValueOrDefault(doublon.Key)?.Libelle ?? doublon.Key.ToString()} » figure deux fois : " +
                       "regroupez les quantités sur une seule ligne.";

            var nouvelles = new List<LigneCommandeFournisseur>();
            foreach (var l in lignes)
            {
                if (!articles.TryGetValue(l.ArticleId, out var article)) return "Un article de la commande est introuvable.";
                if (!article.EstActif) return $"L'article « {article.Libelle} » est inactif.";
                if (l.Quantite <= 0) return $"Ligne « {article.Libelle} » : la quantité doit être supérieure à zéro.";
                if (l.Quantite > QuantiteMaximale) return $"Ligne « {article.Libelle} » : quantité trop grande.";
                if (l.PrixUnitaireHT < 0) return $"Ligne « {article.Libelle} » : le prix ne peut pas être négatif.";
                if (l.PrixUnitaireHT > PrixMaximal) return $"Ligne « {article.Libelle} » : prix trop grand.";

                var prix = CalculTotaux.Arrondir(l.PrixUnitaireHT);
                nouvelles.Add(new LigneCommandeFournisseur
                {
                    ArticleId = article.ID,
                    Quantite = l.Quantite,
                    PrixUnitaire = prix,
                    TauxTVA = article.TauxTVA,                             // TVA de l'article, figée
                    MontantLigne = CalculTotaux.Arrondir(l.Quantite * prix)
                });
            }

            var totaux = CalculTotaux.CalculerTotaux(nouvelles.Select(l => (l.MontantLigne, l.TauxTVA)), 0m);
            commande.FournisseurId = fournisseurId;
            commande.DateLivraisonPrevue = dateLivraisonPrevue?.Date;
            commande.Commentaire = commentaire;
            commande.MontantHT = totaux.TotalHTNet;
            commande.MontantTVA = totaux.TotalTVA;
            commande.MontantTTC = totaux.TotalTTC;
            foreach (var l in nouvelles) commande.LignesCommande.Add(l);
            return null;
        }

        public async Task<(bool Succes, string? Erreur)> ConfirmerCommandeAsync(int commandeId)
        {
            var commande = await _context.CommandesFournisseur.Include(c => c.LignesCommande).FirstOrDefaultAsync(c => c.Id == commandeId);
            if (commande == null) return (false, "Commande introuvable.");
            if (commande.Statut != StatutCommande.EnAttente)
                return (false, $"Cette commande est déjà au statut « {LibelleStatutCommande(commande.Statut)} ».");
            if (commande.LignesCommande.Count == 0) return (false, "La commande ne contient aucune ligne.");
            commande.Statut = StatutCommande.Confirmee;
            commande.DateModification = DateTime.Now;
            await _context.SaveChangesAsync();
            return (true, null);
        }

        /// <summary>Annule une commande tant que rien n'a été reçu et qu'aucun bon de réception n'est en cours.</summary>
        public async Task<(bool Succes, string? Erreur)> AnnulerCommandeAsync(int commandeId)
        {
            await using var tx = await _context.Database.BeginTransactionAsync();
            await VerrouillerCommandeAsync(commandeId);
            var commande = await _context.CommandesFournisseur.Include(c => c.LignesCommande).FirstOrDefaultAsync(c => c.Id == commandeId);
            if (commande == null) return (false, "Commande introuvable.");
            if (commande.Statut == StatutCommande.Annulee) return (false, "Cette commande est déjà annulée.");
            if (commande.LignesCommande.Any(l => l.QuantiteRecue > 0))
                return (false, "De la marchandise a déjà été reçue sur cette commande : elle ne peut pas être annulée. " +
                               "Annulez d'abord les bons de réception validés.");
            if (await _context.BonsReception.AnyAsync(b => b.CommandeFournisseurId == commandeId && b.Statut != StatutBonReception.Annule))
                return (false, "Un bon de réception non annulé existe pour cette commande : annulez-le d'abord.");

            commande.Statut = StatutCommande.Annulee;
            commande.DateModification = DateTime.Now;
            await _context.SaveChangesAsync();
            await tx.CommitAsync();
            return (true, null);
        }

        // ------------------------------------------------------------------ réceptions

        /// <summary>
        /// Reste à réceptionner par ligne de commande : commandé − reçu (bons validés) − quantités des bons BROUILLONS (hors bon exclu).
        /// C'est la limite d'une nouvelle saisie de réception.
        /// </summary>
        public async Task<Dictionary<int, int>> ResteAReceptionnerAsync(int commandeId, int? exclureBonReceptionId = null)
        {
            var lignes = await _context.LignesCommandeFournisseur.AsNoTracking()
                .Where(l => l.CommandeFournisseurId == commandeId)
                .Select(l => new { l.Id, l.Quantite, l.QuantiteRecue })
                .ToListAsync();
            var brouillons = await QuantitesBrouillonsAsync(commandeId, exclureBonReceptionId);
            return lignes.ToDictionary(l => l.Id, l => Math.Max(0, l.Quantite - l.QuantiteRecue - brouillons.GetValueOrDefault(l.Id)));
        }

        private async Task<Dictionary<int, int>> QuantitesBrouillonsAsync(int commandeId, int? exclureBonReceptionId)
            => await _context.LignesBonReception.AsNoTracking()
                .Where(l => l.LigneCommandeFournisseurId != null
                            && l.BonReception.CommandeFournisseurId == commandeId
                            && l.BonReception.Statut == StatutBonReception.Brouillon
                            && (exclureBonReceptionId == null || l.BonReceptionId != exclureBonReceptionId))
                .GroupBy(l => l.LigneCommandeFournisseurId!.Value)
                .Select(g => new { g.Key, Quantite = g.Sum(x => x.Quantite) })
                .ToDictionaryAsync(x => x.Key, x => x.Quantite);

        public async Task<(BonReception? Bon, string? Erreur)> CreerReceptionAsync(int commandeId, DateTime dateReception,
            string? referenceFournisseur, string? commentaire, IReadOnlyList<LigneReceptionSaisie> lignes, string utilisateur)
        {
            await using var tx = await _context.Database.BeginTransactionAsync();
            await VerrouillerCommandeAsync(commandeId);

            var commande = await _context.CommandesFournisseur
                .Include(c => c.Fournisseur)
                .Include(c => c.LignesCommande).ThenInclude(l => l.Article)
                .FirstOrDefaultAsync(c => c.Id == commandeId);
            if (commande == null) return (null, "Commande introuvable.");
            if (!StatutsAutorisantUneReception.Contains(commande.Statut))
                return (null, $"Une réception n'est possible que sur une commande confirmée ou partiellement reçue " +
                              $"(statut actuel : {LibelleStatutCommande(commande.Statut)}).");

            if (dateReception.Date > DateTime.Today) return (null, "La date de réception ne peut pas être dans le futur.");
            if (dateReception.Date < commande.DateCommande.Date)
                return (null, "La date de réception ne peut pas être antérieure à la date de la commande.");
            referenceFournisseur = string.IsNullOrWhiteSpace(referenceFournisseur) ? null : referenceFournisseur.Trim();
            if (referenceFournisseur is { Length: > 50 }) return (null, "La référence du fournisseur ne doit pas dépasser 50 caractères.");
            commentaire = string.IsNullOrWhiteSpace(commentaire) ? null : commentaire.Trim();
            if (commentaire is { Length: > 1000 }) return (null, "Le commentaire ne doit pas dépasser 1 000 caractères.");

            var saisies = lignes.Where(l => l.Quantite != 0).ToList();
            if (saisies.Count == 0) return (null, "Indiquez la quantité reçue d'au moins une ligne.");
            if (saisies.GroupBy(l => l.LigneCommandeFournisseurId).Any(g => g.Count() > 1))
                return (null, "Une ligne de la commande figure deux fois.");

            var reste = await ResteAReceptionnerAsync(commandeId);
            var bon = new BonReception
            {
                FournisseurId = commande.FournisseurId,
                Fournisseur = commande.Fournisseur,
                CommandeFournisseurId = commande.Id,
                ReferenceFournisseur = referenceFournisseur,
                DateReception = dateReception.Date,
                HeureReception = DateTime.Now.TimeOfDay,
                Commentaire = commentaire,
                Statut = StatutBonReception.Brouillon,
                CreatedBy = string.IsNullOrWhiteSpace(utilisateur) ? "Système" : utilisateur,
                DateCreation = DateTime.Now
            };
            foreach (var s in saisies)
            {
                var ligne = commande.LignesCommande.FirstOrDefault(l => l.Id == s.LigneCommandeFournisseurId);
                if (ligne == null) return (null, "Une ligne reçue n'appartient pas à cette commande.");
                if (s.Quantite < 0) return (null, $"Ligne « {ligne.Article.Libelle} » : la quantité ne peut pas être négative.");
                var disponible = reste.GetValueOrDefault(ligne.Id);
                if (s.Quantite > disponible)
                    return (null, $"Ligne « {ligne.Article.Libelle} » : quantité reçue {s.Quantite}, reste à recevoir {disponible} " +
                                  $"(commandée {ligne.Quantite}, déjà reçue {ligne.QuantiteRecue}, " +
                                  $"en attente dans d'autres bons {ligne.Quantite - ligne.QuantiteRecue - disponible}).");
                bon.Lignes.Add(new LigneBonReception
                {
                    LigneCommandeFournisseurId = ligne.Id,
                    ArticleId = ligne.ArticleId,
                    Quantite = s.Quantite,
                    PrixUnitaireHT = ligne.PrixUnitaire,     // prix négocié de la commande
                    TauxTVA = ligne.TauxTVA                  // TVA figée de la commande
                });
            }
            CalculerMontants(bon);

            try
            {
                bon.NumeroInterne = await _numerotation.ProchainNumeroAsync("BR", DateTime.Today);
                _context.BonsReception.Add(bon);
                await _context.SaveChangesAsync();
            }
            catch (Exception ex) when (ErreursSql.EstInterblocage(ex))
            {
                // Victime d'un interblocage : la transaction est annulée (rien n'est enregistré, le numéro est rendu).
                _context.ChangeTracker.Clear();
                return (null, ErreursSql.MessageInterblocage);
            }
            catch (DbUpdateException)
            {
                _context.ChangeTracker.Clear();   // transaction annulée à la sortie : ni bon, ni numéro consommé
                return (null, MessageEchecEnregistrement);
            }
            await tx.CommitAsync();
            return (bon, null);
        }

        /// <summary>
        /// S36 : coût de revient unitaire de chaque ligne. Les frais sont répartis au prorata du montant HT des lignes
        /// (la dernière ligne reçoit le reste, pour que la somme des parts fasse exactement les frais), puis divisés par la quantité.
        /// Sans montant HT (lignes gratuites), les frais sont répartis au prorata des quantités.
        /// </summary>
        public static Dictionary<LigneBonReception, decimal> CoutsDeRevient(IReadOnlyList<LigneBonReception> lignes, decimal frais)
        {
            var resultat = new Dictionary<LigneBonReception, decimal>();
            var poids = lignes.Select(l => CalculTotaux.Arrondir(l.Quantite * l.PrixUnitaireHT)).ToList();
            if (poids.Sum() == 0) poids = lignes.Select(l => (decimal)l.Quantite).ToList();
            var total = poids.Sum();
            var reparti = 0m;
            for (var i = 0; i < lignes.Count; i++)
            {
                var l = lignes[i];
                var part = total == 0 ? 0 : i == lignes.Count - 1 ? frais - reparti : CalculTotaux.Arrondir(frais * poids[i] / total);
                reparti += part;
                resultat[l] = l.Quantite > 0 ? CalculTotaux.Arrondir(l.PrixUnitaireHT + part / l.Quantite) : l.PrixUnitaireHT;
            }
            return resultat;
        }

        /// <summary>Montants du bon au millime, TVA par taux, puis retenue à la source (règle existante, taux du fournisseur).</summary>
        private void CalculerMontants(BonReception bon)
        {
            var totaux = CalculTotaux.CalculerTotaux(
                bon.Lignes.Select(l => (CalculTotaux.Arrondir(l.Quantite * l.PrixUnitaireHT), l.TauxTVA)), 0m);
            bon.MontantHT = totaux.TotalHTNet;
            bon.MontantTVA = totaux.TotalTVA;
            bon.MontantTTC = totaux.TotalTTC;
            _retenue.AppliquerRetenueSource(bon);
        }

        /// <summary>Valide un brouillon : entrée en stock de chaque ligne, quantité reçue cumulée, statut de la commande mis à jour.</summary>
        /// <param name="fraisApproche">S36 : frais d'approche HT à répartir (null = ceux déjà portés par le bon).</param>
        /// <param name="depotId">S37 : dépôt de réception (null : dépôt principal).</param>
        public async Task<(bool Succes, string? Erreur)> ValiderReceptionAsync(int bonReceptionId, decimal? fraisApproche = null, int? depotId = null)
        {
            if (fraisApproche is < 0 or > PrixMaximal) return (false, "Les frais d'approche doivent être positifs (ou nuls).");
            await using var tx = await _context.Database.BeginTransactionAsync();
            var commandeId = await _context.BonsReception.AsNoTracking()
                .Where(b => b.Id == bonReceptionId).Select(b => (int?)b.CommandeFournisseurId).FirstOrDefaultAsync();
            if (commandeId == null) return (false, "Bon de réception introuvable.");
            await VerrouillerCommandeAsync(commandeId.Value);

            var bon = await _context.BonsReception
                .Include(b => b.Lignes).ThenInclude(l => l.Article)
                .Include(b => b.CommandeFournisseur).ThenInclude(c => c.LignesCommande)
                .FirstAsync(b => b.Id == bonReceptionId);
            if (bon.Statut != StatutBonReception.Brouillon) return (false, "Seul un brouillon peut être validé.");
            if (bon.Lignes.Count == 0) return (false, "Le bon de réception ne contient aucune ligne.");
            var commande = bon.CommandeFournisseur;
            if (!StatutsAutorisantUneReception.Contains(commande.Statut))
                return (false, $"La commande {commande.NumeroCommande} est au statut « {LibelleStatutCommande(commande.Statut)} » : " +
                               "ce bon de réception ne peut pas être validé.");

            // 1. Tous les contrôles d'abord : rien n'est modifié si une ligne est refusée.
            var correspondances = new List<(LigneBonReception Ligne, LigneCommandeFournisseur LigneCommande)>();
            foreach (var ligne in bon.Lignes)
            {
                // Ancien brouillon (avant S20) : la ligne de commande est retrouvée par l'article, si elle est unique.
                var ligneCommande = ligne.LigneCommandeFournisseurId != null
                    ? commande.LignesCommande.FirstOrDefault(l => l.Id == ligne.LigneCommandeFournisseurId)
                    : commande.LignesCommande.Count(l => l.ArticleId == ligne.ArticleId) == 1
                        ? commande.LignesCommande.Single(l => l.ArticleId == ligne.ArticleId) : null;
                if (ligneCommande == null)
                    return (false, $"Ligne « {ligne.Article.Libelle} » : elle ne correspond à aucune ligne de la commande. Recréez le bon.");
                if (ligne.Quantite <= 0) return (false, "Les quantités doivent être supérieures à zéro.");
                correspondances.Add((ligne, ligneCommande));
            }
            foreach (var g in correspondances.GroupBy(c => c.LigneCommande))
            {
                var recue = g.Sum(c => c.Ligne.Quantite);
                if (g.Key.QuantiteRecue + recue > g.Key.Quantite)
                    return (false, $"Ligne « {g.First().Ligne.Article.Libelle} » : quantité {recue}, reste à recevoir " +
                                   $"{g.Key.QuantiteRestante} (commandée {g.Key.Quantite}, déjà reçue {g.Key.QuantiteRecue}).");
            }

            // 2. Coût de revient (S36) : prix de la ligne + part des frais d'approche au prorata du montant HT.
            if (fraisApproche != null) bon.FraisApproche = CalculTotaux.Arrondir(fraisApproche.Value);
            var couts = CoutsDeRevient(bon.Lignes.ToList(), bon.FraisApproche);
            // S70 : un dossier d'importation clôturé pour cette commande donne le coût de revient (charges et droits compris).
            var coutsImport = await DossierImportService.CoutsPourCommandeAsync(_context, commande.Id);
            foreach (var ligne in bon.Lignes)
            {
                ligne.DossierImportId = null;
                if (coutsImport.TryGetValue(ligne.ArticleId, out var ci)) { couts[ligne] = ci.Cout; ligne.DossierImportId = ci.DossierId; }
            }
            var suivrePrix = await _context.ParametresSociete.Select(p => p.PrixAchatSuitDerniereReception).FirstOrDefaultAsync();

            // 3. Entrées en stock (coût moyen pondéré recalculé) et cumul des quantités reçues.
            foreach (var (ligne, ligneCommande) in correspondances)
            {
                ligne.LigneCommandeFournisseurId = ligneCommande.Id;
                ligne.CoutRevientUnitaire = couts[ligne];
                try
                {
                    await _stock.EnregistrerMouvementAsync(ligne.ArticleId, TypeMouvementStock.EntreeReception, ligne.Quantite,
                        $"Bon de réception {bon.NumeroInterne}", bon.NumeroInterne, SourceBonReception, bon.Id, couts[ligne], depotId);
                }
                catch (InvalidOperationException ex) { _context.ChangeTracker.Clear(); return (false, ex.Message); }   // dépôt inactif ou introuvable
                if (suivrePrix) ligne.Article.PrixAchatHT = couts[ligne];
                ligneCommande.QuantiteRecue += ligne.Quantite;
            }

            MettreAJourStatutCommande(commande);
            bon.DepotId = depotId;
            bon.Statut = StatutBonReception.Valide;
            bon.DateModification = DateTime.Now;
            await _context.SaveChangesAsync();
            await tx.CommitAsync();
            return (true, null);
        }

        /// <summary>
        /// Annule un bon. Brouillon : aucun effet sur le stock. Validé : sortie de stock inverse (refusée si la marchandise a déjà
        /// été vendue et que le stock ne suffit plus), quantité reçue retirée de la commande, statut de la commande recalculé.
        /// </summary>
        public async Task<(bool Succes, string? Erreur)> AnnulerReceptionAsync(int bonReceptionId)
        {
            await using var tx = await _context.Database.BeginTransactionAsync();
            var commandeId = await _context.BonsReception.AsNoTracking()
                .Where(b => b.Id == bonReceptionId).Select(b => (int?)b.CommandeFournisseurId).FirstOrDefaultAsync();
            if (commandeId == null) return (false, "Bon de réception introuvable.");
            await VerrouillerCommandeAsync(commandeId.Value);

            var bon = await _context.BonsReception
                .Include(b => b.Lignes).ThenInclude(l => l.Article)
                .Include(b => b.CommandeFournisseur).ThenInclude(c => c.LignesCommande)
                .FirstAsync(b => b.Id == bonReceptionId);
            if (bon.Statut == StatutBonReception.Annule) return (false, "Ce bon de réception est déjà annulé.");
            if (bon.Statut == StatutBonReception.Liquide) return (false, "Ce bon de réception est liquidé : il ne peut plus être annulé.");

            if (bon.Statut == StatutBonReception.Valide)
            {
                // Contrôle global d'abord (plusieurs lignes du même article) : rien n'est modifié si le stock ne suffit pas.
                foreach (var g in bon.Lignes.GroupBy(l => l.ArticleId))
                {
                    var article = g.First().Article;
                    var aRetirer = g.Sum(l => l.Quantite);
                    if (article.Quantite < aRetirer)
                        return (false, $"Impossible d'annuler : le stock de « {article.Libelle} » ({article.Quantite}) est inférieur " +
                                       $"à la quantité reçue par ce bon ({aRetirer}). Une partie a sans doute déjà été vendue.");
                }
                foreach (var ligne in bon.Lignes)
                {
                    try
                    {
                        await _stock.EnregistrerMouvementAsync(ligne.ArticleId, TypeMouvementStock.SortieAnnulationReception, ligne.Quantite,
                            $"Annulation du bon de réception {bon.NumeroInterne}", bon.NumeroInterne, SourceBonReception, bon.Id, depotId: bon.DepotId);
                    }
                    catch (InvalidOperationException ex)   // S37 : marchandise déjà sortie de ce dépôt (vendue ou transférée)
                    {
                        _context.ChangeTracker.Clear();
                        return (false, "Impossible d'annuler : " + ex.Message);
                    }
                    var ligneCommande = bon.CommandeFournisseur.LignesCommande.FirstOrDefault(l => l.Id == ligne.LigneCommandeFournisseurId);
                    if (ligneCommande != null) ligneCommande.QuantiteRecue = Math.Max(0, ligneCommande.QuantiteRecue - ligne.Quantite);
                }
                MettreAJourStatutCommande(bon.CommandeFournisseur);
            }

            bon.Statut = StatutBonReception.Annule;
            bon.DateModification = DateTime.Now;
            await _context.SaveChangesAsync();
            await tx.CommitAsync();
            return (true, null);
        }

        /// <summary>Statut d'une commande confirmée d'après ses quantités reçues.</summary>
        private static void MettreAJourStatutCommande(CommandeFournisseur commande)
        {
            if (commande.Statut is StatutCommande.Annulee or StatutCommande.EnAttente) return;
            if (commande.LignesCommande.All(l => l.QuantiteRecue >= l.Quantite))
            {
                commande.Statut = StatutCommande.Livree;
                commande.DateLivraisonReelle ??= DateTime.Today;
            }
            else
            {
                commande.Statut = commande.LignesCommande.Any(l => l.QuantiteRecue > 0) ? StatutCommande.EnPreparation : StatutCommande.Confirmee;
                commande.DateLivraisonReelle = null;
            }
            commande.DateModification = DateTime.Now;
        }

        /// <summary>
        /// Verrou de la commande (PostgreSQL, SELECT … FOR UPDATE) : sérialise réceptions, validations et annulations d'une même commande,
        /// comme pour les bons de livraison. Sans effet sous SQLite (tests).
        /// </summary>
        private async Task VerrouillerCommandeAsync(int commandeId)
        {
            if (!_context.Database.IsNpgsql()) return;
            _ = await _context.Database
                .SqlQuery<int>($@"SELECT ""Id"" AS ""Value"" FROM ""CommandesFournisseur"" WHERE ""Id"" = {commandeId} FOR UPDATE")
                .ToListAsync();
        }
    }
}
