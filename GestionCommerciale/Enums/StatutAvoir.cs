namespace GestionCommerciale.Enums
{
    /// <summary>Brouillon (modifiable, sans numéro) ; Valide (numéroté, définitif) ; Annule (brouillon abandonné, jamais un avoir validé).</summary>
    public enum StatutAvoir { Brouillon = 0, Valide = 1, Annule = 2 }
}
