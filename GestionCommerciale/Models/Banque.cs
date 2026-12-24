using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace GestionCommerciale.Models
{
    /// <summary>S62 : état d'une ligne du relevé bancaire.</summary>
    public enum StatutLigneBanque
    {
        [Display(Name = "À rapprocher")] ARapprocher = 0,
        [Display(Name = "Rapprochée")] Rapprochee = 1,
        [Display(Name = "Sans pièce")] Ignoree = 2
    }

    /// <summary>
    /// S62 : une opération lue dans le relevé de la banque (crédit = montant positif, débit = négatif).
    /// Rapprochée avec un règlement client (virement, carte, espèces versées), une remise de chèques/traites,
    /// un effet encaissé seul, ou un paiement fournisseur. Jamais supprimée une fois importée.
    /// </summary>
    public class LigneBanque
    {
        public int Id { get; set; }
        [StringLength(60)] public string Compte { get; set; } = "";
        [DataType(DataType.Date)] public DateTime Date { get; set; }
        [StringLength(250)] public string Libelle { get; set; } = "";
        [StringLength(60)] public string? Reference { get; set; }
        [Column(TypeName = "decimal(18,3)")] public decimal Montant { get; set; }

        /// <summary>Empreinte (compte, date, montant, libellé, rang) : réimporter le même relevé n'ajoute rien.</summary>
        [StringLength(64)] public string Empreinte { get; set; } = "";
        [StringLength(40)] public string Lot { get; set; } = "";
        public DateTime DateImport { get; set; } = DateTime.Now;

        public StatutLigneBanque Statut { get; set; }
        /// <summary>Pièce rapprochée : un seul de ces liens est renseigné (ou aucun si « sans pièce »).</summary>
        public int? ReglementId { get; set; }
        public Reglement? Reglement { get; set; }
        [StringLength(20)] public string? NumeroRemise { get; set; }
        public int? PaiementFournisseurId { get; set; }
        public PaiementFournisseur? PaiementFournisseur { get; set; }
        [StringLength(250)] public string? Commentaire { get; set; }
        public bool Automatique { get; set; }
        [StringLength(256)] public string? RapprochePar { get; set; }
        public DateTime? DateRapprochement { get; set; }
    }
}
