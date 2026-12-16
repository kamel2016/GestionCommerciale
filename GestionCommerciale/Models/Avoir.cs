using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using GestionCommerciale.Enums;

namespace GestionCommerciale.Models
{
    /// <summary>
    /// Avoir : corrige une facture VALIDÉE sans la modifier. Prix, remise, TVA et FODEC des lignes sont ceux de la facture d'origine.
    /// Aucun timbre (le timbre de la facture d'origine n'est jamais extourné). Numéro « AV » attribué à la validation seulement.
    /// </summary>
    public class Avoir
    {
        public int Id { get; set; }

        [StringLength(30)]
        public string? Numero { get; set; }               // null tant que brouillon

        public DateTime Date { get; set; } = DateTime.Today;

        public int FactureId { get; set; }
        public Facture Facture { get; set; } = null!;

        public int? ClientId { get; set; }
        public Client? Client { get; set; }

        public StatutAvoir Statut { get; set; } = StatutAvoir.Brouillon;

        [Required, StringLength(250)]
        public string Motif { get; set; } = "";

        /// <summary>Remise globale de la facture d'origine, appliquée à l'avoir (même calcul que la facture).</summary>
        [Column(TypeName = "decimal(5,2)")]
        public decimal RemiseGlobalePourcent { get; set; }

        /// <summary>Taux de FODEC et base de TVA utilisés au calcul, figés sur l'avoir.</summary>
        [Column(TypeName = "decimal(5,2)")]
        public decimal TauxFodec { get; set; }
        public bool BaseTvaInclutFodec { get; set; }

        [Column(TypeName = "decimal(18,3)")] public decimal TotalHt { get; set; }
        [Column(TypeName = "decimal(18,3)")] public decimal MontantFodec { get; set; }
        [Column(TypeName = "decimal(18,3)")] public decimal TotalTva { get; set; }
        [Column(TypeName = "decimal(18,3)")] public decimal TotalTtc { get; set; }

        public List<LigneAvoir> Lignes { get; set; } = new();

        [Timestamp] public byte[]? RowVersion { get; set; }
    }

    public class LigneAvoir
    {
        public int Id { get; set; }
        public int AvoirId { get; set; }
        public Avoir Avoir { get; set; } = null!;

        public int LigneFactureId { get; set; }
        public LigneFacture LigneFacture { get; set; } = null!;

        public int ArticleId { get; set; }
        public Article Article { get; set; } = null!;

        [StringLength(250)] public string Designation { get; set; } = "";

        [Column(TypeName = "decimal(18,3)")] public decimal Quantite { get; set; }
        [Column(TypeName = "decimal(18,3)")] public decimal PrixUnitaireHt { get; set; }
        [Column(TypeName = "decimal(5,2)")] public decimal RemisePourcent { get; set; }
        [Column(TypeName = "decimal(5,2)")] public decimal TauxTva { get; set; }
        public bool SoumiseFodec { get; set; }
        [Column(TypeName = "decimal(18,3)")] public decimal TotalHt { get; set; }

        /// <summary>Vrai : les articles reviennent en stock à la validation de l'avoir (retour de marchandise).</summary>
        public bool RetourStock { get; set; }
    }
}
