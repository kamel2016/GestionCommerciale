using GestionCommerciale.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace GestionCommerciale.Pages.Clients
{
    /// <summary>S34 : tarif d'un client pour la saisie des lignes (JSON). Sans client (prospect) : prix de vente et prix dégressifs.
    /// Le navigateur s'en sert pour préremplir ; le serveur recalcule toujours.</summary>
    public class TarifModel : PageModel
    {
        private readonly TarifService _tarifs;
        public TarifModel(TarifService tarifs) => _tarifs = tarifs;

        public async Task<IActionResult> OnGetAsync(int? id)
        {
            var t = await _tarifs.TarifAsync(id);
            var articles = t.PrixBase.Keys.ToDictionary(a => a.ToString(), a =>
            {
                var (prix, origine) = TarifService.PrixAvantPaliers(t, a);
                return new
                {
                    p = prix,
                    o = origine,
                    paliers = t.Paliers.TryGetValue(a, out var l) ? l.Select(x => new[] { x.QuantiteMin, x.PrixHT }).ToList() : null
                };
            });
            return new JsonResult(new { remise = t.Remise, grille = t.Grille, articles });
        }
    }
}
