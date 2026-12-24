// Pages/Commande_Client/Create.cshtml.cs

using GestionCommerciale.Data;
using GestionCommerciale.Enums;
using GestionCommerciale.Models;
using GestionCommerciale.Services.Interface;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;
using System.Text.Json;

namespace GestionCommerciale.Pages.Commande_Client
{
    public class CreateModel : PageModel
    {
        private readonly ApplicationDbContext _context;
        private readonly ILogger<CreateModel> _logger;
        private readonly INumerotationService _numerotation;
        private readonly Services.TarifService _tarifs;

        public CreateModel(ApplicationDbContext context, ILogger<CreateModel> logger, INumerotationService numerotation, Services.TarifService? tarifs = null)
        {
            _context = context;
            _logger = logger;
            _numerotation = numerotation;
            _tarifs = tarifs ?? new Services.TarifService(context);
        }

        /// <summary>S34 : remise globale de la commande (%). Vide : remise du client (si activée dans les paramètres).</summary>
        [BindProperty]
        public decimal? Remise { get; set; }

        /// <summary>S35 : un administrateur confirme une commande qui dépasse le plafond de crédit (contrôle « bloquer »).</summary>
        [BindProperty]
        public bool PasserOutrePlafond { get; set; }

        /// <summary>S35 : vrai quand la page est renvoyée parce que le plafond bloque la commande.</summary>
        public bool PlafondBloquant { get; private set; }

        [BindProperty]
        public Models.CommandeClient CommandeClient { get; set; } = new();

        // Lignes envoyées en JSON par le JS (évite les soucis de binding indexé)
        [BindProperty]
        public string LignesJson { get; set; } = "[]";

        public SelectList Clients { get; set; } = null!;
        public List<ArticleOption> Articles { get; set; } = new();

        public class ArticleOption
        {
            public int Id { get; set; }
            public string Nom { get; set; } = string.Empty;
            public decimal Prix { get; set; }
            public decimal TauxTVA { get; set; }
            public int Stock { get; set; }
        }

        public class LigneDto
        {
            public int ArticleId { get; set; }
            public int Quantite { get; set; }
            public decimal PrixUnitaire { get; set; }
        }

        public async Task OnGetAsync(int? clientId = null)
        {
            CommandeClient.DateCommande = DateTime.Today;
            if (clientId > 0) CommandeClient.ClientId = clientId.Value;   // S58 : depuis la fiche client
            await LoadDataAsync();
        }

        public async Task<IActionResult> OnPostAsync()
        {
            // Le numéro n'est jamais saisi ni posté : il est attribué à l'enregistrement par le service de numérotation (plan a, lot 2).
            ModelState.Remove("CommandeClient.NumeroCommande");
            var lignes = ParseLignes(LignesJson);

            if (!lignes.Any())
                ModelState.AddModelError(string.Empty, "Ajoutez au moins un article à la commande.");

            if (CommandeClient.ClientId <= 0)   // 0 quand le champ n'est pas envoyé (ClientId n'est jamais null)
                ModelState.AddModelError("CommandeClient.ClientId", "Le client est obligatoire.");

            if (!ModelState.IsValid)
            {
                await LoadDataAsync();
                return Page();
            }

            try
            {
                // Charger les articles réels pour recalculer les montants côté serveur
                var articleIds = lignes.Select(l => l.ArticleId).Distinct().ToList();
                var articles = await _context.Articles
                    .Where(a => articleIds.Contains(a.ID))
                    .ToDictionaryAsync(a => a.ID);

                // Vérifications
                foreach (var ligne in lignes)
                {
                    if (!articles.TryGetValue(ligne.ArticleId, out var article))
                    {
                        ModelState.AddModelError(string.Empty, "Un des articles sélectionnés est introuvable.");
                        await LoadDataAsync();
                        return Page();
                    }

                    if (ligne.Quantite <= 0)
                    {
                        ModelState.AddModelError(string.Empty, $"Quantité invalide pour « {article.Libelle} ».");
                        await LoadDataAsync();
                        return Page();
                    }

                    // Vérification en LECTURE SEULE (règle A) : le stock physique actuel n'est ni réservé ni modifié par la commande.
                    if (article.Quantite < ligne.Quantite)
                    {
                        ModelState.AddModelError(string.Empty,
                            $"Quantité demandée supérieure au stock physique actuel pour « {article.Libelle} » (stock physique actuel : {article.Quantite}). " +
                            "Cette vérification ne réserve pas le stock : la sortie n'a lieu qu'à la validation du bon de livraison.");
                        await LoadDataAsync();
                        return Page();
                    }
                }

                // S34 : prix selon le tarif du client (grille, prix dégressifs) et remise du client, contrôlée pour un vendeur.
                var tarif = await _tarifs.TarifAsync(CommandeClient.ClientId, articleIds);
                var remise = Remise ?? tarif.Remise;
                if (remise != tarif.Remise
                    && Services.TarifService.ControlerRemise(remise, User.IsInRole(Securite.Roles.Admin), await _tarifs.ParametresAsync()) is { } refus)
                {
                    ModelState.AddModelError("Remise", refus);
                    await LoadDataAsync();
                    return Page();
                }

                // Construction de la commande
                var commande = new Models.CommandeClient
                {
                    TauxRemiseGlobale = remise,
                    ClientId = CommandeClient.ClientId,
                    DateCommande = CommandeClient.DateCommande,
                    DateLivraison = CommandeClient.DateLivraison,
                    Commentaire = CommandeClient.Commentaire ?? string.Empty,
                    Statut = StatutCommande.EnAttente,
                    DateCreation = DateTime.Now
                };

                foreach (var ligne in lignes)
                {
                    var article = articles[ligne.ArticleId];

                    // Prix proposé (tarif du client) et taux de TVA de l'article COPIÉS sur la ligne : ils sont figés (le prix posté par le navigateur est ignoré).
                    commande.LignesCommande.Add(new LigneCommandeClient
                    {
                        ArticleId = article.ID,
                        Quantite = ligne.Quantite,
                        PrixUnitaire = Services.TarifService.Prix(tarif, article.ID, ligne.Quantite).PrixHT,
                        TauxTVA = article.TauxTVA
                    });
                    // Aucune écriture sur le stock : seul le bon de livraison validé fait sortir le stock (S7).
                }

                // Règle de calcul unique (Helpers/CalculTotaux) : MontantLigne de chaque ligne, puis totaux au millime.
                commande.RecalculerTotaux();

                // S35 : plafond de crédit du client (avertir, ou bloquer sauf administrateur qui confirme).
                var credit = await new Services.EncoursService(_context).ControlerAsync(commande.ClientId, commande.MontantTTC);
                if (credit.Bloquant)
                {
                    var admin = User.IsInRole(Securite.Roles.Admin);
                    if (!(admin && PasserOutrePlafond))
                    {
                        PlafondBloquant = true;
                        ModelState.AddModelError(string.Empty, credit.Message + (admin
                            ? " Cochez « Passer outre » pour l'enregistrer quand même."
                            : " Seul un administrateur peut passer outre."));
                        await LoadDataAsync();
                        return Page();
                    }
                    _context.Journal.Add(Securite.Journal.Ligne(HttpContext, "Plafond dépassé", "Commande enregistrée malgré le blocage. " + credit.Message));
                }

                // Numéro attribué ICI, dans la même transaction que la commande : annulé avec elle si l'enregistrement échoue (pas de trou).
                await using var transaction = await _context.Database.BeginTransactionAsync();
                commande.NumeroCommande = await _numerotation.ProchainNumeroAsync("CC", DateTime.Today);
                _context.CommandesClient.Add(commande);
                await _context.SaveChangesAsync();
                await transaction.CommitAsync();

                TempData["Success"] = $"Commande {commande.NumeroCommande} créée avec succès."
                    + (credit.Depasse && !credit.Bloquant ? " Attention : " + credit.Message : "");
                return RedirectToPage("Index");
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Erreur lors de la création de la commande client");
                ModelState.AddModelError(string.Empty, Helpers.ErreursSql.EstInterblocage(ex)
                    ? Helpers.ErreursSql.MessageInterblocage                                  // victime d'un interblocage (1205) : rien n'est enregistré
                    : "Une erreur est survenue lors de l'enregistrement.");
                await LoadDataAsync();
                return Page();
            }
        }

        private static List<LigneDto> ParseLignes(string json)
        {
            try
            {
                return JsonSerializer.Deserialize<List<LigneDto>>(json,
                    new JsonSerializerOptions { PropertyNameCaseInsensitive = true }) ?? new();
            }
            catch
            {
                return new();
            }
        }

        private async Task LoadDataAsync()
        {
            var clients = await _context.Clients
                .Where(c => c.EstActif)
                .OrderBy(c => c.Nom)
                .Select(c => new { c.Id, c.Nom })
                .ToListAsync();

            Clients = new SelectList(clients, "Id", "Nom");

            Articles = await _context.Articles
                .Where(a => a.EstActif)
                .OrderBy(a => a.Libelle)
                .Select(a => new ArticleOption
                {
                    Id = a.ID,
                    Nom = a.Libelle,
                    Prix = a.PrixVenteHT,
                    TauxTVA = a.TauxTVA,
                    Stock = a.Quantite
                })
                .ToListAsync();
        }

    }
}