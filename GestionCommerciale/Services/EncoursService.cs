using GestionCommerciale.Data;
using GestionCommerciale.Enums;
using GestionCommerciale.Helpers;
using GestionCommerciale.Models;
using GestionCommerciale.Models.Enums;
using Microsoft.EntityFrameworkCore;

namespace GestionCommerciale.Services
{
    /// <summary>Encours d'un client : ce qu'il doit, ou devra, à la société.</summary>
    public sealed record Encours(decimal FacturesNonSoldees, decimal LivraisonsNonFacturees, decimal EffetsNonEncaisses, decimal CommandesEnCours, decimal Plafond)
    {
        public decimal Total => FacturesNonSoldees + LivraisonsNonFacturees + EffetsNonEncaisses + CommandesEnCours;
        /// <summary>Crédit encore disponible (null : pas de plafond).</summary>
        public decimal? Disponible => Plafond > 0 ? Plafond - Total : null;
        public bool Depasse => Plafond > 0 && Total > Plafond;
    }

    /// <summary>Résultat du contrôle d'une nouvelle vente à crédit.</summary>
    public sealed record ControleCredit(bool Depasse, bool Bloquant, string? Message);

    /// <summary>
    /// S35 : encours client et contrôle du plafond de crédit.
    /// Encours = reste à payer des factures validées + valeur TTC estimée des BL validés pas encore facturés
    /// + (si le paramètre le demande) chèques et traites reçus pas encore encaissés
    /// + (si le paramètre le demande) reste à livrer TTC des commandes ni livrées ni annulées.
    /// </summary>
    public class EncoursService
    {
        private readonly ApplicationDbContext _db;
        public EncoursService(ApplicationDbContext db) => _db = db;

        public async Task<Encours> EncoursAsync(int clientId, int? sansCommande = null)
        {
            var p = await _db.ParametresSociete.AsNoTracking().FirstOrDefaultAsync() ?? new ParametresSociete();
            var plafond = await _db.Clients.Where(c => c.Id == clientId).Select(c => c.PlafondCredit).FirstOrDefaultAsync();

            var factures = await _db.Factures.AsNoTracking()
                .Where(f => f.ClientId == clientId && f.Statut == StatutFacture.Validee)
                .Select(f => new { f.TotalTtc, f.TotalAvoirs, f.MontantRegle, f.RetenueRecue }).ToListAsync();
            var resteFactures = factures.Sum(f => Math.Max(0, f.TotalTtc - f.TotalAvoirs - f.MontantRegle - f.RetenueRecue));

            // BL validés sans facture non annulée (même règle que BonLivraisonService).
            var bons = await _db.BonsLivraison.AsNoTracking()
                .Where(b => b.ClientId == clientId && b.Statut == StatutBonLivraison.Valide
                    && !_db.Factures.Any(f => f.BonLivraisonId == b.ID && f.Statut != StatutFacture.Annulee)
                    && !_db.FacturesBonsLivraison.Any(l => l.BonLivraisonId == b.ID && l.Actif))
                .Select(b => new
                {
                    Remise = b.CommandeClient != null ? b.CommandeClient.TauxRemiseGlobale : 0m,
                    Lignes = b.Lignes.Select(l => new
                    {
                        l.Quantite, l.PrixUnitaire,
                        Tva = l.LigneCommandeClient != null ? l.LigneCommandeClient.TauxTVA : l.Article!.TauxTVA
                    }).ToList()
                }).ToListAsync();
            var livraisons = bons.Sum(b => b.Lignes.Sum(l =>
                CalculTotaux.Arrondir(l.Quantite * l.PrixUnitaire * (1 - b.Remise / 100m) * (1 + l.Tva / 100m))));

            var effets = 0m;
            if (p.EncoursInclutEffets)
                effets = (await _db.Reglements.AsNoTracking()
                    .Where(r => r.Facture.ClientId == clientId && !r.Annule && (r.Etat == EtatEffet.EnPortefeuille || r.Etat == EtatEffet.Remis))
                    .Select(r => r.Montant).ToListAsync()).Sum();

            var commandes = 0m;
            if (p.EncoursInclutCommandes)
            {
                var cmd = await _db.CommandesClient.AsNoTracking()
                    .Where(c => c.ClientId == clientId && c.Statut != StatutCommande.Livree && c.Statut != StatutCommande.Annulee && c.Id != sansCommande)
                    .Select(c => new
                    {
                        c.TauxRemiseGlobale,
                        Lignes = c.LignesCommande.Where(l => l.Quantite > l.QuantiteLivree)
                            .Select(l => new { Reste = l.Quantite - l.QuantiteLivree, l.PrixUnitaire, l.TauxTVA }).ToList()
                    }).ToListAsync();
                commandes = cmd.Sum(c => c.Lignes.Sum(l =>
                    CalculTotaux.Arrondir(l.Reste * l.PrixUnitaire * (1 - c.TauxRemiseGlobale / 100m) * (1 + l.TauxTVA / 100m))));
            }

            return new Encours(resteFactures, livraisons, effets, commandes, plafond);
        }

        /// <summary>Contrôle d'une nouvelle vente de <paramref name="montantTtc"/> : rien si pas de plafond ou contrôle coupé.</summary>
        /// <param name="sansCommande">Commande à exclure de l'encours (commande modifiée qui change de client).</param>
        public async Task<ControleCredit> ControlerAsync(int clientId, decimal montantTtc, int? sansCommande = null)
        {
            var p = await _db.ParametresSociete.AsNoTracking().FirstOrDefaultAsync() ?? new ParametresSociete();
            if (p.ControlePlafondCredit == ControlePlafond.Aucun) return new ControleCredit(false, false, null);
            var e = await EncoursAsync(clientId, sansCommande);
            if (e.Plafond <= 0 || e.Total + montantTtc <= e.Plafond) return new ControleCredit(false, false, null);
            var message = $"Plafond de crédit dépassé : encours {FormatMontants.Dinars(e.Total)} DT + cette commande {FormatMontants.Dinars(montantTtc)} DT " +
                          $"= {FormatMontants.Dinars(e.Total + montantTtc)} DT, pour un plafond de {FormatMontants.Dinars(e.Plafond)} DT.";
            return new ControleCredit(true, p.ControlePlafondCredit == ControlePlafond.Blocage, message);
        }
    }
}
