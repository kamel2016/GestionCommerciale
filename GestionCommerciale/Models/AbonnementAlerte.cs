using System.ComponentModel.DataAnnotations;

namespace GestionCommerciale.Models
{
    /// <summary>S55 : un utilisateur qui reçoit l'alerte du matin, et le jour du dernier envoi (un seul envoi par jour, même après un redémarrage).</summary>
    public class AbonnementAlerte
    {
        [Key, StringLength(450)]
        public string UtilisateurId { get; set; } = string.Empty;

        public DateTime? DernierEnvoi { get; set; }
    }
}
