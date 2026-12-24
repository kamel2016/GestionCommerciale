using System.ComponentModel.DataAnnotations;

namespace GestionCommerciale.Models
{
    public enum StatutVisite
    {
        [Display(Name = "Prévue")] Prevue = 0,
        [Display(Name = "Faite")] Faite = 1,
        [Display(Name = "Annulée")] Annulee = 2
    }

    public enum ResultatVisite
    {
        [Display(Name = "Commande prise")] Commande = 1,
        [Display(Name = "Pas de besoin")] PasDeBesoin = 2,
        [Display(Name = "Client absent")] Absent = 3,
        [Display(Name = "Paiement récupéré")] Paiement = 4,
        [Display(Name = "Réclamation")] Reclamation = 5,
        [Display(Name = "Prospection")] Prospection = 6,
        [Display(Name = "Autre")] Autre = 9
    }

    /// <summary>S63 : visite d'un commercial chez un client, prévue puis faite (avec compte rendu) ou annulée.</summary>
    public class Visite
    {
        public int Id { get; set; }
        public int CommercialId { get; set; }
        public Commercial Commercial { get; set; } = null!;
        public int ClientId { get; set; }
        public Client Client { get; set; } = null!;

        [DataType(DataType.Date)] public DateTime DatePrevue { get; set; }
        public DateTime? DateVisite { get; set; }
        public StatutVisite Statut { get; set; }
        public ResultatVisite? Resultat { get; set; }
        [StringLength(1000)] public string? CompteRendu { get; set; }
        /// <summary>Commande envoyée depuis le téléphone pendant la visite.</summary>
        public int? CommandeClientId { get; set; }

        public DateTime DateCreation { get; set; } = DateTime.Now;
        [StringLength(256)] public string? CreePar { get; set; }
    }
}
