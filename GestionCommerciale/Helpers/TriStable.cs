using System.Linq.Expressions;

namespace GestionCommerciale.Helpers
{
    /// <summary>
    /// S24 : ajoute l'identifiant comme dernier critère d'un tri déjà posé, pour que la pagination ne répète ni ne saute
    /// une ligne quand plusieurs lignes ont la même valeur triée (même nom, même ville, même date…).
    /// </summary>
    public static class TriStable
    {
        public static IQueryable<T> OrderByIdEnDernier<T>(this IQueryable<T> requete)
        {
            var param = Expression.Parameter(typeof(T), "x");
            var cle = Expression.Lambda(Expression.Property(param, "Id"), param);
            var methode = requete.Expression.Type.IsGenericType &&
                          requete.Expression.Type.GetGenericTypeDefinition() == typeof(IOrderedQueryable<>)
                ? nameof(Queryable.ThenBy) : nameof(Queryable.OrderBy);
            var appel = Expression.Call(typeof(Queryable), methode, new[] { typeof(T), cle.ReturnType }, requete.Expression, Expression.Quote(cle));
            return requete.Provider.CreateQuery<T>(appel);
        }
    }
}
