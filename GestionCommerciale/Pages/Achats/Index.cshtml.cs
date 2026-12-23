using GestionCommerciale.Data;
using GestionCommerciale.Models;
using GestionCommerciale.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;

namespace GestionCommerciale.Pages.Achats
{
    /// <summary>S36 : factures fournisseurs et dettes envers les fournisseurs.</summary>
    public class IndexModel : PageModel
    {
        private readonly ApplicationDbContext _db;
        private readonly FactureAchatService _service;
        public IndexModel(ApplicationDbContext db, FactureAchatService service) { _db = db; _service = service; }

        /// <summary>« apayer » (défaut), « toutes » ou « annulees ».</summary>
        [BindProperty(SupportsGet = true)] public string Vue { get; set; } = "apayer";
        [BindProperty(SupportsGet = true)] public int? FournisseurId { get; set; }

        public List<LigneDette> Dettes { get; private set; } = new();
        public List<FactureAchat> Factures { get; private set; } = new();
        public decimal TotalDu { get; private set; }
        public decimal TotalEchu { get; private set; }
        public decimal TotalSeptJours { get; private set; }
        public int BonsAFacturer { get; private set; }
        public SelectList Fournisseurs { get; private set; } = null!;

        public async Task OnGetAsync()
        {
            var toutes = await _service.DettesAsync();
            var aujourdhui = DateTime.Today;
            TotalDu = toutes.Sum(d => d.Reste);
            TotalEchu = toutes.Where(d => d.DateEcheance < aujourdhui).Sum(d => d.Reste);
            TotalSeptJours = toutes.Where(d => d.DateEcheance >= aujourdhui && d.DateEcheance <= aujourdhui.AddDays(7)).Sum(d => d.Reste);
            BonsAFacturer = await _db.BonsReception.CountAsync(b => b.Statut == Enums.StatutBonReception.Valide && b.FactureAchatId == null);
            Fournisseurs = new SelectList(await _db.Fournisseurs.AsNoTracking().OrderBy(f => f.Nom).Select(f => new { f.Id, f.Nom }).ToListAsync(), "Id", "Nom", FournisseurId);

            if (Vue == "apayer")
                Dettes = FournisseurId == null ? toutes : toutes.Where(d => d.FournisseurId == FournisseurId).ToList();
            else
            {
                var q = _db.FacturesAchat.AsNoTracking().Include(f => f.Fournisseur).AsQueryable();
                if (Vue == "annulees") q = q.Where(f => f.Statut == StatutFactureAchat.Annulee);
                if (FournisseurId != null) q = q.Where(f => f.FournisseurId == FournisseurId);
                Factures = await q.OrderByDescending(f => f.DateFacture).ThenByDescending(f => f.Id).Take(500).ToListAsync();
            }
        }
    }
}
