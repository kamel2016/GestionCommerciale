using System.ComponentModel.DataAnnotations;

namespace GestionCommerciale.Enums
{
    public enum StatutCommande
    {
        [Display(Name = "En attente")] EnAttente = 1,
        [Display(Name = "Confirmée")] Confirmee = 2,
        [Display(Name = "En préparation")] EnPreparation = 3,
        [Display(Name = "Expédiée")] Expediee = 4,
        [Display(Name = "Livrée")] Livree = 5,
        [Display(Name = "Annulée")] Annulee = 6
    }
}