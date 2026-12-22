using System.ComponentModel.DataAnnotations;

namespace GestionCommerciale.Enums
{
    public enum StatutFacture { [Display(Name = "Brouillon")] Brouillon = 0, [Display(Name = "Validée")] Validee = 1, [Display(Name = "Annulée")] Annulee = 2 }
}