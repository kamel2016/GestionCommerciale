namespace GestionCommerciale.Helpers
{
    /// <summary>
    /// S20 : données du bloc de pagination commun (Pages/Shared/_Pagination.cshtml).
    /// <paramref name="Route"/> : les filtres de la liste à conserver d'une page à l'autre (sans le numéro de page).
    /// </summary>
    public sealed record PaginationVue(int PageIndex, int TotalPages, int TotalItems, IDictionary<string, string?> Route)
    {
        /// <summary>Numéro de page demandé ramené entre 1 et le nombre de pages.</summary>
        public static int Borner(int? demande, int totalItems, int taillePage)
        {
            var pages = Math.Max(1, (int)Math.Ceiling(totalItems / (double)taillePage));
            return Math.Clamp(demande ?? 1, 1, pages);
        }

        public Dictionary<string, string?> RoutePour(int page)
            => new(Route) { ["pageIndex"] = page.ToString() };
    }
}
