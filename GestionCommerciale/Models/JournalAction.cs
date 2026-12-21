using System.ComponentModel.DataAnnotations;

namespace GestionCommerciale.Models
{
    /// <summary>Une ligne du journal des actions sensibles : ajoutée par l'application, jamais modifiée ni effacée.</summary>
    public class JournalAction
    {
        public int Id { get; set; }
        public DateTime Date { get; set; } = DateTime.Now;

        [StringLength(256)] public string Utilisateur { get; set; } = "";
        [StringLength(50)] public string Action { get; set; } = "";
        [StringLength(1000)] public string Detail { get; set; } = "";
        [StringLength(45)] public string? AdresseIp { get; set; }
    }
}
