// Enums/StatutBonLivraison.cs
using System.ComponentModel.DataAnnotations;

namespace GestionCommerciale.Enums
{
    public enum StatutBonLivraison
    {
        [Display(Name = "Brouillon")] Brouillon = 0,
        [Display(Name = "Validé")] Valide = 1,
        [Display(Name = "Facturé")] Facture = 2,
        [Display(Name = "Annulé")] Annule = 3
    }
}