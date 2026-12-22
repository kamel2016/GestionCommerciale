using System.ComponentModel.DataAnnotations;
using System.Reflection;

namespace GestionCommerciale.Helpers
{
    /// <summary>
    /// S24 : libellé français d'une valeur d'énumération (attribut [Display]). Sans attribut, le nom technique est rendu
    /// tel quel ; le test LibelleEnumTests vérifie que les énumérations affichées à l'écran en ont toutes un.
    /// </summary>
    public static class LibelleEnum
    {
        public static string Libelle(this Enum valeur)
            => valeur.GetType().GetField(valeur.ToString())?.GetCustomAttribute<DisplayAttribute>()?.GetName() ?? valeur.ToString();
    }
}
