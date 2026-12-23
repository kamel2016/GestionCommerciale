using GestionCommerciale.Data;
using GestionCommerciale.Enums;
using GestionCommerciale.Helpers;
using GestionCommerciale.Models;
using GestionCommerciale.Services.Interface;
using Microsoft.EntityFrameworkCore;

namespace GestionCommerciale.Services
{
    public class FactureService : IFactureService
    {
        /// <summary>Refus quand les paramètres de société sont absents ou incomplets (S18c : raison sociale, matricule fiscal et adresse obligatoires).</summary>
        public const string MessageParametresNonRenseignes =
            "Les paramètres de la société ne sont pas complets : un administrateur doit d'abord enregistrer la raison sociale, le matricule fiscal et l'adresse (menu Paramètres).";

        private readonly ApplicationDbContext _db;
        private readonly INumerotationService _numerotation;
        private readonly TimeProvider _temps;
        private readonly IStockService _stock;

        /// <summary>Valeur de <c>MouvementStock.SourceType</c> pour les mouvements créés par la validation d'une facture directe.</summary>
        public const string SourceFacture = "Facture";

        /// <param name="numerotation">Service unique de numérotation (compteur verrouillé, annulé avec la transaction de l'appelant).</param>
        /// <param name="temps">Horloge ; <see cref="TimeProvider.System"/> par défaut (injectable pour les tests).</param>
        /// <param name="stock">Seul point de création des mouvements de stock ; par défaut, un <see cref="StockService"/> sur le même contexte.</param>
        public FactureService(ApplicationDbContext db, INumerotationService numerotation, TimeProvider? temps = null, IStockService? stock = null)
            => (_db, _numerotation, _temps, _stock) = (db, numerotation, temps ?? TimeProvider.System, stock ?? new StockService(db));

        /// <summary>
        /// Crée une facture BROUILLON depuis un bon de livraison VALIDÉ, non encore facturé. Chaque ligne reprend l'article et la quantité
        /// du BL, et le prix, la TVA et la remise de la LIGNE DE COMMANDE liée (figés à la création de la commande) : jamais ceux de
        /// l'article du jour. La remise globale de la commande est reprise. Lève InvalidOperationException avec un message clair si le BL
        /// est introuvable, non validé, déjà facturé, vide, ou contient une ligne non liée à une ligne de commande.
        /// </summary>
        public async Task<Facture> CreerDepuisBonLivraisonAsync(int blId)
        {
            var bl = await _db.BonsLivraison
                .Include(b => b.Client)
                .Include(b => b.CommandeClient).ThenInclude(c => c!.Client)
                .Include(b => b.Lignes).ThenInclude(l => l.Article)
                .Include(b => b.Lignes).ThenInclude(l => l.LigneCommandeClient)
                .FirstOrDefaultAsync(b => b.ID == blId)
                ?? throw new InvalidOperationException("Bon de livraison introuvable.");

            ControlerBonFacturable(bl);

            var existante = await _db.Factures
                .Where(f => f.BonLivraisonId == bl.ID && f.Statut != StatutFacture.Annulee)
                .Select(f => new { f.Id, f.Numero })
                .FirstOrDefaultAsync();
            if (existante != null)
                throw new InvalidOperationException(
                    $"Ce bon de livraison est déjà facturé ({(existante.Numero != null ? "facture " + existante.Numero : "facture brouillon n° " + existante.Id)}).");

            var facture = new Facture
            {
                ClientId = bl.ClientId,
                Client = bl.Client,
                BonLivraisonId = bl.ID,
                Statut = StatutFacture.Brouillon,
                DateEcheance = DateTime.Today.AddDays(bl.Client?.DelaiPaiement ?? 0),   // délai de paiement du client (0 = comptant)
                RegleCalcul = 2,
                RemiseGlobalePourcent = bl.CommandeClient?.TauxRemiseGlobale ?? 0m
            };

            AjouterLignes(facture, bl, remiseParLigne: false);
            facture.BonsLivraison.Add(new FactureBonLivraison { BonLivraisonId = bl.ID });   // lien actif : garde « un BL = une facture » commune à toutes les factures

            var p = await ParametresAsync();
            Recalculer(facture, p);
            _db.Factures.Add(facture);
            try
            {
                await _db.SaveChangesAsync();
            }
            catch (DbUpdateException ex) when (EstViolationUniciteBonLivraison(ex))
            {
                // Course : une autre facture non annulée a été créée pour ce BL entre le contrôle et l'enregistrement (index unique).
                throw new InvalidOperationException("Ce bon de livraison est déjà facturé (une facture vient d'être créée en même temps).", ex);
            }
            return facture;
        }

        /// <summary>
        /// Crée une facture DIRECTE en brouillon pour un client passager actif (un client en compte passe par les BL). Chaque ligne reprend
        /// le prix de vente HT, la TVA et le marquage FODEC de l'article au jour de la création, puis les fige. Un même article saisi
        /// plusieurs fois donne une seule ligne (quantités additionnées). Quantités entières supérieures à zéro (le stock est en entiers).
        /// Ne touche PAS au stock : la sortie se fait à la validation. Échéance = jour même (paiement comptant). Aucune remise.
        /// Lève InvalidOperationException avec un message clair si une règle n'est pas respectée ; dans ce cas rien n'est enregistré.
        /// </summary>
        public async Task<Facture> CreerDirecteAsync(int clientId, IEnumerable<(int ArticleId, int Quantite)> lignes)
        {
            var client = await _db.Clients.FirstOrDefaultAsync(c => c.Id == clientId)
                ?? throw new InvalidOperationException("Client introuvable.");
            if (!client.EstActif)
                throw new InvalidOperationException($"Le client « {client.Nom} » est inactif : facturation impossible.");
            if (client.ModeFacturation != ModeFacturation.Passager)
                throw new InvalidOperationException(
                    $"Le client « {client.Nom} » est un client en compte : la facture directe est réservée aux clients passagers. " +
                    "Un client en compte passe par un bon de livraison, puis par la facture.");

            var demandees = lignes.ToList();
            if (demandees.Count == 0)
                throw new InvalidOperationException("La facture ne contient aucune ligne.");
            if (demandees.Any(l => l.Quantite <= 0))
                throw new InvalidOperationException("Les quantités doivent être des nombres entiers supérieurs à zéro.");

            var regroupees = demandees.GroupBy(l => l.ArticleId).Select(g => (ArticleId: g.Key, Quantite: g.Sum(l => l.Quantite))).ToList();
            var ids = regroupees.Select(l => l.ArticleId).ToList();
            var articles = await _db.Articles.Where(a => ids.Contains(a.ID)).ToDictionaryAsync(a => a.ID);
            var tarif = await new TarifService(_db).TarifAsync(client.Id, ids);   // S34 : grille, prix dégressifs, remise du client

            var facture = new Facture
            {
                ClientId = client.Id,
                Client = client,
                Statut = StatutFacture.Brouillon,
                DateEcheance = DateTime.Today,   // client passager : paiement comptant
                RegleCalcul = 2,
                RemiseGlobalePourcent = tarif.Remise
            };

            foreach (var (articleId, quantite) in regroupees)
            {
                if (!articles.TryGetValue(articleId, out var article))
                    throw new InvalidOperationException($"Article introuvable (n° {articleId}).");
                if (!article.EstActif)
                    throw new InvalidOperationException($"L'article « {article.Libelle} » est inactif : il ne peut pas être facturé.");

                facture.Lignes.Add(new LigneFacture
                {
                    ArticleId = article.ID,
                    Designation = article.Libelle,
                    Quantite = quantite,
                    PrixUnitaireHt = TarifService.Prix(tarif, article.ID, quantite).PrixHT,   // prix proposé au jour de la création, figé
                    TauxTva = article.TauxTVA,              // taux historique figé
                    RemisePourcent = 0m,
                    SoumiseFodec = article.Fodec
                });
            }

            var p = await ParametresAsync();
            Recalculer(facture, p);
            _db.Factures.Add(facture);
            await _db.SaveChangesAsync();
            return facture;
        }

        /// <summary>BL validés du client dont la date est dans le mois donné et qu'aucune facture non annulée ne couvre (lien actif ou ancienne facture à un seul BL).</summary>
        public async Task<List<BonLivraison>> BonsAFacturerAsync(int clientId, int annee, int mois)
        {
            var debut = new DateTime(annee, mois, 1);
            var fin = debut.AddMonths(1);
            var pris = _db.FacturesBonsLivraison.Where(l => l.Actif).Select(l => l.BonLivraisonId);
            var prisAnciens = _db.Factures.Where(f => f.BonLivraisonId != null && f.Statut != StatutFacture.Annulee).Select(f => f.BonLivraisonId!.Value);
            return await _db.BonsLivraison.AsNoTracking()
                .Include(b => b.Lignes).ThenInclude(l => l.Article)
                .Include(b => b.CommandeClient)
                .Where(b => b.ClientId == clientId && b.Statut == StatutBonLivraison.Valide && b.Date >= debut && b.Date < fin
                            && !pris.Contains(b.ID) && !prisAnciens.Contains(b.ID))
                .OrderBy(b => b.Date).ThenBy(b => b.ID)
                .ToListAsync();
        }

        /// <summary>
        /// Crée une facture MENSUELLE en brouillon pour un client en compte actif, regroupant des BL validés, non facturés, de CE client
        /// (chacun contrôlé comme pour une facture d'un seul BL). Chaque ligne reprend le prix et la TVA figés de sa commande. Remise : si toutes
        /// les commandes ont la même remise globale, c'est celle de la facture (comme pour un seul BL) ; sinon chaque ligne porte la remise de
        /// sa commande. Un seul timbre. Échéance = jour de création + délai de paiement du client (re-basée sur la date de validation).
        /// Lève InvalidOperationException avec un message clair ; dans ce cas rien n'est enregistré.
        /// </summary>
        public async Task<Facture> CreerMensuelleAsync(int clientId, IEnumerable<int> blIds)
        {
            var client = await _db.Clients.FirstOrDefaultAsync(c => c.Id == clientId)
                ?? throw new InvalidOperationException("Client introuvable.");
            if (!client.EstActif)
                throw new InvalidOperationException($"Le client « {client.Nom} » est inactif : facturation impossible.");
            if (client.ModeFacturation != ModeFacturation.EnCompte)
                throw new InvalidOperationException(
                    $"Le client « {client.Nom} » est un client passager : la facture mensuelle ne concerne que les clients en compte " +
                    "(un client passager reçoit une facture directe).");

            var ids = blIds.Distinct().ToList();
            if (ids.Count == 0)
                throw new InvalidOperationException("Aucun bon de livraison sélectionné.");

            var bons = await _db.BonsLivraison
                .Include(b => b.Client)
                .Include(b => b.CommandeClient).ThenInclude(c => c!.Client)
                .Include(b => b.Lignes).ThenInclude(l => l.Article)
                .Include(b => b.Lignes).ThenInclude(l => l.LigneCommandeClient)
                .Where(b => ids.Contains(b.ID))
                .OrderBy(b => b.Date).ThenBy(b => b.ID)
                .ToListAsync();

            var manquant = ids.FirstOrDefault(id => bons.All(b => b.ID != id));
            if (manquant != 0)
                throw new InvalidOperationException($"Bon de livraison introuvable (n° {manquant}).");

            foreach (var bl in bons)
            {
                if (bl.ClientId != clientId)
                    throw new InvalidOperationException(
                        $"Le bon de livraison {bl.Numero} n'appartient pas au client « {client.Nom} » : il ne peut pas figurer sur sa facture.");
                ControlerBonFacturable(bl);
            }

            var pris = await _db.FacturesBonsLivraison.Where(l => l.Actif && ids.Contains(l.BonLivraisonId)).Select(l => l.BonLivraisonId).ToListAsync();
            var prisAnciens = await _db.Factures.Where(f => f.BonLivraisonId != null && ids.Contains(f.BonLivraisonId.Value) && f.Statut != StatutFacture.Annulee)
                .Select(f => f.BonLivraisonId!.Value).ToListAsync();
            var dejaFacture = bons.FirstOrDefault(b => pris.Contains(b.ID) || prisAnciens.Contains(b.ID));
            if (dejaFacture != null)
                throw new InvalidOperationException($"Le bon de livraison {dejaFacture.Numero} est déjà facturé : retirez-le de la sélection.");

            var remises = bons.Select(b => b.CommandeClient!.TauxRemiseGlobale).Distinct().ToList();
            var remiseUnique = remises.Count == 1;
            var facture = new Facture
            {
                ClientId = client.Id,
                Client = client,
                Statut = StatutFacture.Brouillon,
                DateEcheance = DateTime.Today.AddDays(client.DelaiPaiement),   // délai du client (0 = comptant)
                RegleCalcul = 2,
                RemiseGlobalePourcent = remiseUnique ? remises[0] : 0m
            };
            foreach (var bl in bons)
            {
                AjouterLignes(facture, bl, remiseParLigne: !remiseUnique);
                facture.BonsLivraison.Add(new FactureBonLivraison { BonLivraisonId = bl.ID });
            }

            var p = await ParametresAsync();
            Recalculer(facture, p);
            _db.Factures.Add(facture);
            try
            {
                await _db.SaveChangesAsync();
            }
            catch (DbUpdateException ex) when (EstViolationUniciteBonLivraison(ex))
            {
                // Course : un de ces BL vient d'être facturé par une autre facture (index unique filtré sur les liens actifs).
                throw new InvalidOperationException("Un de ces bons de livraison vient d'être facturé par une autre facture. Rien n'a été enregistré : recommencez.", ex);
            }
            return facture;
        }

        private const string MessageConflitModification =
            "Cette facture a été validée ou modifiée par une autre opération. Rien n'a été enregistré : rechargez la page.";

        /// <summary>
        /// Modifie les lignes d'un brouillon de facture DIRECTE. Une ligne déjà présente ne change que de quantité (prix, TVA et FODEC restent
        /// ceux figés à la création) ; un article ajouté prend le prix, la TVA et le FODEC du jour ; un article absent de la liste est retiré.
        /// Les lignes d'une facture issue de bons de livraison ne se modifient pas (elles viennent de bons déjà livrés) : annuler le brouillon
        /// libère les bons. Ne touche pas au stock (il sort à la validation). Lève InvalidOperationException ; dans ce cas rien n'est enregistré.
        /// </summary>
        public async Task<Facture> ModifierDirecteAsync(int factureId, IEnumerable<(int ArticleId, int Quantite)> lignes)
        {
            var f = await _db.Factures
                .Include(x => x.Client)
                .Include(x => x.Lignes)
                .Include(x => x.BonsLivraison)
                .FirstOrDefaultAsync(x => x.Id == factureId)
                ?? throw new InvalidOperationException("Facture introuvable.");

            if (f.Statut != StatutFacture.Brouillon)
                throw new InvalidOperationException("Seul un brouillon peut être modifié : cette facture est " + (f.Statut == StatutFacture.Validee ? "validée." : "annulée."));
            if (f.BonLivraisonId != null || f.BonsLivraison.Any())
                throw new InvalidOperationException(
                    "Les lignes d'une facture issue de bons de livraison ne se modifient pas (elles viennent de bons déjà livrés). " +
                    "Annulez ce brouillon pour libérer les bons, puis refacturez.");
            if (f.RegleCalcul < 2)
                throw new InvalidOperationException("Les lignes d'une facture créée avant S10 ne se modifient pas.");

            var demandees = lignes.ToList();
            if (demandees.Count == 0)
                throw new InvalidOperationException("La facture ne contient aucune ligne.");
            if (demandees.Any(l => l.Quantite <= 0))
                throw new InvalidOperationException("Les quantités doivent être des nombres entiers supérieurs à zéro.");

            var regroupees = demandees.GroupBy(l => l.ArticleId).Select(g => (ArticleId: g.Key, Quantite: g.Sum(l => l.Quantite))).ToList();
            var voulus = regroupees.Select(l => l.ArticleId).ToHashSet();

            // Lignes retirées, et éventuels doublons d'un même article (ne devraient pas exister) : on n'en garde qu'une par article.
            var gardees = new Dictionary<int, LigneFacture>();
            foreach (var ligne in f.Lignes.ToList())
            {
                if (voulus.Contains(ligne.ArticleId) && !gardees.ContainsKey(ligne.ArticleId)) gardees[ligne.ArticleId] = ligne;
                else { f.Lignes.Remove(ligne); _db.LignesFacture.Remove(ligne); }
            }

            var nouveaux = regroupees.Where(l => !gardees.ContainsKey(l.ArticleId)).Select(l => l.ArticleId).ToList();
            var articles = await _db.Articles.Where(a => nouveaux.Contains(a.ID)).ToDictionaryAsync(a => a.ID);
            var tarif = await new TarifService(_db).TarifAsync(f.ClientId, regroupees.Select(l => l.ArticleId));

            foreach (var (articleId, quantite) in regroupees)
            {
                if (gardees.TryGetValue(articleId, out var existante))
                {
                    // TVA et FODEC figés. Prix figé aussi, sauf si la quantité change et que les prix dégressifs sont activés (S34).
                    if (existante.Quantite != quantite && tarif.Paliers.ContainsKey(articleId))
                        existante.PrixUnitaireHt = TarifService.Prix(tarif, articleId, quantite).PrixHT;
                    existante.Quantite = quantite;
                    continue;
                }
                if (!articles.TryGetValue(articleId, out var article))
                    throw new InvalidOperationException($"Article introuvable (n° {articleId}).");
                if (!article.EstActif)
                    throw new InvalidOperationException($"L'article « {article.Libelle} » est inactif : il ne peut pas être facturé.");
                f.Lignes.Add(new LigneFacture
                {
                    ArticleId = article.ID,
                    Designation = article.Libelle,
                    Quantite = quantite,
                    PrixUnitaireHt = TarifService.Prix(tarif, article.ID, quantite).PrixHT,
                    TauxTva = article.TauxTVA,
                    RemisePourcent = 0m,
                    SoumiseFodec = article.Fodec
                });
            }

            var p = await ParametresAsync();
            Recalculer(f, p);
            // Force l'écriture de la facture (donc le contrôle de version) même si ses totaux n'ont pas changé : une validation simultanée
            // doit toujours être détectée, sinon des lignes seraient modifiées sous une facture déjà validée.
            _db.Entry(f).Property(x => x.TotalHt).IsModified = true;
            try
            {
                await _db.SaveChangesAsync();
            }
            catch (DbUpdateConcurrencyException)
            {
                throw new InvalidOperationException(MessageConflitModification);
            }
            return f;
        }

        /// <summary>
        /// Change l'échéance d'un brouillon (tous types), jamais avant aujourd'hui. La date du brouillon passe à aujourd'hui pour que le délai
        /// (échéance moins date) soit compté depuis aujourd'hui : à la validation, ce même délai repart de la date de validation.
        /// </summary>
        public async Task ModifierEcheanceAsync(int factureId, DateTime echeance)
        {
            var f = await _db.Factures.FirstOrDefaultAsync(x => x.Id == factureId)
                ?? throw new InvalidOperationException("Facture introuvable.");
            if (f.Statut != StatutFacture.Brouillon)
                throw new InvalidOperationException("Seul un brouillon peut être modifié : cette facture est " + (f.Statut == StatutFacture.Validee ? "validée." : "annulée."));

            var aujourdhui = _temps.GetLocalNow().Date;
            if (echeance.Date < aujourdhui)
                throw new InvalidOperationException("L'échéance ne peut pas être antérieure à aujourd'hui.");

            f.Date = aujourdhui;
            f.DateEcheance = echeance.Date;
            try
            {
                await _db.SaveChangesAsync();
            }
            catch (DbUpdateConcurrencyException)
            {
                throw new InvalidOperationException(MessageConflitModification);
            }
        }

        /// <summary>Contrôles communs à toute facturation d'un BL : validé, avec lignes, lignes liées à SA commande, client cohérent avec celui de la commande.</summary>
        private static void ControlerBonFacturable(BonLivraison bl)
        {
            if (bl.Statut == StatutBonLivraison.Facture)
                throw new InvalidOperationException("Ce bon de livraison est déjà facturé.");
            if (bl.Statut != StatutBonLivraison.Valide)
                throw new InvalidOperationException($"Seul un bon de livraison validé peut être facturé (le bon {bl.Numero} est au statut : {bl.Statut.Libelle()}).");
            if (!bl.Lignes.Any())
                throw new InvalidOperationException($"Le bon de livraison {bl.Numero} ne contient aucune ligne.");
            if (bl.Lignes.Any(l => l.LigneCommandeClient == null))
                throw new InvalidOperationException($"Le bon de livraison {bl.Numero} contient une ligne non liée à une ligne de commande : facturation impossible.");

            // Le client du BL doit être celui de sa commande : sinon la facture, la retenue à la source et les règlements iraient au mauvais client.
            if (bl.CommandeClient == null || bl.Lignes.Any(l => l.LigneCommandeClient!.CommandeClientId != bl.CommandeClient.Id))
                throw new InvalidOperationException(
                    $"Facturation refusée : le bon de livraison {bl.Numero} n'est pas rattaché à la commande de ses lignes. " +
                    "Recréez-le depuis la commande, puis refacturez.");
            if (bl.ClientId == null || bl.ClientId != bl.CommandeClient.ClientId)
                throw new InvalidOperationException(
                    $"Facturation refusée : le bon de livraison {bl.Numero} est rattaché au client « {bl.Client?.Nom ?? "(aucun)"} » " +
                    $"alors que sa commande {bl.CommandeClient.NumeroCommande} appartient au client « {bl.CommandeClient.Client?.Nom} » (client attendu). " +
                    "Annulez ce bon de livraison puis recréez-en un depuis la commande avant de facturer.");
        }

        /// <summary>
        /// Ajoute les lignes d'un BL à la facture : article et quantité du BL, prix, TVA figés de la LIGNE DE COMMANDE, FODEC de l'article.
        /// <paramref name="remiseParLigne"/> : la remise globale de la commande du BL est portée par chaque ligne (facture mensuelle dont les
        /// commandes n'ont pas toutes la même remise) ; sinon aucune remise de ligne (la remise globale est celle de la facture).
        /// </summary>
        private static void AjouterLignes(Facture facture, BonLivraison bl, bool remiseParLigne)
        {
            foreach (var l in bl.Lignes)
                facture.Lignes.Add(new LigneFacture
                {
                    ArticleId = l.ArticleId,
                    Designation = l.Article.Libelle,
                    Quantite = l.Quantite,
                    PrixUnitaireHt = l.LigneCommandeClient!.PrixUnitaire,   // prix figé de la commande
                    TauxTva = l.LigneCommandeClient.TauxTVA,                // TVA figée de la commande
                    RemisePourcent = remiseParLigne ? bl.CommandeClient!.TauxRemiseGlobale : 0m,
                    SoumiseFodec = l.Article.Fodec                          // marquage de l'article, copié puis figé sur la ligne
                });
        }

        /// <summary>Vrai si l'exception vient d'un index unique « un BL = une seule facture non annulée » (voir ErreursSql).</summary>
        private static bool EstViolationUniciteBonLivraison(DbUpdateException ex)
            => Helpers.ErreursSql.EstDoublon(ex, "IX_Factures_BonLivraisonId", "Factures.BonLivraisonId")
            || Helpers.ErreursSql.EstDoublon(ex, "IX_FacturesBonsLivraison_BonLivraisonId", "FacturesBonsLivraison.BonLivraisonId");

        /// <summary>
        /// Calcule les montants d'un brouillon de règle 2 par CalculTotaux : ligne = Quantité x Prix x (1 - remise ligne), arrondie au millime ;
        /// puis remise globale, FODEC sur les lignes marquées, TVA par taux (base selon le paramètre société), timbre : un seul mode
        /// d'arrondi (au millime, demi loin de zéro). Ne fait RIEN pour une facture de règle 1 (créée avant S10) ni pour une facture validée :
        /// leurs montants ne sont jamais recalculés, même si les paramètres société changent.
        /// </summary>
        public void Recalculer(Facture f, ParametresSociete p)
        {
            if (f.RegleCalcul < 2 || f.Statut == StatutFacture.Validee) return;

            foreach (var l in f.Lignes)
                l.TotalHt = CalculTotaux.Arrondir(l.Quantite * l.PrixUnitaireHt * (1 - l.RemisePourcent / 100m));

            var totaux = CalculTotaux.CalculerTotaux(
                f.Lignes.Select(l => (l.TotalHt, l.TauxTva, l.SoumiseFodec)),
                f.RemiseGlobalePourcent, p.TauxFodec, p.BaseTvaInclutFodec, p.TimbreFiscal);

            f.TotalHt = totaux.TotalHTNet;
            f.MontantFodec = totaux.MontantFodec;
            f.TotalTva = totaux.TotalTVA;
            f.TimbreFiscal = totaux.Timbre;
            f.TotalTtc = totaux.TotalTTC;
            f.TauxFodec = p.TauxFodec;                        // figés avec les montants (récapitulatif TVA du PDF)
            f.BaseTvaInclutFodec = p.BaseTvaInclutFodec;

            // ---- Retenue à la source (inchangée : hors périmètre de S10, voir S11) ----
            var ttcHorsTimbre = f.TotalTtc - f.TimbreFiscal;

            bool soumise = p.RetenueActive
                           && f.Client != null
                           && f.Client.SoumisRetenueSource;

            f.RetenueSourceApplicable = soumise;

            if (soumise)
            {
                f.TauxRetenueSource = f.Client!.TauxRetenueSource;
                f.MontantRetenueSource = RetenueSourceHelper.Calculer(ttcHorsTimbre, f.TauxRetenueSource);
            }
            else
            {
                f.TauxRetenueSource = 0;
                f.MontantRetenueSource = 0;
            }

            f.NetAPayer = f.TotalTtc - f.MontantRetenueSource;
        }
        /// <summary>Paramètres de la société ; refus avec un message clair s'ils n'ont jamais été enregistrés.</summary>
        private async Task<ParametresSociete> ParametresAsync()
            {
            var p = await _db.ParametresSociete.FirstOrDefaultAsync();
            if (p == null || !p.EstCompletPourFacturer()) throw new InvalidOperationException(MessageParametresNonRenseignes);
            return p;
        }

        public async Task<(bool, string?)> ValiderAsync(int id)
        {
            await using var tx = await _db.Database.BeginTransactionAsync();
            var f = await _db.Factures
                            .Include(x => x.Client)
                            .Include(x => x.Lignes)
                            .Include(x => x.BonsLivraison)
                            .FirstAsync(x => x.Id == id);

            if (f.Statut != StatutFacture.Brouillon) return (false, "Facture déjà validée.");
            if (!f.Lignes.Any()) return (false, "Facture vide.");

            var p = await _db.ParametresSociete.FirstOrDefaultAsync();
            if (p == null || !p.EstCompletPourFacturer()) return (false, MessageParametresNonRenseignes);
            Recalculer(f, p);   // sans effet pour un brouillon de règle 1 : ses montants restent ceux enregistrés

            // Facture DIRECTE (règle 2, sans bon de livraison) : c'est ELLE qui fait sortir le stock, à la validation. Une facture issue d'un
            // BL n'y touche pas (le BL l'a déjà fait). Contrôle de TOUT le stock avant la moindre écriture : tout ou rien.
            var sortieDeStock = f.BonLivraisonId == null && !f.BonsLivraison.Any() && f.RegleCalcul >= 2;
            List<(Article Article, int Quantite)> sorties = new();
            if (sortieDeStock)
            {
                if (f.Lignes.Any(l => l.Quantite != decimal.Truncate(l.Quantite) || l.Quantite <= 0))
                    return (false, "Les quantités doivent être des nombres entiers supérieurs à zéro pour sortir le stock.");
                var ids = f.Lignes.Select(l => l.ArticleId).Distinct().ToList();
                var articles = await _db.Articles.Where(a => ids.Contains(a.ID)).ToDictionaryAsync(a => a.ID);
                foreach (var g in f.Lignes.GroupBy(l => l.ArticleId).OrderBy(g => g.Key))
                {
                    var article = articles[g.Key];
                    var demande = (int)g.Sum(l => l.Quantite);
                    if (article.Quantite < demande)
                        return (false, $"Stock insuffisant pour {article.Libelle} (disponible : {article.Quantite}, demandé : {demande}). Rien n'a été enregistré.");
                    sorties.Add((article, demande));
                }
            }

            // Décision du 2026-12-06 : la date de la facture est celle de la VALIDATION (les numéros suivent ainsi l'ordre des dates) et
            // l'exercice en découle. Le délai de paiement choisi à la création est conservé (échéance = nouvelle date + même délai).
            var dateValidation = _temps.GetLocalNow().Date;
            if (f.DateEcheance.HasValue)
                f.DateEcheance = dateValidation.AddDays((f.DateEcheance.Value.Date - f.Date.Date).TotalDays);
            f.Date = dateValidation;

            // Numéro attribué ICI seulement (jamais à un brouillon), dans la transaction : annulé avec elle si la validation échoue.
            f.Numero = await _numerotation.ProchainNumeroAsync("FAC", dateValidation);
            f.Statut = StatutFacture.Validee;

            // S39 : coût de revient figé à la validation (marges) et commercial du client (commissions).
            var idsCout = f.Lignes.Select(l => l.ArticleId).Distinct().ToList();
            var couts = await _db.Articles.Where(a => idsCout.Contains(a.ID)).ToDictionaryAsync(a => a.ID, a => StockService.CoutMoyen(a));
            foreach (var l in f.Lignes) l.CoutUnitaire = couts.GetValueOrDefault(l.ArticleId);
            f.CommercialId ??= f.Client?.CommercialId;

            foreach (var (article, quantite) in sorties)   // ordre des articles croissant : toujours le même, donc pas d'interblocage entre deux validations
            {
                try
                {
                    await _stock.EnregistrerMouvementAsync(article.ID, TypeMouvementStock.SortieFacture, quantite,
                        $"Facture {f.Numero}", f.Numero, SourceFacture, f.Id);
                }
                catch (InvalidOperationException ex)   // stock devenu insuffisant entre le contrôle et la sortie : tout est annulé
                {
                    return (false, ex.Message);
                }
            }
            try
            {
                await _db.SaveChangesAsync();
            }
            catch (DbUpdateConcurrencyException)
            {
                // Une autre opération a modifié ou validé cette facture entre la lecture et l'enregistrement : rien n'est enregistré
                // (la transaction est annulée à la sortie, le numéro pris est rendu).
                return (false, "Cette facture a déjà été validée ou modifiée par une autre opération (ou le stock d'un de ses articles a changé). Rien n'a été enregistré : rechargez la page et recommencez.");
            }
            await tx.CommitAsync();
            return (true, null);
        }

        public async Task<(bool, string?)> AnnulerAsync(int id)
        {
            var f = await _db.Factures.Include(x => x.BonsLivraison).FirstOrDefaultAsync(x => x.Id == id);
            if (f == null) return (false, "Introuvable.");
            if (f.Statut == StatutFacture.Validee)
                return (false, "Une facture validée ne s'annule pas : créez un avoir.");
            f.Statut = StatutFacture.Annulee;
            foreach (var lien in f.BonsLivraison) lien.Actif = false;   // les BL redeviennent facturables ; les liens restent pour l'historique
            await _db.SaveChangesAsync();
            return (true, null);
        }
    }
}
