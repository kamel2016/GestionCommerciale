using System.Globalization;
using GestionCommerciale.Data;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;

namespace GestionCommerciale.Services
{
    /// <summary>
    /// S20 : taux de TVA autorisés, tenus en paramètre (table TauxTva : 0, 7, 13 et 19 % à l'installation, modifiables par un
    /// administrateur dans Paramètres > Taux de TVA). Le taux d'un article doit être l'un des taux actifs.
    /// </summary>
    public static class TauxTvaService
    {
        /// <summary>Valeur d'un taux dans un formulaire : « 19 », « 5.5 » (point décimal, indépendant de la culture).</summary>
        public static string Valeur(decimal taux) => taux.ToString("0.##", CultureInfo.InvariantCulture);

        /// <summary>Affichage d'un taux : « 19 % », « 5,5 % ».</summary>
        public static string Libelle(decimal taux) => taux.ToString("0.##", CultureInfo.GetCultureInfo("fr-FR")) + " %";

        // Tri en mémoire : quelques lignes seulement, et SQLite (tests) ne trie pas sur un décimal.
        public static async Task<List<decimal>> TauxActifsAsync(ApplicationDbContext db, CancellationToken ct = default)
            => (await db.TauxTva.AsNoTracking().Where(t => t.Actif).Select(t => t.Taux).ToListAsync(ct)).OrderBy(t => t).ToList();

        /// <summary>Choix proposés pour un article : les taux actifs, plus son taux actuel s'il n'est plus actif (pour ne pas le perdre).</summary>
        public static async Task<List<SelectListItem>> ChoixAsync(ApplicationDbContext db, decimal? tauxActuel)
        {
            var actifs = (await db.TauxTva.AsNoTracking().Where(t => t.Actif).ToListAsync()).OrderBy(t => t.Taux).ToList();
            var choix = actifs.Select(t => new SelectListItem(t.Libelle, Valeur(t.Taux), t.Taux == tauxActuel)).ToList();
            if (tauxActuel.HasValue && actifs.All(t => t.Taux != tauxActuel.Value))
                choix.Add(new SelectListItem(Libelle(tauxActuel.Value) + " (taux désactivé)", Valeur(tauxActuel.Value), true));
            return choix;
        }

        /// <summary>
        /// Message d'erreur si le taux n'est pas autorisé, sinon null. Un article qui garde son taux actuel (même désactivé depuis)
        /// reste modifiable. Si aucun taux n'est actif, tout taux entre 0 et 100 est accepté (le contrôle de plage reste fait ailleurs).
        /// </summary>
        public static async Task<string?> ControlerAsync(ApplicationDbContext db, decimal taux, decimal? tauxActuel, CancellationToken ct = default)
        {
            var actifs = await TauxActifsAsync(db, ct);
            if (actifs.Count == 0 || actifs.Contains(taux) || taux == tauxActuel) return null;
            return $"Taux de TVA non autorisé ({Libelle(taux)}). Taux possibles : {string.Join(", ", actifs.Select(Libelle))} " +
                   "(liste tenue par un administrateur dans Paramètres > Taux de TVA).";
        }
    }
}
