using GestionCommerciale.Data;
using GestionCommerciale.Enums;
using GestionCommerciale.Models;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;

namespace GestionCommerciale.Pages.Fournisseurs
{
    /// <summary>S21 : vraie fiche fournisseur (remplace l'ancienne page factice qui affichait un faux client).</summary>
    public class DetailsModel : PageModel
    {
        private readonly ApplicationDbContext _db;
        public DetailsModel(ApplicationDbContext db) => _db = db;

        public Fournisseur Fournisseur { get; set; } = null!;
        public int NombreArticles { get; set; }
        public List<CommandeFournisseur> DernieresCommandes { get; set; } = new();
        public List<BonReception> DernieresReceptions { get; set; } = new();
        public int CommandesEnCours { get; set; }
        /// <summary>Total TTC des réceptions validées (montants au millime).</summary>
        public decimal TotalReceptionsValidees { get; set; }

        public async Task<IActionResult> OnGetAsync(int? id)
        {
            if (id == null) return NotFound();
            var f = await _db.Fournisseurs.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id);
            if (f == null) return NotFound();
            Fournisseur = f;

            NombreArticles = await _db.Articles.CountAsync(a => a.FournisseurId == f.Id);
            DernieresCommandes = await _db.CommandesFournisseur.AsNoTracking().Where(c => c.FournisseurId == f.Id)
                .OrderByDescending(c => c.DateCommande).ThenByDescending(c => c.Id).Take(10).ToListAsync();
            CommandesEnCours = await _db.CommandesFournisseur.CountAsync(c => c.FournisseurId == f.Id
                && (c.Statut == StatutCommande.EnAttente || c.Statut == StatutCommande.Confirmee || c.Statut == StatutCommande.EnPreparation));
            DernieresReceptions = await _db.BonsReception.AsNoTracking().Where(b => b.FournisseurId == f.Id)
                .OrderByDescending(b => b.DateReception).ThenByDescending(b => b.Id).Take(10).ToListAsync();
            // Somme en mémoire : SQLite (tests) ne sait pas additionner des décimaux côté base.
            TotalReceptionsValidees = (await _db.BonsReception.AsNoTracking()
                .Where(b => b.FournisseurId == f.Id && (b.Statut == StatutBonReception.Valide || b.Statut == StatutBonReception.Liquide))
                .Select(b => b.MontantTTC).ToListAsync()).Sum();
            // S36 : dette envers le fournisseur
            ResteAPayer = (await _db.FacturesAchat.AsNoTracking()
                .Where(x => x.FournisseurId == f.Id && x.Statut == Models.StatutFactureAchat.Enregistree)
                .Select(x => new { x.NetAPayer, x.MontantPaye }).ToListAsync()).Sum(x => Math.Max(0, x.NetAPayer - x.MontantPaye));
            BonsAFacturer = await _db.BonsReception.CountAsync(b => b.FournisseurId == f.Id && b.Statut == StatutBonReception.Valide && b.FactureAchatId == null);
            return Page();
        }

        public decimal ResteAPayer { get; private set; }
        public int BonsAFacturer { get; private set; }
    }
}
