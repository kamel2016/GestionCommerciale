using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace GestionCommerciale.Models
{
    public class ParametresSociete
    {
        public int ID { get; set; }

        // ============================================
        // IDENTITÉ DE LA SOCIÉTÉ
        // ============================================

        [Required, StringLength(150)]
        [Display(Name = "Raison sociale")]
        public string RaisonSociale { get; set; } = string.Empty;

        [StringLength(50)]
        [Display(Name = "Matricule fiscale")]
        public string? MatriculeFiscale { get; set; }

        [StringLength(50)]
        [Display(Name = "Registre de commerce")]
        public string? RegistreCommerce { get; set; }

        [StringLength(250)]
        [Display(Name = "Adresse")]
        public string? Adresse { get; set; }

        [StringLength(20)]
        [Display(Name = "Téléphone")]
        public string? Telephone { get; set; }

        [EmailAddress, StringLength(100)]
        [Display(Name = "Email")]
        public string? Email { get; set; }

        [StringLength(250)]
        [Display(Name = "Logo (chemin)")]
        public string? LogoPath { get; set; }

        /// <summary>S19 : image du logo gardée en base (un fichier du conteneur serait perdu au redéploiement). Jamais saisie par formulaire.</summary>
        [Microsoft.AspNetCore.Mvc.ModelBinding.BindNever]
        public byte[]? LogoContenu { get; set; }

        /// <summary>S19 : type de l'image du logo (image/png ou image/jpeg), déduit de son contenu.</summary>
        [StringLength(50)]
        [Microsoft.AspNetCore.Mvc.ModelBinding.BindNever]
        public string? LogoTypeMime { get; set; }

        /// <summary>Vrai s'il y a un logo, en base (S19) ou, pour une ancienne installation, sous forme de fichier.</summary>
        public bool AUnLogo() => LogoContenu is { Length: > 0 } || !string.IsNullOrEmpty(LogoPath);

        // ============================================
        // PARAMÈTRES FISCAUX TUNISIE
        // ============================================

        [Display(Name = "Taux TVA par défaut (%)")]
        public decimal TauxTVADefaut { get; set; } = 19;

        [Display(Name = "Appliquer Fodec par défaut")]
        public bool FodecDefaut { get; set; } = false;

        /// <summary>
        /// Vrai : la TVA est calculée aussi sur le FODEC. Faux (défaut, comportement antérieur) : la TVA ne porte que sur le HT net.
        /// Règle fiscale à valider avec le comptable : ne rien supposer.
        /// </summary>
        [Display(Name = "La base de TVA inclut le FODEC")]
        public bool BaseTvaInclutFodec { get; set; } = false;

        [Display(Name = "Taux Fodec (%)")]
        public decimal TauxFodec { get; set; } = 1m;

        [Display(Name = "Taux retenue à la source (%)")]
        public decimal TauxRetenueSource { get; set; } = 1m;

        [Display(Name = "Timbre fiscal (DT)")]
        public decimal TimbreFiscal { get; set; } = 1.000m;

        [Display(Name = "Appliquer la retenue à la source")]
        public bool RetenueActive { get; set; } = false;

        /// <summary>Alerte : cumul des règlements en espèces d'une facture au-dessus de ce seuil (DT). 0 = alerte désactivée. Règle à confirmer par le comptable.</summary>
        [Column(TypeName = "decimal(18,3)")]
        [Range(0, 100000000, ErrorMessage = "Le seuil doit être positif ou nul.")]
        [Display(Name = "Seuil d'alerte espèces (DT, 0 = aucune alerte)")]
        public decimal SeuilAlerteEspeces { get; set; } = 5000.000m;

        // ============================================
        // S34 : TARIFS ET REMISES (chaque grossiste règle sa façon de travailler)
        // ============================================

        /// <summary>La « remise par défaut » de la fiche client est proposée automatiquement sur ses devis, commandes et factures directes.</summary>
        [Display(Name = "Appliquer automatiquement la remise du client")]
        public bool RemiseClientAutomatique { get; set; } = true;

        [Display(Name = "Utiliser des grilles tarifaires par type de client")]
        public bool GrillesTarifairesActives { get; set; }

        [Display(Name = "Utiliser des prix dégressifs selon la quantité")]
        public bool PrixDegressifsActifs { get; set; }

        /// <summary>S52 : appliquer les promotions datées en cours sur les prix proposés.</summary>
        public bool PromotionsActives { get; set; } = true;

        /// <summary>Remise la plus forte qu'un utilisateur non administrateur peut saisir (sur une ligne, une commande ou une fiche client).</summary>
        [Column(TypeName = "decimal(5,2)")]
        [Range(0, 100, ErrorMessage = "La remise maximale doit être comprise entre 0 et 100 %.")]
        [Display(Name = "Remise maximale pour les vendeurs (%)")]
        public decimal RemiseMaximaleVendeur { get; set; } = 100m;

        // ============================================
        // S35 : CRÉDIT CLIENT
        // ============================================

        /// <summary>Que faire quand une commande fait dépasser le plafond de crédit du client (plafond 0 = pas de plafond).</summary>
        [Display(Name = "Contrôle du plafond de crédit")]
        public Enums.ControlePlafond ControlePlafondCredit { get; set; } = Enums.ControlePlafond.Alerte;

        /// <summary>Les chèques et traites reçus mais pas encore encaissés comptent dans l'encours (prudence : ils peuvent revenir impayés).</summary>
        [Display(Name = "Compter les chèques et traites non encaissés dans l'encours")]
        public bool EncoursInclutEffets { get; set; } = true;

        /// <summary>Le reste à livrer des commandes en cours (ni livrées ni annulées) compte dans l'encours :
        /// sinon plusieurs commandes saisies juste sous le plafond passeraient toutes.</summary>
        [Display(Name = "Compter les commandes en cours (reste à livrer) dans l'encours")]
        public bool EncoursInclutCommandes { get; set; } = true;

        // ============================================
        // S37 : DÉPÔTS ET CONDITIONNEMENTS
        // ============================================

        /// <summary>Plusieurs dépôts : choix du dépôt sur les réceptions, livraisons, mouvements et inventaires ; transferts.</summary>
        [Display(Name = "Gérer plusieurs dépôts")]
        public bool MultiDepotsActif { get; set; }

        /// <summary>Saisie des quantités en cartons (pour les articles qui ont un nombre de pièces par carton).</summary>
        [Display(Name = "Saisir les quantités en cartons")]
        public bool VenteAuCartonActive { get; set; }

        /// <summary>S38 : tournées de livraison, livreurs et suivi des livraisons.</summary>
        [Display(Name = "Organiser les livraisons en tournées")]
        public bool TourneesActives { get; set; }

        /// <summary>S45 : le livreur ne peut noter « livré » qu'avec la signature du client.</summary>
        [Display(Name = "Signature du client obligatoire à la livraison")]
        public bool SignatureLivraisonObligatoire { get; set; }

        /// <summary>S45 : le livreur ne peut noter « livré » qu'avec une photo de la marchandise déposée.</summary>
        [Display(Name = "Photo obligatoire à la livraison")]
        public bool PhotoLivraisonObligatoire { get; set; }

        /// <summary>S46 : à la validation d'un retour client, l'avoir créé est validé aussitôt (sinon il reste en brouillon).</summary>
        [Display(Name = "Valider l'avoir dès la validation d'un retour")]
        public bool RetourAvoirAutoValide { get; set; } = true;

        // ===== S51 : réapprovisionnement selon les ventes =====
        /// <summary>Propose aussi les articles qui vont manquer d'après leurs ventes récentes et le délai du fournisseur (en plus du stock minimum).</summary>
        [Display(Name = "Tenir compte des ventes récentes")]
        public bool ReapproSelonVentes { get; set; } = true;

        [Display(Name = "Ventes observées sur (jours)")]
        [Range(7, 365, ErrorMessage = "Entre 7 et 365 jours.")]
        public int ReapproJoursHistorique { get; set; } = 60;

        [Display(Name = "Stock voulu après réception (jours de ventes)")]
        [Range(1, 365, ErrorMessage = "Entre 1 et 365 jours.")]
        public int ReapproJoursCouverture { get; set; } = 30;

        [Display(Name = "Marge de sécurité (jours)")]
        [Range(0, 90, ErrorMessage = "Entre 0 et 90 jours.")]
        public int ReapproJoursSecurite { get; set; } = 7;

        [Display(Name = "Arrondir au carton complet")]
        public bool ReapproArrondiCarton { get; set; } = true;

        // ===== S55 : « À faire aujourd'hui » et alerte du matin =====
        [Display(Name = "Chèques et traites à remettre (jours avant l'échéance)")]
        [Range(0, 30, ErrorMessage = "Entre 0 et 30 jours.")]
        public int TacheJoursRemise { get; set; } = 2;

        [Display(Name = "Devis qui expirent dans (jours)")]
        [Range(0, 60, ErrorMessage = "Entre 0 et 60 jours.")]
        public int TacheJoursDevis { get; set; } = 3;

        [Display(Name = "Factures fournisseurs à payer dans (jours)")]
        [Range(0, 60, ErrorMessage = "Entre 0 et 60 jours.")]
        public int TacheJoursPaiementFournisseur { get; set; } = 7;

        [Display(Name = "Relance urgente au-delà de (jours de retard)")]
        [Range(1, 365, ErrorMessage = "Entre 1 et 365 jours.")]
        public int TacheJoursRelanceUrgente { get; set; } = 30;

        /// <summary>Envoi de l'alerte du matin aux utilisateurs qui l'ont demandée (il faut aussi un serveur d'e-mails configuré).</summary>
        [Display(Name = "Envoyer l'alerte du matin par e-mail")]
        public bool AlerteMatinActive { get; set; } = true;

        [Display(Name = "Heure d'envoi (heure de Tunis)")]
        [Range(0, 23, ErrorMessage = "Entre 0 et 23 h.")]
        public int AlerteMatinHeure { get; set; } = 7;

        [Display(Name = "Envoyer aussi le dimanche")]
        public bool AlerteMatinDimanche { get; set; }

        // ============================================
        // S39 : PILOTAGE
        // ============================================

        /// <summary>Vrai : la commission porte sur ce qui est encaissé ; faux : sur ce qui est facturé.</summary>
        [Display(Name = "Commission calculée sur l'encaissé (sinon sur le facturé)")]
        public bool CommissionSurEncaisse { get; set; }

        /// <summary>Un article en stock sans aucune vente depuis ce nombre de jours est « dormant ».</summary>
        [Range(7, 3650)]
        [Display(Name = "Produit dormant après (jours sans vente)")]
        public int JoursProduitDormant { get; set; } = 90;

        /// <summary>S63 : un client actif sans visite de son commercial depuis ce nombre de jours est signalé « à visiter ».</summary>
        [Range(7, 365)]
        [Display(Name = "Client à visiter après (jours sans visite)")]
        public int JoursSansVisite { get; set; } = 30;

        /// <summary>S64 : client passager utilisé par défaut au comptoir (« Client comptoir », créé à la première vente).</summary>
        public int? ClientComptoirId { get; set; }

        /// <summary>S43 : libellés des factures, avoirs et devis en français ET en arabe, pour tous les clients
        /// (sans ce réglage : seulement pour les clients dont la langue est l'arabe).</summary>
        [Display(Name = "Documents bilingues (français et arabe) pour tous les clients")]
        public bool DocumentsBilingues { get; set; }

        /// <summary>S42 : boutons « WhatsApp » (factures, avoirs, devis, relances, commandes).</summary>
        [Display(Name = "Proposer l'envoi par WhatsApp")]
        public bool WhatsAppActif { get; set; } = true;

        /// <summary>S42 : le message contient un lien qui ouvre le PDF du document, sans connexion, pendant une durée limitée.</summary>
        [Display(Name = "Joindre un lien vers le PDF")]
        public bool WhatsAppLienDocument { get; set; } = true;

        [Display(Name = "Durée de validité du lien (jours)")]
        [Range(1, 365, ErrorMessage = "Entre 1 et 365 jours.")]
        public int WhatsAppDureeLienJours { get; set; } = 30;

        /// <summary>S42 : indicatif ajouté aux numéros locaux (8 chiffres en Tunisie).</summary>
        [Display(Name = "Indicatif téléphonique du pays")]
        [RegularExpression(@"^\d{1,4}$", ErrorMessage = "Chiffres seulement, sans + (ex. : 216).")]
        [StringLength(4)]
        public string IndicatifPays { get; set; } = "216";

        /// <summary>S40 : portail des clients revendeurs (compte, factures, commandes en ligne).</summary>
        [Display(Name = "Ouvrir le portail aux clients")]
        public bool PortailClientsActif { get; set; }

        // ============================================
        // S36 : ACHATS
        // ============================================

        /// <summary>À chaque réception validée, le prix d'achat de la fiche article prend le coût de revient reçu
        /// (le coût moyen pondéré est calculé dans tous les cas).</summary>
        [Display(Name = "Mettre à jour le prix d'achat des articles à chaque réception")]
        public bool PrixAchatSuitDerniereReception { get; set; }

        /// <summary>S70 : clé proposée pour une nouvelle charge d'un dossier d'importation (modifiable charge par charge).</summary>
        [Display(Name = "Répartition proposée pour une nouvelle charge d'importation")]
        public CleRepartition CleRepartitionImport { get; set; } = CleRepartition.Valeur;

        /// <summary>Mentions obligatoires sur une facture : raison sociale, matricule fiscal et adresse (S18c).
        /// Contrôle applicatif seulement : les colonnes restent facultatives en base (aucune migration).</summary>
        // ===== S56 : assistant de démarrage =====
        /// <summary>L'administrateur a confirmé que les taux de TVA proposés lui conviennent (étape de l'assistant).</summary>
        public bool DemarrageTvaVerifiee { get; set; }
        /// <summary>L'administrateur a masqué l'assistant de démarrage sur l'accueil.</summary>
        public bool DemarrageMasque { get; set; }

        public bool EstCompletPourFacturer() =>
            !string.IsNullOrWhiteSpace(RaisonSociale)
            && !string.IsNullOrWhiteSpace(MatriculeFiscale)
            && !string.IsNullOrWhiteSpace(Adresse);
    }
}