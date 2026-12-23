using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace GestionCommerciale.Models
{
    /// <summary>S34 : grille tarifaire (ex. « Revendeurs », « Demi-gros »). Un client peut y être rattaché.
    /// Prix d'un article pour ce client : le prix propre à la grille s'il existe, sinon le prix de vente diminué de la remise de la grille.</summary>
    public class GrilleTarifaire
    {
        public int Id { get; set; }

        [Required(ErrorMessage = "Le nom est obligatoire.")]
        [StringLength(60)]
        [Display(Name = "Nom de la grille")]
        public string Nom { get; set; } = string.Empty;

        [Column(TypeName = "decimal(5,2)")]
        [Range(0, 100, ErrorMessage = "La remise doit être comprise entre 0 et 100 %.")]
        [Display(Name = "Remise sur le prix de vente (%)")]
        public decimal RemisePourcent { get; set; }

        [Display(Name = "Active")]
        public bool EstActive { get; set; } = true;

        public List<PrixGrille> Prix { get; set; } = new();
        public List<Client> Clients { get; set; } = new();
    }

    /// <summary>S34 : prix HT d'un article dans une grille (remplace la remise de la grille pour cet article).</summary>
    public class PrixGrille
    {
        public int Id { get; set; }
        public int GrilleTarifaireId { get; set; }
        public GrilleTarifaire? GrilleTarifaire { get; set; }
        public int ArticleId { get; set; }
        public Article? Article { get; set; }

        [Column(TypeName = "decimal(18,3)")]
        public decimal PrixHT { get; set; }
    }

    /// <summary>S34 : prix dégressif d'un article : à partir de <see cref="QuantiteMin"/> pièces, le prix HT devient <see cref="PrixHT"/>.</summary>
    public class PrixDegressif
    {
        public int Id { get; set; }
        public int ArticleId { get; set; }
        public Article? Article { get; set; }
        public int QuantiteMin { get; set; }

        [Column(TypeName = "decimal(18,3)")]
        public decimal PrixHT { get; set; }
    }
}
