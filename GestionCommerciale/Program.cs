using GestionCommerciale.Data;
using GestionCommerciale.Securite;
using GestionCommerciale.Services;
using GestionCommerciale.Services.Interface;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);

// Add services to the container.
// Connexion, rôles et protection de toutes les pages : voir Securite/Securite.cs.
builder.Services.AjouterSecurite();

// Base PostgreSQL. Le mot de passe n'est jamais dans le dépôt : il vient de la variable d'environnement
// ConnectionStrings__DefaultConnection (serveur) ou d'appsettings.Development.json (poste de développement, ignoré par git).
var connectionString = builder.Configuration.GetConnectionString("DefaultConnection");
if (string.IsNullOrWhiteSpace(connectionString))
    throw new InvalidOperationException("Chaîne de connexion 'DefaultConnection' introuvable.");

builder.Services.AddDbContext<ApplicationDbContext>((services, options) =>
    options.UseNpgsql(connectionString).AddInterceptors(services.GetRequiredService<InterceptionJournal>()));

builder.Services.AddScoped<NumerotationService>();

builder.Services.AddScoped<BonLivraisonService>();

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

if (!app.Environment.IsEnvironment("Tests"))   // les tests créent leur base aprés le démarrage
using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
    if (!await db.ParametresSociete.AnyAsync())
    {
        db.ParametresSociete.Add(new GestionCommerciale.Models.ParametresSociete
        {
            // Adapte aux propriétés réelles de ta classe
            RaisonSociale = "Raison Sociale 1",
            Adresse = "2 rue des platanes 75013 paris",
            MatriculeFiscale = "132123654",
            TimbreFiscal = 1.000m,
            TauxTVADefaut = 19m
        });
        await db.SaveChangesAsync();
    }
}

// Configure the HTTP request pipeline.
if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error");
    app.UseHsts();
}

app.UseHttpsRedirection();
app.UseStaticFiles();

app.UseRouting();

app.UseAuthentication();
app.UseAuthorization();

// Configuration basique pour les Razor Pages
app.MapRazorPages();

app.Run();

// Permet aux tests de démarrer l'application.
public partial class Program { }
