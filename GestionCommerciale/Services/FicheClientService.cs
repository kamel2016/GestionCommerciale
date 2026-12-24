using GestionCommerciale.Data;
using GestionCommerciale.Models;
using GestionCommerciale.Enums;
using Microsoft.EntityFrameworkCore;

namespace GestionCommerciale.Services
{
    public sealed record DocumentResume(int Id, string Numero, DateTime Date, string Statut, string ClasseStatut, decimal Montant,
                                        decimal? Reste = null, DateTime? Echeance = null, bool EnRetard = false);

    /// <summary>S58 : tout ce qu'il faut savoir d'un client sur une page.</summary>
    public sealed record VueClient(
        decimal ChiffreAffairesAnnee, decimal ChiffreAffairesAnneePrecedente, int Annee,
        decimal ResteAPayer, decimal EnRetard, int FacturesEnRetard, int JoursRetardMax,
        DateTime? DerniereCommande, decimal PanierMoyen,
        LigneRistourne? Ristourne,
        IReadOnlyList<DocumentResume> Factures, IReadOnlyList<DocumentResume> Devis,
        IReadOnlyList<DocumentResume> Avoirs, IReadOnlyList<DocumentResume> Retours,
        IReadOnlyList<(DateTime Mois, decimal Ht)> VentesParMois)
    {
        /// <summary>Évolution du chiffre d'affaires sur l'année précédente à la même date (null sans base de comparaison).</summary>
        public decimal? Evolution { get; init; }
    }

    public class FicheClientService
    {
        private readonly ApplicationDbContext _db;
        public FicheClientService(ApplicationDbContext db) => _db = db;

        public async Task<VueClient> VueAsync(int clientId, DateTime aujourdhui)
        {
            aujourdhui = aujourdhui.Date;
            var annee = aujourdhui.Year;
            var debutPrec = new DateTime(annee - 1, 1, 1);

            var factures = await _db.Factures.AsNoTracking()
                .Where(f => f.ClientId == clientId && f.Statut != StatutFacture.Brouillon)
                .Select(f => new { f.Id, f.Numero, f.Date, f.Statut, f.TotalHt, f.TotalTtc, f.TotalAvoirs, f.MontantRegle, f.RetenueRecue, f.DateEcheance })
                .ToListAsync();
            var validees = factures.Where(f => f.Statut == StatutFacture.Validee).ToList();
            var avoirs = await _db.Avoirs.AsNoTracking()
                .Where(a => (a.ClientId ?? a.Facture.ClientId) == clientId && a.Statut != StatutAvoir.Brouillon)
                .Select(a => new { a.Id, a.Numero, a.Date, a.Statut, a.TotalHt, a.TotalTtc }).ToListAsync();
            var avoirsValides = avoirs.Where(a => a.Statut == StatutAvoir.Valide).ToList();

            decimal Ca(DateTime du, DateTime au) =>
                validees.Where(f => f.Date >= du && f.Date < au).Sum(f => f.TotalHt) - avoirsValides.Where(a => a.Date >= du && a.Date < au).Sum(a => a.TotalHt);
            var debut = new DateTime(annee, 1, 1);
            var caAnnee = Ca(debut, aujourdhui.AddDays(1));
            var caPrec = Ca(debutPrec, debut);
            var caPrecMemeDate = Ca(debutPrec, aujourdhui.AddYears(-1).AddDays(1));

            static decimal Reste(decimal ttc, decimal av, decimal regle, decimal ret) => Math.Max(0, ttc - av - regle - ret);
            var ouvertes = validees.Select(f => (f, Reste: Reste(f.TotalTtc, f.TotalAvoirs, f.MontantRegle, f.RetenueRecue))).Where(x => x.Reste > 0).ToList();
            var retard = ouvertes.Where(x => x.f.DateEcheance is DateTime e && e < aujourdhui).ToList();

            var commandes = await _db.CommandesClient.AsNoTracking()
                .Where(c => c.ClientId == clientId && c.Statut != StatutCommande.Annulee)
                .Select(c => new { c.DateCommande, c.MontantTTC }).ToListAsync();

            var ristourne = (await new RistourneService(_db).ListerAsync(annee)).FirstOrDefault(l => l.ClientId == clientId);

            var devis = await _db.Devis.AsNoTracking().Where(d => d.ClientId == clientId)
                .OrderByDescending(d => d.DateDevis).ThenByDescending(d => d.Id).Take(5)
                .Select(d => new { d.Id, d.Numero, d.Version, d.DateDevis, d.Statut, d.MontantTTC }).ToListAsync();
            var retours = await _db.RetoursClients.AsNoTracking().Where(r => r.ClientId == clientId && r.Statut != StatutRetour.Annule)
                .OrderByDescending(r => r.Date).ThenByDescending(r => r.Id).Take(5)
                .Select(r => new { r.Id, r.Numero, r.Date, r.Statut, Valeur = r.Lignes.Sum(l => l.ValeurHt) }).ToListAsync();

            var mois0 = new DateTime(annee, aujourdhui.Month, 1).AddMonths(-11);
            var ventes = Enumerable.Range(0, 12).Select(i => mois0.AddMonths(i)).Select(m => (m, Ca(m, m.AddMonths(1)))).ToList();

            static string LibelleFacture(StatutFacture statut, decimal du, decimal reste, bool enRetard) =>
                statut == Enums.StatutFacture.Annulee ? "Annulée" : reste <= 0 ? "Réglée" : enRetard ? "En retard" : reste < du ? "Partiellement réglée" : "À régler";
            string Classe(string s) => s switch { "Réglée" => "statut statut-ok", "Annulée" => "statut statut-annule", "En retard" => "statut statut-annule", "Partiellement réglée" => "statut statut-attente", _ => "statut statut-info" };

            var dernieresFactures = factures.OrderByDescending(f => f.Date).ThenByDescending(f => f.Id).Take(8).Select(f =>
            {
                var reste = f.Statut == Enums.StatutFacture.Validee ? Reste(f.TotalTtc, f.TotalAvoirs, f.MontantRegle, f.RetenueRecue) : 0;
                var enRetard = reste > 0 && f.DateEcheance is DateTime e && e < aujourdhui;
                var s = LibelleFacture(f.Statut, f.TotalTtc - f.TotalAvoirs, reste, enRetard);
                return new DocumentResume(f.Id, f.Numero ?? "", f.Date, s, Classe(s), f.TotalTtc, reste, f.DateEcheance, enRetard);
            }).ToList();

            return new VueClient(caAnnee, caPrec, annee,
                ouvertes.Sum(x => x.Reste), retard.Sum(x => x.Reste), retard.Count,
                retard.Count == 0 ? 0 : retard.Max(x => (aujourdhui - x.f.DateEcheance!.Value).Days),
                commandes.Count == 0 ? null : commandes.Max(c => c.DateCommande),
                commandes.Count == 0 ? 0 : Math.Round(commandes.Average(c => c.MontantTTC), 3),
                ristourne,
                dernieresFactures,
                devis.Select(d => new DocumentResume(d.Id, d.Version > 1 ? $"{d.Numero}-V{d.Version}" : d.Numero, d.DateDevis,
                    Helpers.LibelleEnum.Libelle(d.Statut), d.Statut == StatutDevis.Accepte ? "statut statut-ok" : d.Statut is StatutDevis.Refuse or StatutDevis.Expire or StatutDevis.Remplace ? "statut statut-neutre" : "statut statut-info", d.MontantTTC)).ToList(),
                avoirs.OrderByDescending(a => a.Date).ThenByDescending(a => a.Id).Take(5).Select(a => new DocumentResume(a.Id, a.Numero ?? "", a.Date,
                    Helpers.LibelleEnum.Libelle(a.Statut), a.Statut == StatutAvoir.Valide ? "statut statut-ok" : "statut statut-neutre", a.TotalTtc)).ToList(),
                retours.Select(r => new DocumentResume(r.Id, r.Numero ?? "Brouillon", r.Date, Helpers.LibelleEnum.Libelle(r.Statut),
                    r.Statut == StatutRetour.Valide ? "statut statut-ok" : "statut statut-attente", r.Valeur)).ToList(),
                ventes)
            {
                Evolution = caPrecMemeDate > 0 ? Math.Round((caAnnee - caPrecMemeDate) / caPrecMemeDate * 100, 1) : null
            };
        }
    }
}
