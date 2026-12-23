using System.ComponentModel.DataAnnotations;

namespace GestionCommerciale.Models
{
    /// <summary>S46 : raison du retour d'une marchandise par le client.</summary>
    public enum MotifRetour
    {
        [Display(Name = "Abîmé / cassé")] Abime = 0,
        [Display(Name = "Erreur de livraison")] ErreurLivraison = 1,
        [Display(Name = "Non conforme à la commande")] NonConforme = 2,
        [Display(Name = "Invendu repris")] Invendu = 3,
        [Display(Name = "Autre")] Autre = 9
    }

    /// <summary>S46 : ce que devient la marchandise rendue.</summary>
    public enum DestinationRetour
    {
        [Display(Name = "Remise en stock")] RemiseEnStock = 0,
        [Display(Name = "Mise au rebut")] Rebut = 1
    }

    public enum StatutRetour
    {
        [Display(Name = "Brouillon")] Brouillon = 0,
        [Display(Name = "Validé")] Valide = 1,
        [Display(Name = "Annulé")] Annule = 2
    }

    /// <summary>
    /// S46 : bon de retour client. Porte sur une facture validée ; à la validation, il reçoit un numéro « RET » et crée
    /// l'avoir correspondant (retour en stock pour les lignes « remise en stock », aucune entrée pour le rebut).
    /// </summary>
    public class RetourClient
    {
        public int Id { get; set; }
        [StringLength(30)] public string? Numero { get; set; }
        public DateTime Date { get; set; } = DateTime.Today;
        public int FactureId { get; set; }
        public Facture Facture { get; set; } = null!;
        public int? ClientId { get; set; }
        public Client? Client { get; set; }
        public StatutRetour Statut { get; set; } = StatutRetour.Brouillon;
        [StringLength(250)] public string? Commentaire { get; set; }
        /// <summary>Avoir créé à la validation.</summary>
        public int? AvoirId { get; set; }
        public Avoir? Avoir { get; set; }
        [StringLength(256)] public string Utilisateur { get; set; } = "";
        public List<LigneRetourClient> Lignes { get; set; } = new();
    }

    public class LigneRetourClient
    {
        public int Id { get; set; }
        public int RetourClientId { get; set; }
        public RetourClient RetourClient { get; set; } = null!;
        public int LigneFactureId { get; set; }
        public LigneFacture LigneFacture { get; set; } = null!;
        public int ArticleId { get; set; }
        public Article Article { get; set; } = null!;
        [StringLength(200)] public string Designation { get; set; } = "";
        public int Quantite { get; set; }
        public MotifRetour Motif { get; set; }
        public DestinationRetour Destination { get; set; }
        /// <summary>Valeur HT nette de la ligne (prix et remise de la facture).</summary>
        public decimal ValeurHt { get; set; }
    }
}
