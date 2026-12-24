using GestionCommerciale.Data;
using GestionCommerciale.Enums;
using GestionCommerciale.Helpers;
using GestionCommerciale.Models;
using GestionCommerciale.Services.Interface;
using Microsoft.EntityFrameworkCore;

namespace GestionCommerciale.Services
{
    public sealed record LigneDistance(int ArticleId, int Quantite);

    /// <summary>Article proposé à la commande à distance, au prix du client.</summary>
    public sealed record ArticleCatalogue(int Id, string Reference, string Libelle, string? Categorie, decimal PrixHT, decimal TauxTVA, int? PiecesParCarton, string Disponibilite, string? CodeBarre = null, string? CodeBarreCarton = null, bool EnPromotion = false);

    public sealed record ResultatDistance(CommandeClient? Commande, string? Erreur, string? Avertissement, bool DejaRecue = false);

    /// <summary>
    /// S40 : commandes prises à distance (commercial sur le terrain, client sur le portail). Mêmes règles que la saisie au
    /// bureau : prix du tarif du client (le prix envoyé par le téléphone est ignoré), remise du client, stock physique
    /// contrôlé sans réservation, plafond de crédit. La commande arrive « En attente » : le bureau la confirme.
    /// </summary>
    public class CommandeDistanceService
    {
        private readonly ApplicationDbContext _db;
        private readonly TarifService _tarifs;
        private readonly INumerotationService _numerotation;
        private readonly Securite.Journal _journal;

        public CommandeDistanceService(ApplicationDbContext db, TarifService tarifs, INumerotationService numerotation, Securite.Journal journal)
        {
            _db = db; _tarifs = tarifs; _numerotation = numerotation; _journal = journal;
        }

        /// <summary>Catalogue du client : articles actifs à son prix ; la disponibilité est indicative (« En stock », « Stock limité », « Sur commande »).</summary>
        public async Task<List<ArticleCatalogue>> CatalogueAsync(int clientId)
        {
            var articles = await _db.Articles.AsNoTracking().Where(a => a.EstActif)
                .OrderBy(a => a.Category != null ? a.Category.Name : "~").ThenBy(a => a.Libelle)
                .Select(a => new { a.ID, a.Reference, a.Libelle, Categorie = a.Category != null ? a.Category.Name : null, a.TauxTVA, a.PiecesParCarton, a.Quantite, a.StockMin, a.CodeBarre, a.CodeBarreCarton })
                .ToListAsync();
            var tarif = await _tarifs.TarifAsync(clientId, articles.Select(a => a.ID));
            return articles.Select(a => new ArticleCatalogue(a.ID, a.Reference, a.Libelle, a.Categorie, TarifService.Prix(tarif, a.ID, 1).PrixHT, a.TauxTVA, a.PiecesParCarton,
                    a.Quantite <= 0 ? "Sur commande" : a.Quantite <= a.StockMin ? "Stock limité" : "En stock", a.CodeBarre, a.CodeBarreCarton,
                    TarifService.Prix(tarif, a.ID, 1).Origine.StartsWith("Promotion"))).ToList();
        }

        /// <summary>
        /// S49 : <paramref name="cleHorsLigne"/> (GUID tiré par le téléphone) rend l'envoi rejouable : si une commande porte déjà
        /// cette clé, elle est rendue telle quelle (<see cref="ResultatDistance.DejaRecue"/>) sans en créer une seconde. Les prix,
        /// le stock et le plafond sont ceux du jour de la réception, pas du jour de la saisie.
        /// </summary>
        public async Task<ResultatDistance> CreerAsync(int clientId, IReadOnlyList<LigneDistance> saisies, string? commentaire, OrigineCommande origine,
            string? cleHorsLigne = null, DateTime? saisieLe = null)
        {
            if (cleHorsLigne != null)
            {
                if (!Guid.TryParse(cleHorsLigne, out var g)) return new(null, "Clé de commande invalide.", null);
                cleHorsLigne = g.ToString("D");
                var deja = await _db.CommandesClient.AsNoTracking().FirstOrDefaultAsync(c => c.CleHorsLigne == cleHorsLigne);
                if (deja != null) return deja.ClientId == clientId ? new(deja, null, null, true) : new(null, "Clé de commande invalide.", null);
                if (saisieLe is DateTime s && (s > DateTime.Now.AddDays(1) || s < DateTime.Now.AddDays(-60))) saisieLe = null;
            }
            var lignes = saisies.Where(l => l.ArticleId > 0 && l.Quantite != 0).GroupBy(l => l.ArticleId)
                .Select(g => new LigneDistance(g.Key, g.Sum(l => l.Quantite))).ToList();
            if (lignes.Count == 0) return new(null, "Ajoutez au moins un article avec sa quantité.", null);
            if (lignes.Any(l => l.Quantite < 0 || l.Quantite > StockService.QuantiteMaximaleParMouvement)) return new(null, "Les quantités doivent être positives.", null);
            commentaire = string.IsNullOrWhiteSpace(commentaire) ? null : commentaire.Trim();
            if (commentaire is { Length: > 500 }) return new(null, "Le commentaire ne doit pas dépasser 500 caractères.", null);

            var client = await _db.Clients.AsNoTracking().FirstOrDefaultAsync(c => c.Id == clientId);
            if (client == null) return new(null, "Client introuvable.", null);
            var ids = lignes.Select(l => l.ArticleId).ToList();
            var articles = await _db.Articles.AsNoTracking().Where(a => ids.Contains(a.ID) && a.EstActif).ToDictionaryAsync(a => a.ID);
            if (articles.Count != ids.Count) return new(null, "Un des articles n'est plus proposé. Rechargez la page.", null);
            foreach (var l in lignes)
            {
                var a = articles[l.ArticleId];
                if (a.Quantite < l.Quantite)
                    return new(null, $"Quantité non disponible pour « {a.Libelle} » : {Math.Max(0, a.Quantite)} pièce(s) au plus aujourd'hui.", null);
            }

            var tarif = await _tarifs.TarifAsync(clientId, ids);
            var commande = new CommandeClient
            {
                ClientId = clientId, TauxRemiseGlobale = tarif.Remise, DateCommande = DateTime.Today, Statut = StatutCommande.EnAttente,
                DateCreation = DateTime.Now, Origine = origine, CleHorsLigne = cleHorsLigne, DateSaisieHorsLigne = cleHorsLigne != null ? saisieLe : null,
                Commentaire = (origine == OrigineCommande.Portail ? "Commande du portail client" : "Commande du commercial")
                    + (cleHorsLigne != null && saisieLe is DateTime prise ? $" (prise sans réseau le {prise:dd/MM à HH:mm})" : "")
                    + (commentaire != null ? " : " + commentaire : "")
            };
            foreach (var l in lignes)
                commande.LignesCommande.Add(new LigneCommandeClient
                {
                    ArticleId = l.ArticleId, Quantite = l.Quantite, TauxTVA = articles[l.ArticleId].TauxTVA,
                    PrixUnitaire = TarifService.Prix(tarif, l.ArticleId, l.Quantite).PrixHT
                });
            commande.RecalculerTotaux();

            var credit = await new EncoursService(_db).ControlerAsync(clientId, commande.MontantTTC);
            if (credit.Bloquant)
                return new(null, origine == OrigineCommande.Portail
                    ? "Votre encours dépasse le plafond accordé : la commande ne peut pas être enregistrée en ligne. Contactez-nous."
                    : credit.Message + " Seul un administrateur peut passer outre, depuis le bureau.", null);

            await using (var tx = await _db.Database.BeginTransactionAsync())
            {
                commande.NumeroCommande = await _numerotation.ProchainNumeroAsync("CC", DateTime.Today);
                _db.CommandesClient.Add(commande);
                try
                {
                    await _db.SaveChangesAsync();
                    await tx.CommitAsync();
                }
                catch (DbUpdateException) when (cleHorsLigne != null)
                {
                    // Deux envois simultanés de la même commande : l'autre l'a enregistrée, on la rend.
                    await tx.RollbackAsync();
                    _db.ChangeTracker.Clear();
                    var deja = await _db.CommandesClient.AsNoTracking().FirstOrDefaultAsync(c => c.CleHorsLigne == cleHorsLigne);
                    if (deja == null) throw;
                    return new(deja, null, null, true);
                }
            }
            await _journal.NoterAsync(origine == OrigineCommande.Portail ? "Commande portail" : "Commande terrain",
                $"{commande.NumeroCommande} : {client.Nom}, {FormatMontants.Dinars(commande.MontantTTC)} DT TTC" + (credit.Depasse ? " (plafond dépassé, mode alerte)" : "")
                + (cleHorsLigne != null ? " (prise sans réseau)" : ""));
            return new(commande, null, credit.Depasse && origine != OrigineCommande.Portail ? credit.Message : null);
        }

        /// <summary>Situation d'un client : factures avec reste à payer, encours et plafond, dernières commandes.</summary>
        public async Task<SituationClient> SituationAsync(int clientId)
        {
            var factures = await _db.Factures.AsNoTracking()
                .Where(f => f.ClientId == clientId && f.Statut == StatutFacture.Validee)
                .OrderByDescending(f => f.Date).ThenByDescending(f => f.Id).Take(100).ToListAsync();
            var commandes = await _db.CommandesClient.AsNoTracking().Where(c => c.ClientId == clientId)
                .OrderByDescending(c => c.DateCreation).Take(15).ToListAsync();
            var encours = await new EncoursService(_db).EncoursAsync(clientId);
            return new SituationClient(factures, commandes, encours);
        }
    }

    public sealed record SituationClient(List<Facture> Factures, List<CommandeClient> Commandes, Encours Encours)
    {
        public static decimal Reste(Facture f) => f.ResteAPayer;
        public decimal TotalDu => Factures.Sum(Reste);
        public decimal Echu => Factures.Where(f => f.DateEcheance < DateTime.Today).Sum(Reste);
    }
}
