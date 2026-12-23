using System.ComponentModel.DataAnnotations;

namespace GestionCommerciale.Models
{
    /// <summary>
    /// S39 : commercial (vendeur terrain ou sédentaire). Les clients lui sont attribués ; ses factures portent son nom au
    /// moment de leur création, pour que la commission ne change pas si le client change ensuite de commercial.
    /// </summary>
    public class Commercial
    {
        public int Id { get; set; }
        [Required, StringLength(80)] public string Nom { get; set; } = string.Empty;
        [StringLength(20)] public string? Telephone { get; set; }
        /// <summary>Commission en % du chiffre d'affaires HT (facturé ou encaissé, selon le réglage).</summary>
        public decimal TauxCommission { get; set; }
        /// <summary>Compte utilisateur du commercial (AspNetUsers.Id), facultatif.</summary>
        [StringLength(450)] public string? UtilisateurId { get; set; }
        public bool EstActif { get; set; } = true;
    }
}
