using System.ComponentModel.DataAnnotations;

namespace GestionCommerciale.Enums
{
    public enum StatutBonReception
    {
        [Display(Name = "Brouillon")] Brouillon = 0,
        [Display(Name = "Validé")] Valide = 1,
        [Display(Name = "Liquidé")] Liquide = 2,
        [Display(Name = "Annulé")] Annule = 3
    }
}