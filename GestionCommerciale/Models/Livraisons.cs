using System.ComponentModel.DataAnnotations;
using GestionCommerciale.Models.Enums;

namespace GestionCommerciale.Models
{
    public enum StatutTournee { Planifiee = 1, EnCours = 2, Terminee = 3, Annulee = 4 }

    /// <summary>Suivi d'un bon de livraison sur le terrain (indépendant de son statut comptable Validé / Facturé).</summary>
    public enum StatutLivraison { AFaire = 0, Livree = 1, Echec = 2 }

    /// <summary>S38 : chauffeur-livreur. Peut être relié à un compte utilisateur (rôle Livreur) pour suivre ses tournées sur téléphone.</summary>
    public class Livreur
    {
        public int Id { get; set; }
        [Required, StringLength(80)] public string Nom { get; set; } = string.Empty;
        [StringLength(20)] public string? Telephone { get; set; }
        /// <summary>Véhicule habituel (repris par défaut sur ses tournées).</summary>
        [StringLength(40)] public string? Vehicule { get; set; }
        /// <summary>Compte utilisateur du livreur (AspNetUsers.Id), facultatif.</summary>
        [StringLength(450)] public string? UtilisateurId { get; set; }
        public bool EstActif { get; set; } = true;
    }

    /// <summary>S38 : tournée de livraison (un livreur, un véhicule, une date, des BL dans l'ordre de passage).</summary>
    public class Tournee
    {
        public int Id { get; set; }
        [StringLength(20)] public string Numero { get; set; } = string.Empty;
        public DateTime Date { get; set; } = DateTime.Today;
        public int LivreurId { get; set; }
        public Livreur Livreur { get; set; } = null!;
        [StringLength(40)] public string? Vehicule { get; set; }
        public StatutTournee Statut { get; set; } = StatutTournee.Planifiee;
        public DateTime? DateDepart { get; set; }
        public DateTime? DateRetour { get; set; }
        [StringLength(250)] public string? Commentaire { get; set; }
        public List<BonLivraison> Bons { get; set; } = new();
    }
}
