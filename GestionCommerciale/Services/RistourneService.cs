using GestionCommerciale.Data;
using GestionCommerciale.Enums;
using GestionCommerciale.Helpers;
using GestionCommerciale.Models;
using Microsoft.EntityFrameworkCore;

namespace GestionCommerciale.Services
{
    public sealed record LigneRistourne(int ClientId, string Code, string Nom, decimal ChiffreAffairesHt, decimal Pourcent, decimal MontantHt,
        decimal? ProchainSeuil, decimal? ProchainPourcent, RistourneAccordee? Accordee)
    {
        /// <summary>Ce qui manque pour atteindre le palier suivant.</summary>
        public decimal? Manque => ProchainSeuil is decimal s ? s - ChiffreAffairesHt : null;
    }

    /// <summary>
    /// S53 : ristourne de fin d'année. Chiffre d'affaires d'un client pour une année civile = factures validées (HT) − avoirs
    /// validés (HT), à leur date (même règle que l'accueil et le rapport des ventes). Le palier le plus haut atteint donne le
    /// pourcentage, appliqué à tout le chiffre d'affaires de l'année.
    /// </summary>
    public class RistourneService
    {
        private readonly ApplicationDbContext _db;
        public RistourneService(ApplicationDbContext db) => _db = db;

        public async Task<List<PalierRistourne>> PaliersAsync() =>
            (await _db.PaliersRistourne.AsNoTracking().ToListAsync()).OrderBy(p => p.Seuil).ToList();   // tri en mémoire (SQLite)

        public static (decimal Pourcent, decimal? ProchainSeuil, decimal? ProchainPourcent) Palier(IReadOnlyList<PalierRistourne> paliers, decimal ca)
        {
            var atteint = paliers.Where(p => p.Seuil <= ca).OrderByDescending(p => p.Seuil).FirstOrDefault();
            var suivant = paliers.Where(p => p.Seuil > ca && p.Pourcent > (atteint?.Pourcent ?? 0)).OrderBy(p => p.Seuil).FirstOrDefault();
            return (atteint?.Pourcent ?? 0m, suivant?.Seuil, suivant?.Pourcent);
        }

        public async Task<Dictionary<int, decimal>> ChiffresAffairesAsync(int annee)
        {
            var debut = new DateTime(annee, 1, 1);
            var fin = debut.AddYears(1);
            var factures = await _db.Factures.AsNoTracking()
                .Where(f => f.Statut == StatutFacture.Validee && f.ClientId != null && f.Date >= debut && f.Date < fin)
                .GroupBy(f => f.ClientId!.Value).Select(g => new { Id = g.Key, Ht = g.Sum(f => f.TotalHt) }).ToListAsync();
            var avoirs = await _db.Avoirs.AsNoTracking()
                .Where(a => a.Statut == StatutAvoir.Valide && a.Date >= debut && a.Date < fin && (a.ClientId != null || a.Facture.ClientId != null))
                .GroupBy(a => a.ClientId ?? a.Facture.ClientId!.Value).Select(g => new { Id = g.Key, Ht = g.Sum(a => a.TotalHt) }).ToListAsync();
            var ca = factures.ToDictionary(x => x.Id, x => x.Ht);
            foreach (var a in avoirs) ca[a.Id] = ca.GetValueOrDefault(a.Id) - a.Ht;
            return ca;
        }

        /// <summary>Tous les clients qui ont du chiffre d'affaires dans l'année ou une ristourne déjà accordée, du plus gros au plus petit.</summary>
        public async Task<List<LigneRistourne>> ListerAsync(int annee)
        {
            var paliers = await PaliersAsync();
            var ca = await ChiffresAffairesAsync(annee);
            var accordees = await _db.RistournesAccordees.AsNoTracking().Where(r => r.Annee == annee).ToDictionaryAsync(r => r.ClientId);
            var ids = ca.Where(x => x.Value > 0).Select(x => x.Key).Union(accordees.Keys).ToList();
            var clients = await _db.Clients.AsNoTracking().Where(c => ids.Contains(c.Id)).Select(c => new { c.Id, c.Code, c.Nom }).ToListAsync();
            return clients.Select(c =>
                {
                    var montant = ca.GetValueOrDefault(c.Id);
                    var (pct, seuil, prochain) = Palier(paliers, montant);
                    return new LigneRistourne(c.Id, c.Code, c.Nom, montant, pct, CalculTotaux.Arrondir(Math.Max(0, montant) * pct / 100m), seuil, prochain, accordees.GetValueOrDefault(c.Id));
                })
                .OrderByDescending(l => l.ChiffreAffairesHt).ThenBy(l => l.Nom).ToList();
        }

        /// <summary>Enregistre la ristourne de l'année pour un client (une seule par client et par année), au montant calculé ce jour.</summary>
        public async Task<(RistourneAccordee? Ristourne, string? Erreur)> AccorderAsync(int clientId, int annee, VersementRistourne versement, string? note, string? par)
        {
            if (annee > DateTime.Today.Year) return (null, "L'année n'est pas encore commencée.");
            if (!Enum.IsDefined(versement)) return (null, "Mode de versement inconnu.");
            if (await _db.RistournesAccordees.AnyAsync(r => r.ClientId == clientId && r.Annee == annee))
                return (null, "La ristourne de cette année est déjà enregistrée pour ce client.");
            var ligne = (await ListerAsync(annee)).FirstOrDefault(l => l.ClientId == clientId);
            if (ligne == null || ligne.MontantHt <= 0) return (null, "Ce client n'a atteint aucun palier de ristourne pour cette année.");
            var r = new RistourneAccordee
            {
                ClientId = clientId, Annee = annee, ChiffreAffairesHt = ligne.ChiffreAffairesHt, Pourcent = ligne.Pourcent, MontantHt = ligne.MontantHt,
                Versement = versement, Note = string.IsNullOrWhiteSpace(note) ? null : note.Trim()[..Math.Min(200, note.Trim().Length)], AccordeePar = par
            };
            _db.RistournesAccordees.Add(r);
            try { await _db.SaveChangesAsync(); }
            catch (DbUpdateException) { return (null, "La ristourne de cette année est déjà enregistrée pour ce client."); }
            return (r, null);
        }
    }
}
