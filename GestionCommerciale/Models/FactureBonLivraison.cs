namespace GestionCommerciale.Models
{
    /// <summary>
    /// Lien entre une facture et un bon de livraison qu'elle facture (une facture mensuelle en regroupe plusieurs). Un BL ne peut avoir
    /// qu'UN lien actif : c'est l'index unique filtré qui garantit « un BL = une seule facture non annulée », même sous concurrence.
    /// <see cref="Actif"/> passe à faux quand la facture est annulée (le BL redevient facturable) ; le lien reste pour l'historique.
    /// </summary>
    public class FactureBonLivraison
    {
        public int Id { get; set; }
        public int FactureId { get; set; }
        public Facture Facture { get; set; } = null!;
        public int BonLivraisonId { get; set; }
        public BonLivraison BonLivraison { get; set; } = null!;
        public bool Actif { get; set; } = true;
    }
}
