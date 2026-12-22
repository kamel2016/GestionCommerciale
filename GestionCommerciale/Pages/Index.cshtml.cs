using GestionCommerciale.Data;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;
using System;

namespace GestionCommerciale.Pages
{
    public class IndexModel : PageModel
    {
        private readonly ApplicationDbContext _context;

        public IndexModel(ApplicationDbContext context)
        {
            _context = context;
        }

        public int TotalSuppliers { get; set; }
        /// <summary>Commandes fournisseur ni soldées ni annulées (en attente ou confirmées, S20).</summary>
        public int OrdersInProgress { get; set; }
        public int GoodsReceiptsToday { get; set; }
        /// <summary>S24 : commandes clients ni livrées ni annulées.</summary>
        public int CommandesClientsEnCours { get; set; }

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
            if (VoitAchats)
            {
                TotalSuppliers = await _context.Fournisseurs.CountAsync();
                OrdersInProgress = await _context.CommandesFournisseur
                    .CountAsync(c => c.Statut == Enums.StatutCommande.EnAttente || c.Statut == Enums.StatutCommande.Confirmee);
                var aujourdhui = DateTime.Today;
                GoodsReceiptsToday = await _context.BonsReception
                    .CountAsync(r => r.DateReception >= aujourdhui && r.DateReception < aujourdhui.AddDays(1));
            }
            if (VoitVentes)
                CommandesClientsEnCours = await _context.CommandesClient
                    .CountAsync(c => c.Statut != Enums.StatutCommande.Livree && c.Statut != Enums.StatutCommande.Annulee);
        }
    }
}