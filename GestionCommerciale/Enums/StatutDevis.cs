using System.ComponentModel.DataAnnotations;

namespace GestionCommerciale.Enums
{
    public enum StatutDevis
    {
        [Display(Name = "Brouillon")] Brouillon = 0,
        [Display(Name = "Envoyé")] Envoye = 1,
        [Display(Name = "Accepté")] Accepte = 2,
        [Display(Name = "Refusé")] Refuse = 3,
        [Display(Name = "Expiré")] Expire = 4,
        [Display(Name = "Transformé en commande")] Transforme = 5,   // devenu commande client
        [Display(Name = "Remplacé")] Remplace = 6                    // une nouvelle version existe
    }
}
