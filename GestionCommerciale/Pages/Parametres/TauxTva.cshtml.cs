using System.Globalization;
using GestionCommerciale.Data;
using GestionCommerciale.Models;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;

namespace GestionCommerciale.Pages.Parametres
{
    /// <summary>
    /// S20 : taux de TVA proposés pour les articles (réservé aux administrateurs, comme tout le dossier Paramètres).
    /// Un taux n'est jamais supprimé (des articles et des documents peuvent l'utiliser) : il est désactivé.
    /// </summary>
    public class TauxTvaModel : PageModel
    {
        private readonly ApplicationDbContext _db;
        public TauxTvaModel(ApplicationDbContext db) => _db = db;

        public List<TauxTva> Taux { get; set; } = new();
        public Dictionary<decimal, int> ArticlesParTaux { get; set; } = new();

        [BindProperty] public string? NouveauTaux { get; set; }
        [BindProperty] public string? NouveauLibelle { get; set; }
        public string? Erreur { get; set; }

        public async Task OnGetAsync() => await ChargerAsync();

        public async Task<IActionResult> OnPostAjouterAsync()
        {
            // Saisie acceptée avec une virgule ou un point : « 5,5 » ou « 5.5 ».
            var texte = (NouveauTaux ?? "").Trim().Replace(" ", "").Replace("%", "").Replace(',', '.');
            if (!decimal.TryParse(texte, NumberStyles.Number, CultureInfo.InvariantCulture, out var taux))
                Erreur = "Saisissez le taux en nombre, par exemple 19 ou 5,5.";
            else if (taux < 0 || taux > 100)
                Erreur = "Le taux doit être compris entre 0 et 100.";
            else if (decimal.Round(taux, 2) != taux)
                Erreur = "Le taux accepte au plus 2 décimales.";
            else if (await _db.TauxTva.AnyAsync(t => t.Taux == taux))
                Erreur = "Ce taux existe déjà : réactivez-le dans la liste si besoin.";
            else
            {
                var libelle = string.IsNullOrWhiteSpace(NouveauLibelle)
                    ? (taux == 0 ? "Exonéré (0 %)" : "TVA " + Services.TauxTvaService.Libelle(taux))
                    : NouveauLibelle.Trim();
                if (libelle.Length > 50)
                    Erreur = "Le libellé ne doit pas dépasser 50 caractères.";
                else
                {
                    _db.TauxTva.Add(new TauxTva { Taux = taux, Libelle = libelle, Actif = true });
                    await _db.SaveChangesAsync();
                    TempData["Succes"] = $"Taux {Services.TauxTvaService.Libelle(taux)} ajouté.";
                    return RedirectToPage();
                }
            }
            await ChargerAsync();
            return Page();
        }

        public async Task<IActionResult> OnPostBasculerAsync(int id)
        {
            var t = await _db.TauxTva.FindAsync(id);
            if (t == null) return NotFound();
            if (t.Actif && await _db.TauxTva.CountAsync(x => x.Actif) == 1)
            {
                TempData["Erreur"] = "Au moins un taux doit rester actif.";
                return RedirectToPage();
            }
            t.Actif = !t.Actif;
            await _db.SaveChangesAsync();
            TempData["Succes"] = $"Taux {Services.TauxTvaService.Libelle(t.Taux)} {(t.Actif ? "réactivé" : "désactivé")}.";
            return RedirectToPage();
        }

        private async Task ChargerAsync()
        {
            Taux = (await _db.TauxTva.AsNoTracking().ToListAsync()).OrderBy(t => t.Taux).ToList();
            ArticlesParTaux = (await _db.Articles.AsNoTracking().Select(a => a.TauxTVA).ToListAsync())
                .GroupBy(x => x).ToDictionary(g => g.Key, g => g.Count());
        }
    }
}
