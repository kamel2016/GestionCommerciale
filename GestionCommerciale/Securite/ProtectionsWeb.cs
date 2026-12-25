using System.Net;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.RateLimiting;

namespace GestionCommerciale.Securite
{
    /// <summary>
    /// S65 (audit de sécurité) : protections web standard.
    /// 1. En-têtes de sécurité sur toutes les réponses : politique de contenu (CSP), anti-cadre, type de fichier, provenance,
    ///    autorisations du navigateur (caméra et position pour les codes-barres et la preuve de livraison, rien d'autre).
    ///    Les scripts et styles écrits dans les pages restent permis ('unsafe-inline') : les retirer demanderait de réécrire
    ///    26 pages. La politique bloque en revanche tout script, image, police ou envoi de données vers un autre site.
    /// 2. Limite du nombre d'essais PAR ADRESSE IP, en plus du blocage du compte après 5 erreurs (S14) :
    ///    connexion, mot de passe oublié, réinitialisation et installation (envois seulement), liens de partage WhatsApp.
    ///    Réglages : Securite__EssaisParMinute (10 par défaut) et Securite__PartagesParMinute (30 par défaut).
    ///    Une requête sans adresse IP connue (tests en mémoire) n'est pas limitée.
    /// </summary>
    public static class ProtectionsWeb
    {
        public const string CleEssais = "Securite:EssaisParMinute";
        public const string ClePartages = "Securite:PartagesParMinute";

        /// <summary>Pages dont l'envoi (POST) est limité : on y essaie un mot de passe, un e-mail ou un jeton.</summary>
        private static readonly string[] PagesSensibles =
            ["/Compte/Connexion", "/Compte/MotDePasseOublie", "/Compte/Reinitialiser", "/Installation"];

        public const string Csp =
            "default-src 'self'; script-src 'self' 'unsafe-inline'; style-src 'self' 'unsafe-inline'; " +
            "img-src 'self' data: blob:; font-src 'self' data:; connect-src 'self'; media-src 'self' blob:; " +
            "worker-src 'self'; frame-src 'self'; object-src 'none'; base-uri 'self'; form-action 'self'; frame-ancestors 'self'";

        public static void AjouterLimiteur(this IServiceCollection services, IConfiguration configuration)
        {
            var essais = Math.Max(1, configuration.GetValue<int?>(CleEssais) ?? 10);
            var partages = Math.Max(1, configuration.GetValue<int?>(ClePartages) ?? 30);
            services.AddRateLimiter(o =>
            {
                o.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
                o.OnRejected = async (ctx, ct) =>
                {
                    ctx.HttpContext.Response.ContentType = "text/plain; charset=utf-8";
                    await ctx.HttpContext.Response.WriteAsync("Trop d'essais depuis cette adresse. Patientez une minute puis réessayez.", ct);
                };
                o.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(ctx =>
                {
                    var ip = ctx.Connection.RemoteIpAddress;
                    var groupe = Groupe(ctx.Request);
                    if (ip is null || groupe is null) return RateLimitPartition.GetNoLimiter("libre");
                    var limite = groupe == "partage" ? partages : essais;
                    return RateLimitPartition.GetFixedWindowLimiter($"{groupe}|{Normaliser(ip)}", _ => new FixedWindowRateLimiterOptions
                    {
                        PermitLimit = limite, Window = TimeSpan.FromMinutes(1), QueueLimit = 0
                    });
                });
            });
        }

        /// <summary>« essais », « partage » ou null (non limité).</summary>
        public static string? Groupe(HttpRequest requete)
        {
            var chemin = requete.Path;
            if (chemin.StartsWithSegments("/Partage")) return "partage";
            if (HttpMethods.IsPost(requete.Method) && PagesSensibles.Any(p => chemin.StartsWithSegments(p, StringComparison.OrdinalIgnoreCase)))
                return "essais";
            return null;
        }

        private static string Normaliser(IPAddress ip) => (ip.IsIPv4MappedToIPv6 ? ip.MapToIPv4() : ip).ToString();

        public static void UtiliserEnTetes(this IApplicationBuilder app)
        {
            app.Use((ctx, suite) =>
            {
                ctx.Response.OnStarting(() =>
                {
                    var h = ctx.Response.Headers;
                    h.TryAdd("Content-Security-Policy", Csp);
                    h.TryAdd("X-Content-Type-Options", "nosniff");
                    h.TryAdd("X-Frame-Options", "SAMEORIGIN");
                    h.TryAdd("Referrer-Policy", "strict-origin-when-cross-origin");
                    h.TryAdd("Permissions-Policy", "camera=(self), geolocation=(self), microphone=(), payment=(), usb=()");
                    h.TryAdd("Cross-Origin-Opener-Policy", "same-origin");
                    return Task.CompletedTask;
                });
                return suite(ctx);
            });
        }
    }
}
