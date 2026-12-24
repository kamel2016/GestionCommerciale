using GestionCommerciale.Enums;
using GestionCommerciale.Models.Enums;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace GestionCommerciale.Models
{
    public class Facture
    {
        public int Id { get; set; }
        public string? Numero { get; set; }              // null tant que brouillon
        public DateTime Date { get; set; } = DateTime.Today;
        public DateTime? DateEcheance { get; set; }
        public int? ClientId { get; set; }
        public Client Client { get; set; } = null!;
        public int? BonLivraisonId { get; set; }

        /// <summary>S39 : commercial du client au moment de la validation (vide si aucun).</summary>
        public int? CommercialId { get; set; }
        public Commercial? Commercial { get; set; }
        public StatutFacture Statut { get; set; }

        /// <summary>
        /// Règle de calcul des montants. 1 = factures créées avant S10 (prix de l'article du jour, arrondi ToEven, colonnes à 2 décimales) :
        /// leurs montants ne sont JAMAIS recalculés. 2 = règle actuelle (lignes copiées du BL et de la commande liée, CalculTotaux).
        /// Une facture neuve est toujours de règle 2 ; les lignes existantes en base reçoivent 1 par la migration.
        /// </summary>
        public int RegleCalcul { get; set; } = 2;

        public decimal RemiseGlobalePourcent { get; set; }
        public decimal TotalHt { get; set; }
        public decimal MontantFodec { get; set; }
        public decimal TotalTva { get; set; }
        public decimal TimbreFiscal { get; set; }
        public decimal TotalTtc { get; set; }
        public bool RetenueSourceApplicable { get; set; }
        public decimal MontantRetenueSource { get; set; }
        public decimal NetAPayer { get; set; }

        /// <summary>S64 : vente au comptoir (facture directe validée et encaissée en une fois).</summary>
        public bool VenteComptoir { get; set; }
        /// <summary>S64 : espèces remises par le client au comptoir (pour la monnaie rendue imprimée sur le ticket).</summary>
        [System.ComponentModel.DataAnnotations.Schema.Column(TypeName = "decimal(18,3)")]
        public decimal? EspecesRecues { get; set; }

        public List<LigneFacture> Lignes { get; set; } = new();

        /// <summary>Bons de livraison facturés (un seul pour une facture classique, plusieurs pour une facture mensuelle, aucun pour une facture directe).</summary>
        public ICollection<FactureBonLivraison> BonsLivraison { get; set; } = new List<FactureBonLivraison>();
        [Timestamp] public uint RowVersion { get; set; }

        [Column(TypeName = "decimal(5,2)")]
        [Display(Name = "Taux RS (%)")]
        [Range(0, 100)]
        public decimal TauxRetenueSource { get; set; }

        /// <summary>Encaissement attendu : le net à payer déjà diminué de la retenue prévue (ne la déduit PAS une seconde fois).</summary>
        [NotMapped]
        public decimal NetAEncaisser => NetAPayer;

        public ICollection<Reglement> Reglements { get; set; } = new List<Reglement>();

        public ICollection<Avoir> Avoirs { get; set; } = new List<Avoir>();

        /// <summary>Somme des TTC des avoirs VALIDÉS de cette facture. La facture elle-même n'est jamais modifiée : l'avoir vient en déduction du reste dû.</summary>
        [Column(TypeName = "decimal(18,3)")]
        public decimal TotalAvoirs { get; set; }

        /// <summary>Taux de FODEC et base de TVA utilisés au calcul des totaux (null pour les factures calculées avant S12) : servent au récapitulatif TVA.</summary>
        [Column(TypeName = "decimal(5,2)")]
        public decimal? TauxFodec { get; set; }
        public bool? BaseTvaInclutFodec { get; set; }

        [Column(TypeName = "decimal(18,3)")]
        public decimal MontantRegle { get; set; }

        /// <summary>
        /// Retenue à la source effectivement reçue (somme des retenues saisies sur les règlements, montants des certificats). Distincte de
        /// <see cref="MontantRetenueSource"/>, qui est la retenue PRÉVUE calculée à la facture (indicative).
        /// </summary>
        [Column(TypeName = "decimal(18,3)")]
        public decimal RetenueRecue { get; set; }

        /// <summary>
        /// Reste dû = total TTC moins l'encaissé moins la retenue REÇUE. La retenue n'est jamais déduite du total de la facture : elle ne
        /// compte que lorsqu'elle est saisie sur un règlement (décision du 2026-12-06 ; avant, elle était déduite deux fois).
        /// </summary>
        [NotMapped]
        public decimal ResteAPayer => Math.Max(0, TotalTtc - TotalAvoirs - MontantRegle - RetenueRecue);

        public StatutPaiement StatutPaiement { get; set; } = StatutPaiement.Impayee;
    }
}