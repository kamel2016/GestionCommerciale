using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace GestionCommerciale.Models
{
    /// <summary>S53 : palier de ristourne de fin d'année : dès <see cref="Seuil"/> DT HT de chiffre d'affaires annuel, <see cref="Pourcent"/> % de ristourne.</summary>
    public class PalierRistourne
    {
        public int Id { get; set; }

        [Column(TypeName = "decimal(18,3)")]
        public decimal Seuil { get; set; }

        [Column(TypeName = "decimal(5,2)")]
        public decimal Pourcent { get; set; }
    }

    public enum VersementRistourne
    {
        [Display(Name = "Avoir")] Avoir = 1,
        [Display(Name = "Chèque")] Cheque = 2,
        [Display(Name = "Virement")] Virement = 3,
        [Display(Name = "Déduite d'une prochaine facture")] DeduiteFacture = 4,
        [Display(Name = "Autre")] Autre = 9
    }

    /// <summary>
    /// S53 : ristourne accordée à un client pour une année. Trace seulement ce qui a été décidé et comment elle est versée :
    /// aucune écriture (avoir, règlement) n'est créée ici tant que la façon de la comptabiliser n'est pas confirmée.
    /// </summary>
    public class RistourneAccordee
    {
        public int Id { get; set; }
        public int ClientId { get; set; }
        public Client? Client { get; set; }
        public int Annee { get; set; }

        [Column(TypeName = "decimal(18,3)")]
        public decimal ChiffreAffairesHt { get; set; }

        [Column(TypeName = "decimal(5,2)")]
        public decimal Pourcent { get; set; }

        [Column(TypeName = "decimal(18,3)")]
        public decimal MontantHt { get; set; }

        public VersementRistourne Versement { get; set; } = VersementRistourne.Avoir;

        [StringLength(200)]
        public string? Note { get; set; }

        public DateTime DateAccord { get; set; } = DateTime.Today;

        [StringLength(256)]
        public string? AccordeePar { get; set; }
    }
}
