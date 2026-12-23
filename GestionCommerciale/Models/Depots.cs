using System.ComponentModel.DataAnnotations;

namespace GestionCommerciale.Models
{
    /// <summary>S37 : lieu de stockage (entrepôt, magasin, camion…). Un seul dépôt principal, qui reçoit tout ce qui n'a pas de dépôt choisi.</summary>
    public class Depot
    {
        public int Id { get; set; }
        [Required, StringLength(10)] public string Code { get; set; } = string.Empty;
        [Required, StringLength(60)] public string Nom { get; set; } = string.Empty;
        [StringLength(200)] public string? Adresse { get; set; }
        public bool EstPrincipal { get; set; }
        public bool EstActif { get; set; } = true;
    }

    /// <summary>S37 : quantité d'un article dans un dépôt. La somme des dépôts d'un article est toujours égale à Article.Quantite.</summary>
    public class StockDepot
    {
        public int Id { get; set; }
        public int ArticleId { get; set; }
        public Article Article { get; set; } = null!;
        public int DepotId { get; set; }
        public Depot Depot { get; set; } = null!;
        public int Quantite { get; set; }

        /// <summary>Concurrence optimiste (xmin sous PostgreSQL) : deux transferts simultanés ne perdent aucune mise à jour.</summary>
        [System.ComponentModel.DataAnnotations.Timestamp]
        public uint RowVersion { get; set; }
    }

    /// <summary>S37 : transfert de marchandise d'un dépôt à un autre (le stock total ne change pas).</summary>
    public class TransfertStock
    {
        public int Id { get; set; }
        [StringLength(20)] public string Numero { get; set; } = string.Empty;
        public DateTime Date { get; set; } = DateTime.Now;
        public int DepotSourceId { get; set; }
        public Depot DepotSource { get; set; } = null!;
        public int DepotDestinationId { get; set; }
        public Depot DepotDestination { get; set; } = null!;
        [StringLength(250)] public string? Commentaire { get; set; }
        [StringLength(256)] public string? Utilisateur { get; set; }
        public List<LigneTransfert> Lignes { get; set; } = new();
    }

    public class LigneTransfert
    {
        public int Id { get; set; }
        public int TransfertStockId { get; set; }
        public int ArticleId { get; set; }
        public Article Article { get; set; } = null!;
        public int Quantite { get; set; }
    }
}
