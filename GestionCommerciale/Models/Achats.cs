using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using GestionCommerciale.Models.Enums;

namespace GestionCommerciale.Models
{
    public enum StatutFactureAchat { Enregistree = 1, Annulee = 2 }

    /// <summary>
    /// S36 : facture reçue d'un fournisseur. Elle regroupe un ou plusieurs bons de réception validés du même fournisseur
    /// (qui passent alors au statut « Liquidé ») ; ses montants sont la somme de ces bons, plus le timbre fiscal.
    /// Le montant indiqué sur la facture papier est saisi à part pour faire apparaître un écart éventuel.
    /// </summary>
    public class FactureAchat
    {
        public int Id { get; set; }

        /// <summary>Numéro interne FF-AAAA-NNNNN.</summary>
        [StringLength(20)]
        public string Numero { get; set; } = string.Empty;

        /// <summary>Numéro de la facture chez le fournisseur.</summary>
        [Required, StringLength(50)]
        public string ReferenceFournisseur { get; set; } = string.Empty;

        public int FournisseurId { get; set; }
        public Fournisseur Fournisseur { get; set; } = null!;

        public DateTime DateFacture { get; set; } = DateTime.Today;
        public DateTime DateEcheance { get; set; } = DateTime.Today;

        [Column(TypeName = "decimal(18,3)")] public decimal MontantHT { get; set; }
        [Column(TypeName = "decimal(18,3)")] public decimal MontantTVA { get; set; }
        [Column(TypeName = "decimal(18,3)")] public decimal TimbreFiscal { get; set; }
        [Column(TypeName = "decimal(18,3)")] public decimal MontantTTC { get; set; }
        [Column(TypeName = "decimal(18,3)")] public decimal MontantRetenueSource { get; set; }
        /// <summary>Ce que la société doit verser : TTC − retenue à la source.</summary>
        [Column(TypeName = "decimal(18,3)")] public decimal NetAPayer { get; set; }
        /// <summary>Total TTC imprimé sur la facture du fournisseur (contrôle).</summary>
        [Column(TypeName = "decimal(18,3)")] public decimal? MontantTtcFournisseur { get; set; }
        [Column(TypeName = "decimal(18,3)")] public decimal MontantPaye { get; set; }

        public StatutFactureAchat Statut { get; set; } = StatutFactureAchat.Enregistree;
        [StringLength(250)] public string? MotifAnnulation { get; set; }
        [StringLength(1000)] public string? Commentaire { get; set; }
        public DateTime DateCreation { get; set; } = DateTime.Now;

        [Timestamp] public uint RowVersion { get; set; }

        public ICollection<BonReception> BonsReception { get; set; } = new List<BonReception>();
        public ICollection<PaiementFournisseur> Paiements { get; set; } = new List<PaiementFournisseur>();

        public decimal ResteAPayer => Statut == StatutFactureAchat.Annulee ? 0 : Math.Max(0, NetAPayer - MontantPaye);
        public decimal? Ecart => MontantTtcFournisseur is { } f ? f - MontantTTC : null;
    }

    /// <summary>S36 : paiement d'une facture fournisseur (espèces, chèque émis, virement, traite acceptée…).</summary>
    public class PaiementFournisseur
    {
        public int Id { get; set; }
        public int FactureAchatId { get; set; }
        public FactureAchat FactureAchat { get; set; } = null!;

        public DateTime DatePaiement { get; set; } = DateTime.Today;
        [Column(TypeName = "decimal(18,3)")] public decimal Montant { get; set; }
        public ModeReglement Mode { get; set; } = ModeReglement.Virement;
        [StringLength(50)] public string? Reference { get; set; }
        [StringLength(100)] public string? Banque { get; set; }
        /// <summary>Chèque émis ou traite : date à laquelle la banque débitera.</summary>
        public DateTime? DateEcheance { get; set; }
        [StringLength(250)] public string? Note { get; set; }

        public bool Annule { get; set; }
        [StringLength(250)] public string? MotifAnnulation { get; set; }
        public DateTime? DateAnnulation { get; set; }
        public DateTime DateCreation { get; set; } = DateTime.Now;
    }
}
