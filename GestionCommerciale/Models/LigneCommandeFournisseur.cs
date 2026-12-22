using System.ComponentModel.DataAnnotations.Schema;
using System.ComponentModel.DataAnnotations;

namespace GestionCommerciale.Models
{
    public class LigneCommandeFournisseur
    {
        public int Id { get; set; }

        [Required]
        public int CommandeFournisseurId { get; set; }

        [Required]
        [Display(Name = "Article")]
        public int ArticleId { get; set; }

        [Required]
        [Range(1, int.MaxValue, ErrorMessage = "La quantité doit être supérieure à 0")]
        [Display(Name = "Quantité")]
        public int Quantite { get; set; }

        [Required]
        [Column(TypeName = "decimal(18,3)")]
        [Display(Name = "Prix unitaire")]
        [DisplayFormat(DataFormatString = "{0:N3}", ApplyFormatInEditMode = false)]
        public decimal PrixUnitaire { get; set; }

        [Column(TypeName = "decimal(18,3)")]
        [Display(Name = "Montant ligne")]
        [DisplayFormat(DataFormatString = "{0:N3}", ApplyFormatInEditMode = false)]
        public decimal MontantLigne { get; set; }

        /// <summary>S20 : taux de TVA de l'article au moment de la commande (figé), en % (19, 13, 7, 0…).</summary>
        [Column(TypeName = "decimal(5,2)")]
        [Display(Name = "TVA %")]
        public decimal TauxTVA { get; set; }

        /// <summary>S20 : quantité déjà entrée en stock par des bons de réception VALIDÉS (mise à jour à la validation et à l'annulation).</summary>
        [Display(Name = "Quantité reçue")]
        public int QuantiteRecue { get; set; }

        /// <summary>Quantité qui reste à recevoir.</summary>
        [NotMapped]
        public int QuantiteRestante => Math.Max(0, Quantite - QuantiteRecue);

        // Navigation properties
        public virtual CommandeFournisseur CommandeFournisseur { get; set; } = null!;
        public virtual Article Article { get; set; } = null!;
    }
}