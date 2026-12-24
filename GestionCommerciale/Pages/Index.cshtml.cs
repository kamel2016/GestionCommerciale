using GestionCommerciale.Data;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;
using System;

namespace GestionCommerciale.Pages
{
    public class IndexModel : PageModel
    {
        private readonly ApplicationDbContext _context;
        private readonly Services.TachesDuJourService? _taches;
        private readonly Services.DemarrageService? _demarrage;

        public IndexModel(ApplicationDbContext context, Services.TachesDuJourService? taches = null, Services.DemarrageService? demarrage = null)
        {
            _context = context;
            _taches = taches;
            _demarrage = demarrage;
        }

        /// <summary>S56 : assistant de démarrage, pour l'administrateur tant que la mise en place n'est pas finie.</summary>
        public Services.EtatDemarrage? Demarrage { get; set; }

        /// <summary>S50 : actions du jour, selon le profil connecté.</summary>
        public List<Services.TacheDuJour> Taches { get; set; } = new();

        public int TotalSuppliers { get; set; }
        /// <summary>Commandes fournisseur ni soldées ni annulées (en attente ou confirmées, S20).</summary>
        public int OrdersInProgress { get; set; }
        public int GoodsReceiptsToday { get; set; }
        /// <summary>S24 : commandes clients ni livrées ni annulées.</summary>
        public int CommandesClientsEnCours { get; set; }

        // S31 : indicateurs de ventes et de stock.
        /// <summary>Facturé HT du mois en cours : factures validées moins avoirs validés, à leur date (même règle que le rapport des ventes).</summary>
        public decimal FactureHtMois { get; set; }
        public decimal MontantEnRetard { get; set; }
        public int FacturesEnRetard { get; set; }
        public int DevisEnAttente { get; set; }
        public int ArticlesSousSeuil { get; set; }
        /// <summary>Facturé HT net des 6 derniers mois (mois en cours compris), du plus ancien au plus récent.</summary>
        public List<(DateTime Mois, decimal Ht)> VentesParMois { get; set; } = new();

        /// <summary>S24 : l'accueil ne montre que les modules que le profil connecté peut ouvrir.</summary>
        public bool VoitAchats { get; set; }
        public bool VoitVentes { get; set; }

        /// <summary>Vrai tant qu'aucun paramètre de société n'a été enregistré (bandeau d'avertissement).</summary>
        public bool ParametresNonRenseignes { get; set; }

        public async Task OnGetAsync()
        {
            ParametresNonRenseignes = !((await _context.ParametresSociete.FirstOrDefaultAsync())?.EstCompletPourFacturer() ?? false);
            var utilisateur = HttpContext?.User; // absent seulement quand la page est construite hors requête (tests)
            VoitAchats = utilisateur != null && (utilisateur.IsInRole(Securite.Roles.Admin) || utilisateur.IsInRole(Securite.Roles.Stock));
            VoitVentes = utilisateur != null && (utilisateur.IsInRole(Securite.Roles.Admin) || utilisateur.IsInRole(Securite.Roles.Vente));
            if (_demarrage != null && utilisateur?.IsInRole(Securite.Roles.Admin) == true)
            {
                var etat = await _demarrage.EtatAsync();
                if (etat.AfficherSurAccueil) Demarrage = etat;
            }
            if (_taches != null && utilisateur != null)
            {
                bool Role(params string[] r) => r.Any(utilisateur.IsInRole);
                Taches = await _taches.ListerAsync(DateTime.Today, new Services.ProfilTaches(
                    Ventes: VoitVentes, Stock: VoitAchats,
                    Livraisons: Role(Securite.Roles.Admin, Securite.Roles.Vente, Securite.Roles.Stock),
                    Admin: Role(Securite.Roles.Admin)));
            }
            if (VoitAchats)
            {
                TotalSuppliers = await _context.Fournisseurs.CountAsync();
                OrdersInProgress = await _context.CommandesFournisseur
                    .CountAsync(c => c.Statut == Enums.StatutCommande.EnAttente || c.Statut == Enums.StatutCommande.Confirmee);
                var aujourdhui = DateTime.Today;
                GoodsReceiptsToday = await _context.BonsReception
                    .CountAsync(r => r.DateReception >= aujourdhui && r.DateReception < aujourdhui.AddDays(1));
            }
            if (VoitAchats)
                ArticlesSousSeuil = await _context.Articles.CountAsync(a => a.Quantite <= a.StockMin);   // règle de « À réapprovisionner »
            if (VoitVentes)
            {
                CommandesClientsEnCours = await _context.CommandesClient
                    .CountAsync(c => c.Statut != Enums.StatutCommande.Livree && c.Statut != Enums.StatutCommande.Annulee);
                DevisEnAttente = await _context.Devis.CountAsync(d => d.Statut == Enums.StatutDevis.Envoye);

                var moisCourant = new DateTime(DateTime.Today.Year, DateTime.Today.Month, 1);
                var debut = moisCourant.AddMonths(-5);
                var factures = await _context.Factures.AsNoTracking()
                    .Where(f => f.Statut == Enums.StatutFacture.Validee && f.Date >= debut)
                    .GroupBy(f => new { f.Date.Year, f.Date.Month }).Select(g => new { g.Key.Year, g.Key.Month, Ht = g.Sum(f => f.TotalHt) }).ToListAsync();
                var avoirs = await _context.Avoirs.AsNoTracking()
                    .Where(a => a.Statut == Enums.StatutAvoir.Valide && a.Date >= debut)
                    .GroupBy(a => new { a.Date.Year, a.Date.Month }).Select(g => new { g.Key.Year, g.Key.Month, Ht = g.Sum(a => a.TotalHt) }).ToListAsync();
                VentesParMois = Enumerable.Range(0, 6).Select(i => debut.AddMonths(i)).Select(m => (m,
                        factures.Where(x => x.Year == m.Year && x.Month == m.Month).Sum(x => x.Ht)
                        - avoirs.Where(x => x.Year == m.Year && x.Month == m.Month).Sum(x => x.Ht))).ToList();
                FactureHtMois = VentesParMois[^1].Ht;

                var echeancier = await new Services.EcheancierService(_context).ListerAsync(DateTime.Today);
                MontantEnRetard = echeancier.TotalEnRetard;
                FacturesEnRetard = echeancier.Lignes.Count(l => l.JoursRetard > 0);
            }
        }
    }
}