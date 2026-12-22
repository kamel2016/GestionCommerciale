using System.ComponentModel.DataAnnotations;

namespace GestionCommerciale.Models.Enums
{
    public enum StatutPaiement
    {
        [Display(Name = "Impayée")] Impayee = 0,
        [Display(Name = "Partiellement payée")] PartiellementPayee = 1,
        [Display(Name = "Payée")] Payee = 2
    }
}