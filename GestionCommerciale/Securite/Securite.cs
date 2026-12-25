using GestionCommerciale.Data;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;

namespace GestionCommerciale.Securite
{
    public static class Roles
    {
        /// <summary>
        /// S38 / S40 / S68 : espace d'arrivée selon le profil (après connexion et à l'ouverture de l'application installée).
        /// Livreur → livraisons, commercial terrain → ses clients, client revendeur → portail, autres → accueil.
        /// </summary>
        public static string Accueil(Func<string, bool> aLeRole)
            => aLeRole(Livreur) ? "/Chauffeur" : aLeRole(Commercial) ? "/Terrain" : aLeRole(Client) ? "/Portail" : "/";

        public const string Admin = "Admin";
        public const string Vente = "Vente";
        public const string Stock = "Stock";
        /// <summary>S38 : chauffeur-livreur, ne voit que ses tournées (dossier /Chauffeur).</summary>
        public const string Livreur = "Livreur";
        /// <summary>S40 : commercial terrain, ne voit que ses clients (dossier /Terrain).</summary>
        public const string Commercial = "Commercial";
        /// <summary>S40 : client revendeur, ne voit que son propre compte (dossier /Portail).</summary>
        public const string Client = "Client";
        public static readonly string[] Tous = { Admin, Vente, Stock, Livreur, Commercial, Client };

        /// <summary>Politique par défaut des pages internes : les rôles de l'entreprise (ni livreur, ni commercial terrain, ni client).</summary>
        public const string Interne = "Interne";
        /// <summary>Toute personne connectée (déconnexion, page de refus, logo).</summary>
        public const string Connecte = "Connecte";
        public const string Terrain = "Terrain";
        public const string Portail = "Portail";

        /// <summary>Politique d'organisation des livraisons (dossier /Livraisons) : administration, ventes et stock.</summary>
        public const string Livraisons = "Livraisons";
        /// <summary>Politique de la page du livreur (dossier /Chauffeur).</summary>
        public const string Chauffeur = "Chauffeur";
    }

    /// <summary>Handlers POST d'une page réservés à l'administrateur (ex. « Valider »), quel que soit le rôle qui peut voir la page.</summary>
    [AttributeUsage(AttributeTargets.Class)]
    public sealed class ReserveAdminAttribute : Attribute
    {
        public string[] Handlers { get; }
        public ReserveAdminAttribute(params string[] handlers) => Handlers = handlers;
    }

    public sealed class FiltreReserveAdmin : IAsyncPageFilter
    {
        public Task OnPageHandlerSelectionAsync(PageHandlerSelectedContext context) => Task.CompletedTask;

        public async Task OnPageHandlerExecutionAsync(PageHandlerExecutingContext context, PageHandlerExecutionDelegate next)
        {
            var attribut = context.HandlerInstance.GetType().GetCustomAttributes(typeof(ReserveAdminAttribute), true).Cast<ReserveAdminAttribute>().FirstOrDefault();
            var handler = context.HandlerMethod?.Name;
            if (attribut != null && handler != null && attribut.Handlers.Contains(handler) && !context.HttpContext.User.IsInRole(Roles.Admin))
            {
                context.Result = new ForbidResult();
                return;
            }
            await next();
        }
    }

    public static class ConfigurationSecurite
    {
        public static void AjouterSecurite(this IServiceCollection services)
        {
            services.AddIdentity<IdentityUser, IdentityRole>(o =>
                {
                    o.User.RequireUniqueEmail = true;
                    o.Password.RequiredLength = 10;
                    o.Password.RequireNonAlphanumeric = false;
                    o.Lockout.MaxFailedAccessAttempts = 5;
                    o.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(15);
                })
                .AddEntityFrameworkStores<ApplicationDbContext>()
                .AddDefaultTokenProviders();
            // S33 : un lien « mot de passe oublié » ne vaut qu'une heure (et une seule fois : le mot de passe change le jeton de sécurité).
            services.Configure<DataProtectionTokenProviderOptions>(o => o.TokenLifespan = TimeSpan.FromHours(1));

            services.ConfigureApplicationCookie(o =>
            {
                o.LoginPath = "/Compte/Connexion";
                o.AccessDeniedPath = "/Compte/AccesRefuse";
                o.ExpireTimeSpan = TimeSpan.FromHours(10);
                o.SlidingExpiration = true;
                o.Cookie.HttpOnly = true;
            });
            // Un compte désactivé ou dont le rôle change est pris en compte en moins d'une minute.
            services.Configure<SecurityStampValidatorOptions>(o => o.ValidationInterval = TimeSpan.FromMinutes(1));

            services.AddAuthorization(o =>
            {
                // S40 : des personnes extérieures (clients du portail) et des rôles restreints (livreur, commercial terrain) peuvent se
                // connecter. Toute page SANS règle propre (accueil, recherche, rapports…) est donc réservée aux rôles internes.
                o.FallbackPolicy = new Microsoft.AspNetCore.Authorization.AuthorizationPolicyBuilder().RequireRole(Roles.Admin, Roles.Vente, Roles.Stock).Build();
                o.AddPolicy(Roles.Interne, p => p.RequireRole(Roles.Admin, Roles.Vente, Roles.Stock));
                o.AddPolicy(Roles.Connecte, p => p.RequireAuthenticatedUser());
                o.AddPolicy(Roles.Terrain, p => p.RequireRole(Roles.Admin, Roles.Vente, Roles.Commercial));
                o.AddPolicy(Roles.Portail, p => p.RequireRole(Roles.Client));
                o.AddPolicy(Roles.Admin, p => p.RequireRole(Roles.Admin));
                o.AddPolicy(Roles.Vente, p => p.RequireRole(Roles.Admin, Roles.Vente));
                o.AddPolicy(Roles.Stock, p => p.RequireRole(Roles.Admin, Roles.Stock));
                o.AddPolicy(Roles.Livraisons, p => p.RequireRole(Roles.Admin, Roles.Vente, Roles.Stock));   // S38
                o.AddPolicy(Roles.Chauffeur, p => p.RequireRole(Roles.Admin, Roles.Stock, Roles.Livreur));
            });

            services.AddRazorPages(o =>
                {
                    foreach (var dossier in new[] { "/Parametres", "/Utilisateurs", "/Journal", "/Import", "/Tarifs", "/Pilotage", "/Banque" }) o.Conventions.AuthorizeFolder(dossier, Roles.Admin);
                    foreach (var dossier in new[] { "/Clients", "/Devis", "/Courriel", "/WhatsApp", "/Commande_Client", "/BonsLivraison", "/Factures", "/Avoirs", "/Retours", "/Comptoir" }) o.Conventions.AuthorizeFolder(dossier, Roles.Vente);
                    foreach (var dossier in new[] { "/Articles", "/Categories", "/Fournisseurs", "/Commande_Fournisseur", "/GoodsReceipt", "/Stock", "/Achats" }) o.Conventions.AuthorizeFolder(dossier, Roles.Stock);
                    o.Conventions.AuthorizeFolder("/Livraisons", Roles.Livraisons);   // S38
                    o.Conventions.AuthorizeFolder("/Chauffeur", Roles.Chauffeur);
                    o.Conventions.AuthorizeFolder("/Terrain", Roles.Terrain);     // S40
                    o.Conventions.AuthorizeFolder("/Portail", Roles.Portail);
                    o.Conventions.AuthorizeFolder("/Compte", Roles.Connecte);
                    o.Conventions.AuthorizePage("/Privacy", Roles.Connecte);
                    o.Conventions.AllowAnonymousToPage("/Compte/Connexion");
                    o.Conventions.AllowAnonymousToPage("/Compte/AccesRefuse");
                    o.Conventions.AllowAnonymousToPage("/Installation");
                    o.Conventions.AllowAnonymousToPage("/Compte/MotDePasseOublie");
                    o.Conventions.AllowAnonymousToPage("/Compte/Reinitialiser");
                    o.Conventions.AllowAnonymousToPage("/Error");
                })
                .AddMvcOptions(o => o.Filters.Add(new FiltreReserveAdmin()));

            services.AddScoped<GestionComptes>();
            services.AddHttpContextAccessor();
            services.AddSingleton<InterceptionJournal>();
            services.AddScoped<Journal>();
        }
    }
}
