using GestionCommerciale.Securite;
using GestionCommerciale.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace GestionCommerciale.Pages.Rapports
{
    public enum TypeRapport { Ventes, Tva, Retenues, Balance, Stock }

    /// <summary>Droits par rapport : Vente voit les ventes et la balance, Stock voit le stock, TVA et retenues sont réservées à l'Admin.</summary>
    public class IndexModel : PageModel
    {
        private static readonly Dictionary<TypeRapport, (string Libelle, string[] Roles, bool Periode)> Definitions = new()
        {
            [TypeRapport.Ventes] = ("Ventes", new[] { Roles.Admin, Roles.Vente }, true),
            [TypeRapport.Tva] = ("TVA collectée", new[] { Roles.Admin }, true),
            [TypeRapport.Retenues] = ("Retenues à la source", new[] { Roles.Admin }, true),
            [TypeRapport.Balance] = ("Balance âgée", new[] { Roles.Admin, Roles.Vente }, false),
            [TypeRapport.Stock] = ("Stock valorisé", new[] { Roles.Admin, Roles.Stock }, false)
        };

        private readonly RapportService _rapports;
        public IndexModel(RapportService rapports) => _rapports = rapports;

        [BindProperty(SupportsGet = true)] public TypeRapport? Type { get; set; }
        [BindProperty(SupportsGet = true)] public DateTime? Du { get; set; }
        [BindProperty(SupportsGet = true)] public DateTime? Au { get; set; }

        public Rapport? Rapport { get; set; }
        public bool AvecPeriode => Type != null && Definitions[Type.Value].Periode;
        public IEnumerable<(TypeRapport Type, string Libelle)> Autorises
            => Definitions.Where(d => d.Value.Roles.Any(User.IsInRole)).Select(d => (d.Key, d.Value.Libelle));

        public async Task<IActionResult> OnGetAsync()
        {
            if (Type == null) return Page();
            if (!EstAutorise()) return Forbid();
            Rapport = await ConstruireAsync();
            return Page();
        }

        public async Task<IActionResult> OnGetExcelAsync()
        {
            if (Type == null) return RedirectToPage();
            if (!EstAutorise()) return Forbid();
            var rapport = await ConstruireAsync();
            return File(RapportService.Excel(rapport), "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
                $"{Type.Value.ToString().ToLower()}_{DateTime.Today:yyyy-MM-dd}.xlsx");
        }

        private bool EstAutorise() => Definitions.TryGetValue(Type!.Value, out var d) && d.Roles.Any(User.IsInRole);

        private Task<Rapport> ConstruireAsync()
        {
            Du ??= new DateTime(DateTime.Today.Year, DateTime.Today.Month, 1);
            Au ??= DateTime.Today;
            return Type!.Value switch
            {
                TypeRapport.Ventes => _rapports.VentesAsync(Du.Value, Au.Value),
                TypeRapport.Tva => _rapports.TvaAsync(Du.Value, Au.Value),
                TypeRapport.Retenues => _rapports.RetenuesAsync(Du.Value, Au.Value),
                TypeRapport.Balance => _rapports.BalanceAgeeAsync(DateTime.Today),
                _ => _rapports.StockAsync()
            };
        }
    }
}
