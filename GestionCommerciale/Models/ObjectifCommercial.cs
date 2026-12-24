using System.ComponentModel.DataAnnotations.Schema;

namespace GestionCommerciale.Models
{
    /// <summary>S54 : objectif de chiffre d'affaires HT d'un commercial pour un mois.</summary>
    public class ObjectifCommercial
    {
        public int Id { get; set; }
        public int CommercialId { get; set; }
        public Commercial? Commercial { get; set; }
        public int Annee { get; set; }
        public int Mois { get; set; }

        [Column(TypeName = "decimal(18,3)")]
        public decimal MontantHt { get; set; }
    }
}
