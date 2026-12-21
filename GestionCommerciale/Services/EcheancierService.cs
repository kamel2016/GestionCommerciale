using GestionCommerciale.Data;
using GestionCommerciale.Enums;
using Microsoft.EntityFrameworkCore;

namespace GestionCommerciale.Services
{
    public enum TrancheRetard { NonEchue = 0, De1A30 = 1, De31A60 = 2, De61A90 = 3, PlusDe90 = 4 }

    public record LigneEcheancier(int FactureId, string? Numero, int ClientId, string ClientNom, DateTime? DateEcheance,
        decimal TotalTtc, decimal Regle, decimal RetenueRecue, decimal Reste, int JoursRetard, TrancheRetard Tranche, decimal TotalAvoirs = 0m);

    public class EcheancierResultat
    {
        public List<LigneEcheancier> Lignes { get; init; } = new();
        public Dictionary<TrancheRetard, decimal> TotalParTranche { get; init; } = new();
        public decimal TotalReste => Lignes.Sum(l => l.Reste);
        public decimal TotalEnRetard => Lignes.Where(l => l.Tranche != TrancheRetard.NonEchue).Sum(l => l.Reste);
    }

    /// <summary>
    /// Échéancier : factures validées dont il reste un montant à payer (TTC - encaissé - retenue reçue, comme la page des règlements).
    /// En retard = échéance strictement avant le jour donné. Lecture seule.
    /// </summary>
    public class EcheancierService
    {
        private readonly ApplicationDbContext _db;
        public EcheancierService(ApplicationDbContext db) => _db = db;

        public static TrancheRetard Tranche(int joursRetard) => joursRetard switch
        {
            <= 0 => TrancheRetard.NonEchue,
            <= 30 => TrancheRetard.De1A30,
            <= 60 => TrancheRetard.De31A60,
            <= 90 => TrancheRetard.De61A90,
            _ => TrancheRetard.PlusDe90
        };

        public async Task<EcheancierResultat> ListerAsync(DateTime aujourdhui, int? clientId = null)
        {
            var q = _db.Factures.AsNoTracking().Where(f => f.Statut == StatutFacture.Validee);
            if (clientId != null) q = q.Where(f => f.ClientId == clientId);

            var factures = await q
                .Where(f => f.TotalTtc - f.TotalAvoirs - f.MontantRegle - f.RetenueRecue > 0)
                .Select(f => new
                {
                    f.Id, f.Numero, f.ClientId, ClientNom = f.Client != null ? f.Client.Nom : "", f.DateEcheance,
                    f.TotalTtc, f.TotalAvoirs, f.MontantRegle, f.RetenueRecue
                })
                .ToListAsync();

            var jour = aujourdhui.Date;
            var lignes = factures.Select(f =>
            {
                var retard = f.DateEcheance == null ? 0 : Math.Max(0, (jour - f.DateEcheance.Value.Date).Days);
                return new LigneEcheancier(f.Id, f.Numero, f.ClientId ?? 0, f.ClientNom, f.DateEcheance, f.TotalTtc, f.MontantRegle,
                    f.RetenueRecue, f.TotalTtc - f.TotalAvoirs - f.MontantRegle - f.RetenueRecue, retard, Tranche(retard), f.TotalAvoirs);
            })
            .OrderByDescending(l => l.JoursRetard)
            .ThenBy(l => l.DateEcheance ?? DateTime.MaxValue)
            .ThenBy(l => l.FactureId)
            .ToList();

            var totaux = Enum.GetValues<TrancheRetard>().ToDictionary(t => t, t => lignes.Where(l => l.Tranche == t).Sum(l => l.Reste));
            return new EcheancierResultat { Lignes = lignes, TotalParTranche = totaux };
        }
    }
}
