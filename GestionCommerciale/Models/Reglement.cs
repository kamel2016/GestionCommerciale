using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using GestionCommerciale.Models.Enums;

namespace GestionCommerciale.Models
{
    public class Reglement
    {
        public int Id { get; set; }

        public int FactureId { get; set; }
        public Facture Facture { get; set; } = null!;

        [Required]
        [DataType(DataType.Date)]
        public DateTime DateReglement { get; set; } = DateTime.Today;

        /// <summary>Montant ENCAISSÉ (espèces, chèque, virement...). Peut être 0 si le règlement ne porte que sur une retenue à la source.</summary>
        [Column(TypeName = "decimal(18,3)")]
        [Range(0, double.MaxValue, ErrorMessage = "Le montant ne peut pas être négatif.")]
        public decimal Montant { get; set; }

        /// <summary>Retenue à la source opérée par le client sur ce règlement : montant indiqué sur son certificat (saisi, jamais imposé).</summary>
        [Column(TypeName = "decimal(18,3)")]
        [Range(0, double.MaxValue, ErrorMessage = "La retenue ne peut pas être négative.")]
        [Display(Name = "Retenue à la source (DT)")]
        public decimal MontantRetenueSource { get; set; }

        [StringLength(50)]
        [Display(Name = "Référence du certificat de retenue")]
        public string? ReferenceCertificat { get; set; }

        public ModeReglement Mode { get; set; } = ModeReglement.Especes;

        [StringLength(50)]
        public string? Reference { get; set; }   // n° chèque, n° virement...

        [StringLength(100)]
        public string? Banque { get; set; }

        [StringLength(250)]
        public string? Note { get; set; }

        /// <summary>Vrai si l'utilisateur a confirmé l'enregistrement malgré le dépassement du seuil d'alerte espèces (trace conservée).</summary>
        public bool DepassementEspecesConfirme { get; set; }

        /// <summary>Un règlement annulé n'est jamais effacé : il reste visible mais ne compte plus dans les totaux de la facture.</summary>
        public bool Annule { get; set; }

        [StringLength(250)]
        public string? MotifAnnulation { get; set; }

        public DateTime? DateAnnulation { get; set; }

        /// <summary>Chèque ou traite refusé par la banque : le règlement est annulé ET marqué impayé (distinct d'une erreur de saisie).</summary>
        public bool Impaye { get; set; }

        // ===== S35 : portefeuille des chèques et traites =====

        /// <summary>Date à laquelle l'effet peut être présenté à la banque (chèque daté ou échéance de la traite).</summary>
        [DataType(DataType.Date)]
        [Display(Name = "Échéance")]
        public DateTime? DateEcheance { get; set; }

        public EtatEffet? Etat { get; set; }

        [DataType(DataType.Date)]
        public DateTime? DateRemise { get; set; }

        /// <summary>Numéro du bordereau de remise en banque (REM-AAAA-NNNNN).</summary>
        [StringLength(20)]
        public string? NumeroRemise { get; set; }

        /// <summary>Banque de la société où l'effet a été déposé.</summary>
        [StringLength(100)]
        public string? BanqueRemise { get; set; }

        [DataType(DataType.Date)]
        public DateTime? DateEncaissement { get; set; }

        public DateTime DateCreation { get; set; } = DateTime.Now;
    }
}