namespace GestionCommerciale.Infrastructure
{
    /// <summary>
    /// S19 : réglages liés à l'hébergement en conteneur.
    /// Certains hébergeurs (Render, Heroku…) imposent le port d'écoute par la variable d'environnement PORT.
    /// Sans elle, l'application garde son réglage habituel (ASPNETCORE_HTTP_PORTS, 8080 dans l'image .NET 8).
    /// </summary>
    public static class Hebergement
    {
        /// <summary>
        /// Réglage « Hebergement:Mandataire » (variable d'environnement Hebergement__Mandataire=true) : l'application tourne derrière
        /// le serveur mandataire d'un hébergeur. Elle lit alors les en-têtes X-Forwarded-For et X-Forwarded-Proto, et aucune requête
        /// n'est plus tenue pour locale (la page d'installation exige le jeton secret).
        /// </summary>
        public const string CleMandataire = "Hebergement:Mandataire";

        /// <summary>Adresse d'écoute à imposer pour un port donné par l'hébergeur, ou null s'il n'y en a pas (ou s'il est invalide).</summary>
        public static string? AdresseDEcoute(string? port)
            => int.TryParse(port, out var p) && p is > 0 and <= 65535 ? $"http://0.0.0.0:{p}" : null;   // NOSONAR S65 : écoute interne derrière l'hébergeur, qui fournit le HTTPS
    }
}
