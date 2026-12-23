using GestionCommerciale.Data;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;

namespace GestionCommerciale.Securite
{
    public static class Roles
    {
        public const string Admin = "Admin";
        public const string Vente = "Vente";
        public const string Stock = "Stock";
        public static readonly string[] Tous = { Admin, Vente, Stock };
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
                o.FallbackPolicy = new Microsoft.AspNetCore.Authorization.AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build();
                o.AddPolicy(Roles.Admin, p => p.RequireRole(Roles.Admin));
                o.AddPolicy(Roles.Vente, p => p.RequireRole(Roles.Admin, Roles.Vente));
                o.AddPolicy(Roles.Stock, p => p.RequireRole(Roles.Admin, Roles.Stock));
            });

            services.AddRazorPages(o =>
                {
                    foreach (var dossier in new[] { "/Parametres", "/Utilisateurs", "/Journal", "/Import", "/Tarifs" }) o.Conventions.AuthorizeFolder(dossier, Roles.Admin);
                    foreach (var dossier in new[] { "/Clients", "/Devis", "/Courriel", "/Commande_Client", "/BonsLivraison", "/Factures", "/Avoirs" }) o.Conventions.AuthorizeFolder(dossier, Roles.Vente);
                    foreach (var dossier in new[] { "/Articles", "/Categories", "/Fournisseurs", "/Commande_Fournisseur", "/GoodsReceipt", "/Stock", "/Achats" }) o.Conventions.AuthorizeFolder(dossier, Roles.Stock);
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
