using GestionCommerciale.Data;
using GestionCommerciale.Infrastructure;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.HttpOverrides;
using GestionCommerciale.Securite;
using GestionCommerciale.Services;
using GestionCommerciale.Services.Interface;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);

// Add services to the container.
// Connexion, rôles et protection de toutes les pages : voir Securite/Securite.cs.
builder.Services.AjouterSecurite();

// S22 : français partout (affichage, saisie des nombres avec virgule ou point, messages de saisie).
CultureFrancaise.Configurer(builder.Services);

// Base PostgreSQL. Le mot de passe n'est jamais dans le dépôt : il vient de la variable d'environnement
// ConnectionStrings__DefaultConnection (serveur) ou d'appsettings.Development.json (poste de développement, ignoré par git).
var connectionString = builder.Configuration.GetConnectionString("DefaultConnection");
if (string.IsNullOrWhiteSpace(connectionString))
    throw new InvalidOperationException("Chaîne de connexion 'DefaultConnection' introuvable.");

builder.Services.AddDbContext<ApplicationDbContext>((services, options) =>
    options.UseNpgsql(connectionString).AddInterceptors(services.GetRequiredService<InterceptionJournal>()));

// S19 : clés de protection (cookies de connexion, jetons des formulaires) gardées en base : un redéploiement ou un
// redémarrage du conteneur ne déconnecte personne et n'invalide pas les formulaires ouverts.
builder.Services.AddDataProtection()
    .PersistKeysToDbContext<ApplicationDbContext>()
    .SetApplicationName("GestionCommerciale");

// S19 : derrière le serveur mandataire d'un hébergeur (Render…), lire l'adresse du client et le protocole (https) qu'il transmet.
var derriereMandataire = builder.Configuration.GetValue<bool>(Hebergement.CleMandataire);
if (derriereMandataire)
    builder.Services.Configure<ForwardedHeadersOptions>(o =>
    {
        o.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
        o.KnownNetworks.Clear();   // l'adresse du mandataire de l'hébergeur n'est pas connue à l'avance
        o.KnownProxies.Clear();
    });

// S19 : port imposé par l'hébergeur (variable PORT), s'il y en a un.
var adresseImposee = Hebergement.AdresseDEcoute(Environment.GetEnvironmentVariable("PORT"));
if (adresseImposee != null)
    builder.WebHost.UseUrls(adresseImposee);

builder.Services.AddScoped<NumerotationService>();

builder.Services.AddScoped<BonLivraisonService>();
builder.Services.AddScoped<AchatService>();   // S20 : commandes fournisseur et réceptions

builder.Services.AddScoped<ISequenceService, SequenceService>();

builder.Services.AddScoped<IFactureService, FactureService>();

builder.Services.AddScoped<IReglementService, ReglementService>();
builder.Services.AddScoped<EcheancierService>();
builder.Services.AddScoped<IAvoirService, AvoirService>();

builder.Services.AddScoped<IRetenueSourceService, RetenueSourceService>();

builder.Services.AddScoped<INumerotationService, NumerotationService>();

builder.Services.AddScoped<IDevisService, DevisService>();
builder.Services.AddScoped<IClientService, ClientService>();
builder.Services.AddScoped<IStockService, StockService>();
builder.Services.AddScoped<IArticleService, ArticleService>();
builder.Services.AddScoped<ImportService>();
builder.Services.AddScoped<RapportService>();

// avant builder.Build()
QuestPDF.Settings.License = QuestPDF.Infrastructure.LicenseType.Community;

builder.Services.AddScoped<IFacturePdfService, FacturePdfService>();

var app = builder.Build();

// Aucun paramètre de société n'est créé au démarrage (S18c) : l'administrateur les saisit dans la page Paramètres. Tant qu'il
// ne l'a pas fait, la page d'accueil l'en avertit et la facturation est refusée avec un message clair.

if (derriereMandataire)
    app.UseForwardedHeaders();

// Configure the HTTP request pipeline.
if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error");
    app.UseHsts();
}
// S24 : une adresse inexistante (404) ou une autre erreur HTTP affichait une page blanche ; elle affiche désormais la page
// d'erreur en français, dans la mise en page de l'application. Le code HTTP d'origine est conservé.
app.UseStatusCodePagesWithReExecute("/Error", "?code={0}");

app.UseHttpsRedirection();
app.UseStaticFiles();
CultureFrancaise.Utiliser(app);

app.UseRouting();

app.UseAuthentication();
app.UseAuthorization();

// Configuration basique pour les Razor Pages
app.MapRazorPages();

// S19 : logo de la société, gardé en base, servi aux utilisateurs connectés (règle par défaut : connexion obligatoire).
app.MapGet("/logo-societe", async (ApplicationDbContext db) =>
{
    var logo = await db.ParametresSociete.AsNoTracking()
        .Select(p => new { p.LogoContenu, p.LogoTypeMime }).FirstOrDefaultAsync();
    return logo?.LogoContenu is { Length: > 0 }
        ? Results.File(logo.LogoContenu, logo.LogoTypeMime ?? "application/octet-stream")
        : Results.NotFound();
});

// S19 : contrôle de santé public pour l'hébergeur (« ok » si l'application et sa base répondent, 503 sinon).
app.MapGet("/sante", async (ApplicationDbContext db) =>
        await db.Database.CanConnectAsync() ? Results.Text("ok") : Results.StatusCode(StatusCodes.Status503ServiceUnavailable))
    .AllowAnonymous();

app.Run();

// Permet aux tests de démarrer l'application.
public partial class Program { }
