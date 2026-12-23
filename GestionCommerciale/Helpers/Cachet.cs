namespace GestionCommerciale.Helpers
{
    /// <summary>
    /// S26 : classe CSS du « cachet » (statut tamponné sur la fiche d'un document) à partir de la classe de badge
    /// Bootstrap que les services renvoient déjà (bg-success, bg-danger…). Une seule correspondance pour toutes les fiches.
    /// </summary>
    public static class Cachet
    {
        public static string DepuisBadge(string? classeBadge)
        {
            var c = classeBadge ?? string.Empty;
            if (c.Contains("bg-success")) return "cachet cachet-ok";
            if (c.Contains("bg-danger")) return "cachet cachet-annule";
            if (c.Contains("bg-warning")) return "cachet cachet-attente";
            if (c.Contains("bg-primary") || c.Contains("bg-info")) return "cachet cachet-info";
            return "cachet";
        }
    }
}
