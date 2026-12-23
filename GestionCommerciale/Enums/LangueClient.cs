using System.ComponentModel.DataAnnotations;

namespace GestionCommerciale.Enums
{
    /// <summary>S43 : langue d'un client (documents, WhatsApp, espace client).</summary>
    public enum LangueClient
    {
        [Display(Name = "Français")] Francais = 0,
        [Display(Name = "Arabe (documents bilingues)")] Arabe = 1
    }
}
