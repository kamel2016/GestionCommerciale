using System.ComponentModel.DataAnnotations;

namespace GestionCommerciale.Models
{
    /// <summary>
    /// S45 : preuve de livraison d'un bon de livraison (une par bon, remplacée si la livraison est notée de nouveau) :
    /// signature du client au doigt, photo de la marchandise déposée, remarque, et position du téléphone si le livreur l'a
    /// autorisée. Gardée à part du bon pour ne pas alourdir les listes.
    /// </summary>
    public class PreuveLivraison
    {
        public int Id { get; set; }
        public int BonLivraisonId { get; set; }
        public BonLivraison? BonLivraison { get; set; }

        public DateTime Date { get; set; } = DateTime.Now;
        /// <summary>Image PNG de la signature (fond transparent).</summary>
        public byte[]? Signature { get; set; }
        /// <summary>Photo JPEG réduite par le téléphone avant l'envoi.</summary>
        public byte[]? Photo { get; set; }
        [StringLength(300)] public string? Remarque { get; set; }
        public double? Latitude { get; set; }
        public double? Longitude { get; set; }
        /// <summary>Précision de la position, en mètres.</summary>
        public double? Precision { get; set; }
        [StringLength(256)] public string Utilisateur { get; set; } = "";
    }
}
