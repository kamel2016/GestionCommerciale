using GestionCommerciale.Helpers;
using Microsoft.EntityFrameworkCore;
using GestionCommerciale.Data;
using GestionCommerciale.Models;

/// <summary>
/// Seul endroit qui crée un mouvement de stock et modifie <c>Article.Quantite</c> (via <see cref="AppliquerMouvement"/>).
/// CONVENTION : la quantité d'un mouvement est TOUJOURS positive ; le sens vient du type (<see cref="TypeMouvementStockExtensions.Sens"/>).
/// </summary>
public class StockService : IStockService
{
    private readonly ApplicationDbContext _context;

    public StockService(ApplicationDbContext context) => _context = context;

    public async Task EnregistrerMouvementAsync(
        int articleId, TypeMouvementStock type, int quantite,
        string? commentaire = null, string? reference = null,
        string? sourceType = null, int? sourceId = null, decimal? coutUnitaireEntree = null, int? depotId = null)
    {
        var article = await _context.Articles.FindAsync(articleId)
            ?? throw new InvalidOperationException($"Article {articleId} introuvable.");

        await AppliquerMouvementAsync(article, type, quantite, commentaire, reference, sourceType, sourceId, coutUnitaireEntree, depotId);
    }

    /// <summary>Quantité maximale par mouvement manuel.</summary>
    public const int QuantiteMaximaleParMouvement = 9_999_999;

    /// <summary>Types qu'un utilisateur peut saisir à la main depuis la fiche article.</summary>
    private static readonly TypeMouvementStock[] TypesManuelsAutorises =
    {
        TypeMouvementStock.EntreeReception,
        TypeMouvementStock.RetourClient,
        TypeMouvementStock.AjustementPositif,
        TypeMouvementStock.AjustementNegatif,
        TypeMouvementStock.RetourFournisseur
    };

    public async Task<ResultatStock> EnregistrerMouvementManuelAsync(
        int articleId, TypeMouvementStock type, int quantite, string? motif,
        CancellationToken cancellationToken = default, int? depotId = null)
    {
        if (!TypesManuelsAutorises.Contains(type))
        {
            return ResultatStock.Echec(type switch
            {
                TypeMouvementStock.SortieLivraison => "La sortie de livraison est réservée aux bons de livraison : elle ne peut pas être saisie ici.",
                TypeMouvementStock.EntreeAnnulationLivraison => "L'entrée d'annulation de livraison est réservée aux bons de livraison : elle ne peut pas être saisie ici.",
                TypeMouvementStock.AjustementInventaire => "L'ancien ajustement signé n'est plus utilisable : choisissez un ajustement positif ou négatif.",
                _ => "Ce type de mouvement n'est pas autorisé depuis la fiche article."
            });
        }

        motif = string.IsNullOrWhiteSpace(motif) ? null : motif.Trim();
        if (motif is { Length: > 250 })
            return ResultatStock.Echec("Le motif ne doit pas dépasser 250 caractères.");

        if (Math.Abs((long)quantite) > QuantiteMaximaleParMouvement)
            return ResultatStock.Echec($"La quantité ne doit pas dépasser {FormatMontants.Entier(QuantiteMaximaleParMouvement)} par mouvement.");

        if (quantite <= 0)
            return ResultatStock.Echec("La quantité doit être supérieure à zéro.");

        if (type is TypeMouvementStock.AjustementPositif or TypeMouvementStock.AjustementNegatif && motif is null)
            return ResultatStock.Echec("Le motif est obligatoire pour un ajustement d'inventaire.");

        var article = await _context.Articles.FindAsync(new object?[] { articleId }, cancellationToken);
        if (article is null)
            return ResultatStock.ArticleIntrouvable();

        long apres = (long)article.Quantite + type.Sens() * quantite;
        if (apres < 0)
            return ResultatStock.Echec($"Stock insuffisant : disponible {article.Quantite}, le mouvement demandé le rendrait négatif.");
        if (apres > int.MaxValue)
            return ResultatStock.Echec("Quantité trop grande.");

        try
        {
            await AppliquerMouvementAsync(article, type, quantite, motif, reference: null, sourceType: null, sourceId: null, depotId: depotId);
        }
        catch (InvalidOperationException ex) { return ResultatStock.Echec(ex.Message); }
        return ResultatStock.Ok();
    }

    /// <summary>
    /// UNIQUE point de création d'un mouvement : refuse toute quantité inférieure ou égale à zéro et tout type sans sens,
    /// refuse un stock négatif, applique le sens d'après le type, renseigne QuantiteAvant et QuantiteApres.
    /// Ne sauvegarde pas : l'appelant sauvegarde dans SA transaction.
    /// </summary>
    private async Task AppliquerMouvementAsync(Article article, TypeMouvementStock type, int quantite, string? commentaire,
        string? reference, string? sourceType, int? sourceId, decimal? coutUnitaireEntree = null, int? depotId = null)
    {
        if (quantite <= 0)
            throw new ArgumentException("La quantité doit être strictement positive (le sens est porté par le type).", nameof(quantite));

        var sens = type.Sens();
        if (sens == 0)
            throw new NotSupportedException($"Le type de mouvement {type} ne peut pas être utilisé pour un nouveau mouvement.");

        long apres = (long)article.Quantite + sens * quantite;
        if (apres < 0)
            throw new InvalidOperationException($"Stock insuffisant pour « {article.Libelle} » (disponible : {article.Quantite}).");
        if (apres > int.MaxValue)
            throw new InvalidOperationException("Quantité trop grande.");

        var avant = article.Quantite;

        // S37 : stock du dépôt (le dépôt principal reçoit tout ce qui n'a pas de dépôt choisi).
        var stockDepot = await StockDepotAsync(article, depotId);
        var apresDepot = (long)stockDepot.Quantite + sens * quantite;
        if (apresDepot < 0)
            throw new InvalidOperationException($"Stock insuffisant pour « {article.Libelle} » dans le dépôt « {stockDepot.Depot.Nom} » (disponible : {stockDepot.Quantite}).");
        stockDepot.Quantite = (int)apresDepot;

        // S36 : coût moyen unitaire pondéré. Une entrée d'achat (coût connu) le recalcule ; les autres mouvements sortent
        // ou rentrent au coût moyen du moment. Article jamais valorisé : son prix d'achat de fiche sert de point de départ.
        var coutActuel = CoutMoyen(article);
        decimal coutMouvement = coutActuel;
        if (sens > 0 && coutUnitaireEntree is { } cout)
        {
            article.CMUP = avant <= 0
                ? cout
                : CalculTotaux.Arrondir((avant * coutActuel + quantite * cout) / (avant + quantite));
            coutMouvement = cout;
        }
        article.Quantite = (int)apres;
        article.DateModification = DateTime.Now;

        _context.MouvementsStock.Add(new MouvementStock
        {
            ArticleId = article.ID,
            Type = type,
            Quantite = quantite,              // toujours positive
            QuantiteAvant = avant,
            QuantiteApres = article.Quantite,
            Commentaire = commentaire,
            Reference = reference,
            SourceType = sourceType,
            SourceId = sourceId,
            Date = DateTime.Now,
            CoutUnitaire = coutMouvement,
            DepotId = stockDepot.DepotId
        });
    }

    /// <summary>S37 : dépôt principal (créé s'il manque : base de test vide).</summary>
    public async Task<Depot> DepotPrincipalAsync()
    {
        var d = _context.Depots.Local.FirstOrDefault(x => x.EstPrincipal)
                ?? await _context.Depots.FirstOrDefaultAsync(x => x.EstPrincipal);
        if (d != null) return d;
        d = new Depot { Code = "PRINC", Nom = "Dépôt principal", EstPrincipal = true, EstActif = true };
        _context.Depots.Add(d);
        await _context.SaveChangesAsync();
        return d;
    }

    /// <summary>
    /// S37 : ligne de stock d'un article dans un dépôt. Une ligne manquante est créée : pour le dépôt principal avec tout le
    /// stock qui n'est dans aucun autre dépôt (stock d'avant les dépôts), pour un autre dépôt avec 0.
    /// </summary>
    public async Task<StockDepot> StockDepotAsync(Article article, int? depotId)
    {
        var depot = depotId == null ? await DepotPrincipalAsync()
            : _context.Depots.Local.FirstOrDefault(x => x.Id == depotId) ?? await _context.Depots.FirstOrDefaultAsync(x => x.Id == depotId)
              ?? throw new InvalidOperationException("Dépôt introuvable.");
        if (!depot.EstActif) throw new InvalidOperationException($"Le dépôt « {depot.Nom} » est inactif.");
        var ligne = _context.StocksDepot.Local.FirstOrDefault(s => s.ArticleId == article.ID && s.DepotId == depot.Id)
                    ?? await _context.StocksDepot.FirstOrDefaultAsync(s => s.ArticleId == article.ID && s.DepotId == depot.Id);
        if (ligne == null)
        {
            var ailleurs = 0;
            if (depot.EstPrincipal)
            {
                var enBase = await _context.StocksDepot.Where(s => s.ArticleId == article.ID && s.DepotId != depot.Id).Select(s => new { s.Id, s.Quantite }).ToListAsync();
                var locaux = _context.StocksDepot.Local.Where(s => s.ArticleId == article.ID && s.DepotId != depot.Id).ToList();
                ailleurs = locaux.Sum(s => s.Quantite) + enBase.Where(b => locaux.All(l => l.Id != b.Id)).Sum(b => b.Quantite);
            }
            ligne = new StockDepot { ArticleId = article.ID, DepotId = depot.Id, Quantite = depot.EstPrincipal ? Math.Max(0, article.Quantite - ailleurs) : 0 };
            _context.StocksDepot.Add(ligne);
        }
        ligne.Depot = depot;
        return ligne;
    }

    /// <summary>S36 : coût moyen de l'article (CMUP s'il est calculé, sinon prix d'achat de la fiche).</summary>
    public static decimal CoutMoyen(Article article) => article.CMUP > 0 ? article.CMUP : article.PrixAchatHT;
}
