namespace GestionCommerciale.Models
{
    public class LigneFacture
    {
        public int Id { get; set; }
        public int FactureId { get; set; }
        public Facture Facture { get; set; } = null!;
        public int ArticleId { get; set; }
        public Article Article { get; set; } = null!;
        public string Designation { get; set; } = "";
        public decimal Quantite { get; set; }
        public decimal PrixUnitaireHt { get; set; }
        public decimal RemisePourcent { get; set; }
        public decimal TauxTva { get; set; }        // 7, 13, 19

        /// <summary>Ligne soumise au FODEC : copiée de Article.Fodec à la création de la facture, puis figée.</summary>
        public bool SoumiseFodec { get; set; }
        public decimal TotalHt { get; set; }

        /// <summary>S39 : coût unitaire de l'article au moment de la validation (coût moyen pondéré). Vide pour les factures d'avant S39.</summary>
        public decimal? CoutUnitaire { get; set; }
    }
}