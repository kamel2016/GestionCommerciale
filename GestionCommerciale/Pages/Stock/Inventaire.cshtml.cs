using System.Text.Json;
using GestionCommerciale.Data;
using GestionCommerciale.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;

namespace GestionCommerciale.Pages.Stock
{
    /// <summary>S30 : saisie de l'inventaire (tout le stock ou une catégorie) et feuille de comptage à imprimer.</summary>
    public class InventaireModel : PageModel
    {
        private readonly InventaireService _inventaire;
        private readonly ApplicationDbContext _db;
        public InventaireModel(InventaireService inventaire, ApplicationDbContext db) { _inventaire = inventaire; _db = db; }

        [BindProperty(SupportsGet = true)] public int? Categorie { get; set; }
        /// <summary>S37 : dépôt compté (null : tout le stock).</summary>
        [BindProperty(SupportsGet = true)] public int? Depot { get; set; }
        /// <summary>Comptages envoyés par le navigateur, en JSON : [{ "a": articleId, "t": stock affiché, "c": compté }].
        /// Un seul champ, pour ne pas dépasser la limite de champs d'un formulaire sur un gros stock.</summary>
        [BindProperty] public string? Comptes { get; set; }
        [BindProperty] public string? Commentaire { get; set; }

        public List<LigneFeuille> Lignes { get; private set; } = new();
        public List<SelectListItem> Categories { get; private set; } = new();
        public List<(string Reference, int Affiche, int Actuel)> StocksChanges { get; private set; } = new();

        private async Task ChargerAsync()
        {
            Lignes = await _inventaire.FeuilleAsync(Categorie, Depot);
            Categories = await _db.Categories.AsNoTracking().OrderBy(c => c.Name)
                .Select(c => new SelectListItem(c.Name, c.Id.ToString())).ToListAsync();
        }

        public async Task OnGetAsync() => await ChargerAsync();

        public async Task<IActionResult> OnGetFeuilleAsync(bool theorique)
        {
            var lignes = await _inventaire.FeuilleAsync(Categorie, Depot);
            var societe = await _db.ParametresSociete.AsNoTracking().Select(p => p.RaisonSociale).FirstOrDefaultAsync() ?? "";
            var nomCategorie = Categorie == null ? null : await _db.Categories.Where(c => c.Id == Categorie).Select(c => c.Name).FirstOrDefaultAsync();
            var titre = "Feuille d'inventaire" + (nomCategorie == null ? "" : " – " + nomCategorie);
            return File(InventaireService.FeuillePdf(lignes, societe, titre, theorique), "application/pdf", $"Inventaire-{DateTime.Today:yyyy-MM-dd}.pdf");
        }

        public async Task<IActionResult> OnPostAsync()
        {
            List<Comptage> comptages;
            try
            {
                comptages = (JsonSerializer.Deserialize<List<ComptageJson>>(Comptes ?? "[]") ?? new())
                    .Select(c => new Comptage(c.a, c.t, c.c)).ToList();
            }
            catch (JsonException)
            {
                ModelState.AddModelError(string.Empty, "Les quantités saisies n'ont pas pu être lues : rechargez la page.");
                await ChargerAsync();
                return Page();
            }

            var r = await _inventaire.ValiderAsync(comptages, Commentaire, DateTime.Today, Depot);
            if (r.Succes)
            {
                TempData["Succes"] = r.Numero == null
                    ? $"Inventaire validé : {r.NbComptes} article(s) compté(s), aucun écart. Le stock n'a pas été modifié."
                    : $"Inventaire {r.Numero} validé : {r.NbComptes} article(s) compté(s), {r.Ecarts.Count} ajustement(s) de stock.";
                return r.Numero == null ? RedirectToPage("Inventaires") : RedirectToPage("Inventaires", new { numero = r.Numero });
            }
            if (r.Erreur != null) ModelState.AddModelError(string.Empty, r.Erreur);
            StocksChanges = r.StocksChanges;
            await ChargerAsync();
            return Page();
        }

        private sealed record ComptageJson(int a, int t, int c);
    }
}
