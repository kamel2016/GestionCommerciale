using System.ComponentModel.DataAnnotations;

namespace GestionCommerciale.Models.Enums
{
    public enum ModeReglement
    {
        [Display(Name = "Espèces")] Especes = 1,
        [Display(Name = "Chèque")] Cheque = 2,
        [Display(Name = "Virement")] Virement = 3,
        [Display(Name = "Carte bancaire")] Carte = 4,
        [Display(Name = "Traite")] Traite = 5
    }
}