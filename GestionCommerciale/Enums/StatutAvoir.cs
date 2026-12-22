namespace GestionCommerciale.Enums
{
    /// <summary>Brouillon (modifiable, sans numéro) ; Valide (numéroté, définitif) ; Annule (brouillon abandonné, jamais un avoir validé).</summary>
    public enum StatutAvoir { [System.ComponentModel.DataAnnotations.Display(Name = "Brouillon")] Brouillon = 0, [System.ComponentModel.DataAnnotations.Display(Name = "Validé")] Valide = 1, [System.ComponentModel.DataAnnotations.Display(Name = "Annulé")] Annule = 2 }
}
