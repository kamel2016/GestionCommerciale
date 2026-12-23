using GestionCommerciale.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace GestionCommerciale.Pages.Stock
{
    /// <summary>S30 : inventaires validés (retrouvés par leurs ajustements de stock) et détail des écarts d'un inventaire.</summary>
    public class InventairesModel : PageModel
    {
        private readonly InventaireService _inventaire;
        public InventairesModel(InventaireService inventaire) => _inventaire = inventaire;

        [BindProperty(SupportsGet = true)] public string? Numero { get; set; }
        public List<InventairePasse> Historique { get; private set; } = new();
        public List<EcartInventaire> Detail { get; private set; } = new();

        public async Task<IActionResult> OnGetAsync()
        {
            Historique = await _inventaire.HistoriqueAsync();
            if (Numero != null)
            {
                Detail = await _inventaire.DetailAsync(Numero);
                if (Detail.Count == 0) return NotFound();
            }
            return Page();
        }
    }
}
