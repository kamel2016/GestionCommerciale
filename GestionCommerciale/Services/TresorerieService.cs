using GestionCommerciale.Data;
using GestionCommerciale.Enums;
using GestionCommerciale.Models;
using GestionCommerciale.Models.Enums;
using Microsoft.EntityFrameworkCore;

namespace GestionCommerciale.Services
{
    public enum SensFlux { Entree = 1, Sortie = 2 }

    public enum NatureFlux
    {
        FactureClient = 1,      // reste dû d'une facture client
        EffetClient = 2,        // chèque ou traite reçu, pas encore encaissé
        FactureFournisseur = 3, // reste à payer d'une facture fournisseur
        EffetFournisseur = 4    // chèque ou traite remis au fournisseur, pas encore débité
    }

    /// <summary>Un montant attendu à une date : d'où il vient, à qui, et s'il est déjà en retard.</summary>
    public sealed record FluxPrevu(DateTime Date, SensFlux Sens, NatureFlux Nature, decimal Montant, string Tiers, string Libelle, string? Lien, bool EnRetard);

    public sealed record SemaineTresorerie(DateTime Debut, decimal FacturesClients, decimal EffetsClients, decimal FacturesFournisseurs, decimal EffetsFournisseurs, decimal Solde)
    {
        public decimal Entrees => FacturesClients + EffetsClients;
        public decimal Sorties => FacturesFournisseurs + EffetsFournisseurs;
        public decimal Net => Entrees - Sorties;
    }

    public sealed class PrevisionTresorerie
    {
        public DateTime Debut { get; init; }
        public decimal SoldeDepart { get; init; }
        public List<SemaineTresorerie> Semaines { get; init; } = new();
        public List<FluxPrevu> Flux { get; init; } = new();
        /// <summary>Retards non comptés dans les semaines (si l'option « compter les retards » est décochée).</summary>
        public decimal RetardsClients { get; init; }
        public decimal RetardsFournisseurs { get; init; }
        public bool RetardsComptes { get; init; }
        /// <summary>Montants attendus après l'horizon.</summary>
        public decimal EntreesApres { get; init; }
        public decimal SortiesApres { get; init; }
        public decimal SoldeFinal => Semaines.Count == 0 ? SoldeDepart : Semaines[^1].Solde;
        public SemaineTresorerie? PremiereSemaineNegative => Semaines.FirstOrDefault(s => s.Solde < 0);
    }

    /// <summary>
    /// S48 : trésorerie prévisionnelle par semaine (du lundi au dimanche), à partir de ce que l'application connaît :
    /// entrées = reste dû des factures clients validées (à leur échéance, ou à leur date sans échéance) + chèques et traites
    /// reçus non encaissés (à leur échéance, ou tout de suite s'ils sont sans échéance) ; sorties = reste à payer des factures
    /// fournisseurs (à leur échéance) + chèques et traites remis aux fournisseurs dont l'échéance n'est pas passée. Ce qui est
    /// déjà en retard est montré à part et compté la première semaine seulement si on le demande. Le solde de départ
    /// (banque + caisse) n'est pas connu de l'application : il est saisi. Lecture seule.
    /// </summary>
    public class TresorerieService
    {
        private readonly ApplicationDbContext _db;
        public TresorerieService(ApplicationDbContext db) => _db = db;

        public static DateTime Lundi(DateTime jour) => jour.Date.AddDays(-(((int)jour.DayOfWeek + 6) % 7));

        public async Task<List<FluxPrevu>> FluxAsync(DateTime aujourdhui)
        {
            var jour = aujourdhui.Date;
            var flux = new List<FluxPrevu>();

            var factures = await _db.Factures.AsNoTracking().Where(f => f.Statut == StatutFacture.Validee && f.TotalTtc - f.TotalAvoirs - f.MontantRegle - f.RetenueRecue > 0)
                .Select(f => new { f.Id, f.Numero, f.Date, f.DateEcheance, Client = f.Client != null ? f.Client.Nom : "", Reste = f.TotalTtc - f.TotalAvoirs - f.MontantRegle - f.RetenueRecue })
                .ToListAsync();
            foreach (var f in factures)
            {
                var date = (f.DateEcheance ?? f.Date).Date;
                flux.Add(new FluxPrevu(date, SensFlux.Entree, NatureFlux.FactureClient, f.Reste, f.Client, "Facture " + f.Numero, $"/Factures/Details/{f.Id}", date < jour));
            }

            var effets = await _db.Reglements.AsNoTracking()
                .Where(r => !r.Annule && !r.Impaye && (r.Mode == ModeReglement.Cheque || r.Mode == ModeReglement.Traite)
                            && (r.Etat == EtatEffet.EnPortefeuille || r.Etat == EtatEffet.Remis))
                .Select(r => new { r.Id, r.FactureId, r.Mode, r.Reference, r.Montant, r.DateEcheance, Client = r.Facture.Client != null ? r.Facture.Client.Nom : "" })
                .ToListAsync();
            foreach (var r in effets)
            {
                var date = r.DateEcheance?.Date ?? jour;
                if (date < jour) date = jour;     // échu mais pas encore encaissé : attendu tout de suite (pas un retard du client)
                flux.Add(new FluxPrevu(date, SensFlux.Entree, NatureFlux.EffetClient, r.Montant, r.Client,
                    (r.Mode == ModeReglement.Cheque ? "Chèque " : "Traite ") + r.Reference, $"/Factures/Details/{r.FactureId}", false));
            }

            var achats = await _db.FacturesAchat.AsNoTracking().Where(f => f.Statut == StatutFactureAchat.Enregistree && f.NetAPayer - f.MontantPaye > 0)
                .Select(f => new { f.Id, f.Numero, f.ReferenceFournisseur, f.DateEcheance, Fournisseur = f.Fournisseur.Nom, Reste = f.NetAPayer - f.MontantPaye })
                .ToListAsync();
            foreach (var f in achats)
                flux.Add(new FluxPrevu(f.DateEcheance.Date, SensFlux.Sortie, NatureFlux.FactureFournisseur, f.Reste, f.Fournisseur,
                    "Facture " + (string.IsNullOrEmpty(f.ReferenceFournisseur) ? f.Numero : f.ReferenceFournisseur), $"/Achats/Facture/{f.Id}", f.DateEcheance.Date < jour));

            var emis = await _db.PaiementsFournisseur.AsNoTracking()
                .Where(p => !p.Annule && (p.Mode == ModeReglement.Cheque || p.Mode == ModeReglement.Traite) && p.DateEcheance != null && p.DateEcheance >= jour)
                .Select(p => new { p.FactureAchatId, p.Mode, p.Reference, p.Montant, p.DateEcheance, Fournisseur = p.FactureAchat.Fournisseur.Nom })
                .ToListAsync();
            foreach (var p in emis)
                flux.Add(new FluxPrevu(p.DateEcheance!.Value.Date, SensFlux.Sortie, NatureFlux.EffetFournisseur, p.Montant, p.Fournisseur,
                    (p.Mode == ModeReglement.Cheque ? "Chèque émis " : "Traite émise ") + p.Reference, $"/Achats/Facture/{p.FactureAchatId}", false));

            return flux.OrderBy(f => f.Date).ThenBy(f => f.Sens).ToList();
        }

        public async Task<PrevisionTresorerie> PrevoirAsync(DateTime aujourdhui, decimal soldeDepart, int semaines, bool compterRetards)
            => Calculer(await FluxAsync(aujourdhui), aujourdhui, soldeDepart, semaines, compterRetards);

        /// <summary>Regroupe les flux par semaine et cumule le solde (calcul pur, testable sans base).</summary>
        public static PrevisionTresorerie Calculer(List<FluxPrevu> flux, DateTime aujourdhui, decimal soldeDepart, int semaines, bool compterRetards)
        {
            semaines = Math.Clamp(semaines, 1, 52);
            var debut = Lundi(aujourdhui);
            var fin = debut.AddDays(7 * semaines);
            var liste = new List<SemaineTresorerie>();
            var solde = soldeDepart;
            for (var i = 0; i < semaines; i++)
            {
                var d = debut.AddDays(7 * i);
                var dedans = flux.Where(f => (f.EnRetard ? (compterRetards && i == 0) : f.Date >= d && f.Date < d.AddDays(7))
                                          || (!f.EnRetard && i == 0 && f.Date < d)).ToList();
                decimal S(NatureFlux n) => dedans.Where(f => f.Nature == n).Sum(f => f.Montant);
                var s = new SemaineTresorerie(d, S(NatureFlux.FactureClient), S(NatureFlux.EffetClient), S(NatureFlux.FactureFournisseur), S(NatureFlux.EffetFournisseur), 0m);
                solde += s.Net;
                liste.Add(s with { Solde = solde });
            }
            return new PrevisionTresorerie
            {
                Debut = debut, SoldeDepart = soldeDepart, Semaines = liste, Flux = flux, RetardsComptes = compterRetards,
                RetardsClients = flux.Where(f => f.EnRetard && f.Sens == SensFlux.Entree).Sum(f => f.Montant),
                RetardsFournisseurs = flux.Where(f => f.EnRetard && f.Sens == SensFlux.Sortie).Sum(f => f.Montant),
                EntreesApres = flux.Where(f => !f.EnRetard && f.Sens == SensFlux.Entree && f.Date >= fin).Sum(f => f.Montant),
                SortiesApres = flux.Where(f => !f.EnRetard && f.Sens == SensFlux.Sortie && f.Date >= fin).Sum(f => f.Montant)
            };
        }
    }
}
