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

// Aucun paramètre de société n'est créé au démarrage (S18c) : l'administrateur les saisit dans la page Paramètres. Tant qu'il
// ne l'a pas fait, la page d'accueil l'en avertit et la facturation est refusée avec un message clair.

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
