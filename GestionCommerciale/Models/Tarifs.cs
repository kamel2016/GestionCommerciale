using System.ComponentModel.DataAnnotations;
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
    /// <summary>
    /// S47 : remise par quantité en pourcentage, pour une catégorie d'articles (ou tous les articles si <see cref="CategoryId"/> est nul).
    /// Le seuil se compte en pièces, ou en cartons (articles qui ont un nombre de pièces par carton). Évite de saisir un prix dégressif
    /// article par article ; un article qui a ses propres prix dégressifs garde ceux-là.
    /// </summary>
    public class RemiseQuantite
    {
        public int Id { get; set; }
        public int? CategoryId { get; set; }
        public Category? Category { get; set; }
        public int Seuil { get; set; }
        public bool EnCartons { get; set; }

        [Column(TypeName = "decimal(5,2)")]
        public decimal RemisePourcent { get; set; }
    }

    /// <summary>
    /// S52 : promotion datée, valable du <see cref="DateDebut"/> au <see cref="DateFin"/> inclus. Elle vise un article, une catégorie,
    /// ou tous les articles (les deux nuls). Remise en pourcentage sur le prix de vente, ou prix fixe (article seulement).
    /// </summary>
    public class Promotion
    {
        public int Id { get; set; }

        [Required(ErrorMessage = "Le nom de la promotion est obligatoire.")]
        [StringLength(100)]
        public string Nom { get; set; } = string.Empty;

        public DateTime DateDebut { get; set; } = DateTime.Today;
        public DateTime DateFin { get; set; } = DateTime.Today.AddDays(7);

        public int? ArticleId { get; set; }
        public Article? Article { get; set; }
        public int? CategoryId { get; set; }
        public Category? Category { get; set; }

        [Column(TypeName = "decimal(5,2)")]
        public decimal? RemisePourcent { get; set; }

        [Column(TypeName = "decimal(18,3)")]
        public decimal? PrixHT { get; set; }

        /// <summary>Arrêtée avant sa fin (reste dans l'historique).</summary>
        public bool EstArretee { get; set; }

        public bool EstEnCours(DateTime jour) => !EstArretee && DateDebut.Date <= jour.Date && jour.Date <= DateFin.Date;
    }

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
