using System.ComponentModel.DataAnnotations.Schema;

namespace GestionCommerciale.Models
{
    public class LigneBonReception
    {
        public int Id { get; set; }

        public int BonReceptionId { get; set; }
        public virtual BonReception BonReception { get; set; } = null!;

        /// <summary>S20 : ligne de la commande fournisseur reçue (prix et TVA en viennent ; la quantité reçue y est cumulée).</summary>
        public int? LigneCommandeFournisseurId { get; set; }
        public virtual LigneCommandeFournisseur? LigneCommandeFournisseur { get; set; }

        public int ArticleId { get; set; }
        public virtual Article Article { get; set; } = null!;

        public int Quantite { get; set; }

        [Column(TypeName = "decimal(18,3)")]
        public decimal PrixUnitaireHT { get; set; }

        [Column(TypeName = "decimal(5,2)")]
        public decimal TauxTVA { get; set; }

        /// <summary>S36 : coût de revient unitaire HT (prix + part des frais d'approche), calculé à la validation.</summary>
        [System.ComponentModel.DataAnnotations.Schema.Column(TypeName = "decimal(18,3)")]
        public decimal? CoutRevientUnitaire { get; set; }

        /// <summary>S70 : dossier d'importation clôturé dont le coût de revient a été repris à la validation (null : prix + frais d'approche du bon).</summary>
        public int? DossierImportId { get; set; }
    }
}