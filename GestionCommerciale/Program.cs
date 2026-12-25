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
// S25 : Render fournit l'adresse de la base sous forme d'URL postgresql:// ; elle est convertie au format Npgsql.
connectionString = BaseDeDonnees.NormaliserChaine(connectionString);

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
builder.Services.AddScoped<TarifService>();         // S34 : prix proposé selon le client et la quantité
builder.Services.AddScoped<EncoursService>();       // S35 : encours et plafond de crédit
builder.Services.AddScoped<PortefeuilleService>();  // S35 : chèques et traites
builder.Services.AddScoped<FactureAchatService>();  // S36 : factures et paiements fournisseurs
builder.Services.AddScoped<ReapprovisionnementService>();
builder.Services.AddScoped<TachesDuJourService>();
builder.Services.AddScoped<RistourneService>();
builder.Services.AddScoped<ObjectifService>();
builder.Services.AddScoped<AlerteMatinService>();     // S55 : alerte du matin par e-mail
builder.Services.AddScoped<DemarrageService>();      // S56 : assistant de démarrage
builder.Services.AddScoped<NotificationService>();   // S59
builder.Services.AddScoped<RapprochementService>();  // S62 : rapprochement bancaire
builder.Services.AddScoped<VisiteService>();         // S63 : visites des commerciaux
builder.Services.AddScoped<ComptoirService>();       // S64 : vente au comptoir
builder.Services.AddHostedService<AlerteMatinTache>();        // S54 : objectifs des commerciaux       // S53 : ristourne de fin d'année     // S50 : à faire aujourd'hui  // S36 : quantités proposées et commandes automatiques
builder.Services.AddScoped<DepotService>();
builder.Services.AddScoped<ConditionnementService>();   // S37 : saisie au carton
builder.Services.AddScoped<TourneeService>();           // S38 : tournées de livraison
builder.Services.AddScoped<PilotageService>();          // S39 : marges, commissions, dormants
builder.Services.AddScoped<CommandeDistanceService>();  // S40 : commandes du terrain et du portail
builder.Services.AddScoped<WhatsAppService>();          // S42 : WhatsApp et liens de partage
builder.Services.AddScoped<LangueInterface>();          // S43 : arabe dans le portail, le terrain et l'espace chauffeur

builder.Services.AddScoped<IReglementService, ReglementService>();
builder.Services.AddScoped<EcheancierService>();
builder.Services.AddScoped<TresorerieService>();     // S48 : trésorerie prévisionnelle
builder.Services.AddScoped<IAvoirService, AvoirService>();
builder.Services.AddScoped<RetourClientService>();     // S46 : retours clients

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

// S28 : envoi des documents par e-mail. Réglages par variables d'environnement Courriel__… (voir Infrastructure/Courriel.cs).
builder.Services.Configure<ReglagesCourriel>(builder.Configuration.GetSection(ReglagesCourriel.Section));
builder.Services.AddScoped<IEnvoiCourriel, EnvoiCourrielSmtp>();
builder.Services.AddScoped<CourrielDocuments>();
builder.Services.AddScoped<RelanceService>();   // S29 : relances des impayés
builder.Services.AddScoped<InventaireService>();   // S30 : inventaire physique
builder.Services.AddScoped<GestionCommerciale.Securite.ReinitialisationMotDePasse>();   // S33 : mot de passe oublié
builder.Services.AddScoped<ActionsGroupeesService>();   // S66 : actions sur plusieurs documents cochés
builder.Services.AddScoped<DossierImportService>();   // S70 : coût de revient des importations
builder.Services.AjouterLimiteur(builder.Configuration);   // S65 : limite d'essais par adresse IP (Securite/ProtectionsWeb.cs)

var app = builder.Build();

// S25 : base neuve (Render) : tables créées au démarrage avec les scripts relus du dépôt, seulement si la base est vide et
// si Base__InitialisationAuto vaut true. Voir Infrastructure/BaseDeDonnees.cs.
// S41 : Base__MigrationAuto (par défaut : même valeur) applique aussi à une base déjà remplie les scripts qui lui manquent.
var initialisationAuto = app.Configuration.GetValue<bool>(BaseDeDonnees.CleInitialisationAuto);
var migrationAuto = app.Configuration.GetValue<bool?>(BaseDeDonnees.CleMigrationAuto) ?? initialisationAuto;
if (initialisationAuto || migrationAuto)
    await BaseDeDonnees.InitialiserSiVideAsync(connectionString, app.Logger, miseAJour: migrationAuto);

// Aucun paramètre de société n'est créé au démarrage (S18c) : l'administrateur les saisit dans la page Paramètres. Tant qu'il
// ne l'a pas fait, la page d'accueil l'en avertit et la facturation est refusée avec un message clair.

if (derriereMandataire)
    app.UseForwardedHeaders();

// S65 : en-têtes de sécurité sur toutes les réponses, pages d'erreur et fichiers statiques compris.
app.UtiliserEnTetes();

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
app.UseRateLimiter();   // S65

app.UseAuthentication();
app.UseAuthorization();

// Configuration basique pour les Razor Pages
app.MapRazorPages();

// S19 : logo de la société, gardé en base, servi aux utilisateurs connectés (règle par défaut : connexion obligatoire).
app.MapGet("/logo-societe", async (ApplicationDbContext db) =>   // S40 : ouvert à toute personne connectée (portail compris)
{
    var logo = await db.ParametresSociete.AsNoTracking()
        .Select(p => new { p.LogoContenu, p.LogoTypeMime }).FirstOrDefaultAsync();
    return logo?.LogoContenu is { Length: > 0 }
        ? Results.File(logo.LogoContenu, logo.LogoTypeMime ?? "application/octet-stream")
        : Results.NotFound();
}).RequireAuthorization(GestionCommerciale.Securite.Roles.Connecte);

// S19 : contrôle de santé public pour l'hébergeur (« ok » si l'application et sa base répondent, 503 sinon).
// S43 : bouton « العربية / Français » des espaces portail, terrain et chauffeur (cookie d'un an, retour sur la même page).
app.MapGet("/langue/{code}", (string code, string? retour, HttpContext ctx) =>
{
    if (code is "ar" or "fr")
        // Secure dès que la connexion est en HTTPS (mandataire compris) ; cookie de langue sans donnée sensible.
        ctx.Response.Cookies.Append(LangueInterface.Cookie, code, new CookieOptions   // NOSONAR S65
        { MaxAge = TimeSpan.FromDays(365), HttpOnly = true, SameSite = SameSiteMode.Lax, Secure = ctx.Request.IsHttps, IsEssential = true });
    var local = !string.IsNullOrEmpty(retour) && retour[0] == '/' && (retour.Length == 1 || (retour[1] != '/' && retour[1] != '\\'));
    return Results.LocalRedirect(local ? retour! : "/");
}).AllowAnonymous();

app.MapGet("/sante", async (ApplicationDbContext db) =>
        await db.Database.CanConnectAsync() ? Results.Text("ok") : Results.StatusCode(StatusCodes.Status503ServiceUnavailable))
    .AllowAnonymous();

app.Run();

// Permet aux tests de démarrer l'application.
public partial class Program { }
