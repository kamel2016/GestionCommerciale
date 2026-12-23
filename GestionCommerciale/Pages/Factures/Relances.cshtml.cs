using GestionCommerciale.Services;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace GestionCommerciale.Pages.Factures
{
    /// <summary>S29 : clients ayant au moins une facture en retard, du plus ancien retard au plus récent.</summary>
    public class RelancesModel : PageModel
    {
        private readonly RelanceService _relances;
        public RelancesModel(RelanceService relances) => _relances = relances;

        public List<ClientARelancer> Clients { get; private set; } = new();
        public DateTime Aujourdhui { get; } = DateTime.Today;

        public async Task OnGetAsync() => Clients = await _relances.ListerAsync(Aujourdhui);
    }
}
