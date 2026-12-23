using System.Text.Json;
using GestionCommerciale.Data;
using Microsoft.EntityFrameworkCore;

namespace GestionCommerciale.Services
{
    /// <summary>
    /// S37 : saisie au carton. Le stock, les prix et les documents restent à la pièce ; le carton n'est qu'une aide de saisie
    /// (N cartons → N × pièces par carton) et d'affichage (« soit 3 cartons + 4 pièces »).
    /// </summary>
    public class ConditionnementService
    {
        private readonly ApplicationDbContext _db;
        public ConditionnementService(ApplicationDbContext db) => _db = db;

        /// <summary>{ idArticle: pièces par carton } en JSON, ou null si la saisie au carton est désactivée.</summary>
        public async Task<string?> CartonsJsonAsync()
        {
            if (!await _db.ParametresSociete.AsNoTracking().Select(p => p.VenteAuCartonActive).FirstOrDefaultAsync()) return null;
            var map = await _db.Articles.AsNoTracking().Where(a => a.PiecesParCarton != null && a.PiecesParCarton > 1)
                .ToDictionaryAsync(a => a.ID.ToString(), a => a.PiecesParCarton!.Value);
            return JsonSerializer.Serialize(map);
        }

        /// <summary>« 3 cartons + 4 pièces » (vide si l'article n'a pas de carton ou moins d'un carton).</summary>
        public static string EnCartons(int pieces, int? parCarton)
        {
            if (parCarton is not > 1 || pieces < parCarton) return string.Empty;
            var c = pieces / parCarton.Value; var r = pieces % parCarton.Value;
            return $"{c} carton{(c > 1 ? "s" : "")}" + (r > 0 ? $" + {r} pièce{(r > 1 ? "s" : "")}" : "");
        }
    }
}
