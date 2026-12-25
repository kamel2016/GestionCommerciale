using GestionCommerciale.Data;
using GestionCommerciale.Models;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;

namespace GestionCommerciale.Pages.Achats
{
    /// <summary>
    /// S70 : nomenclature douanière (codes NGP) et taux de droits et taxes non récupérables, avec des taux particuliers par provenance.
    /// Les taux sont saisis par l'entreprise (ils dépendent du produit et des accords avec le pays d'origine) : aucun taux n'est fourni.
    /// </summary>
    public class NomenclatureModel : PageModel
    {
        private readonly ApplicationDbContext _db;
        public NomenclatureModel(ApplicationDbContext db) => _db = db;

        public List<CodeNgp> Codes { get; set; } = new();
        [BindProperty(SupportsGet = true)] public string? Recherche { get; set; }
        public string? Erreur { get; set; }

        public async Task OnGetAsync() => await ChargerAsync();

        public async Task<IActionResult> OnPostAjouterAsync(string? code, string? libelle, decimal tauxDroits)
        {
            code = Normaliser(code);
            if (code == null) Erreur = "Saisissez le code NGP.";
            else if (code.Length > 20) Erreur = "Le code NGP ne doit pas dépasser 20 caractères.";
            else if (tauxDroits is < 0 or > 1000) Erreur = "Le taux doit être compris entre 0 et 1000 %.";
            else if (await _db.CodesNgp.AnyAsync(n => n.Code.ToUpper() == code)) Erreur = $"Le code {code} existe déjà.";
            if (Erreur != null) { await ChargerAsync(); return Page(); }
            _db.CodesNgp.Add(new CodeNgp { Code = code!, Libelle = Court(libelle, 200), TauxDroits = tauxDroits });
            await _db.SaveChangesAsync();
            TempData["Succes"] = $"Code {code} ajouté.";
            return RedirectToPage();
        }

        public async Task<IActionResult> OnPostModifierAsync(int id, string? libelle, decimal tauxDroits, bool actif)
        {
            var n = await _db.CodesNgp.FindAsync(id);
            if (n == null) return NotFound();
            if (tauxDroits is < 0 or > 1000) { TempData["Erreur"] = "Le taux doit être compris entre 0 et 1000 %."; return RedirectToPage(); }
            n.Libelle = Court(libelle, 200);
            n.TauxDroits = tauxDroits;
            n.Actif = actif;
            await _db.SaveChangesAsync();
            TempData["Succes"] = $"Code {n.Code} enregistré.";
            return RedirectToPage();
        }

        public async Task<IActionResult> OnPostProvenanceAsync(int id, string? provenance, decimal tauxDroits)
        {
            var n = await _db.CodesNgp.Include(x => x.Provenances).FirstOrDefaultAsync(x => x.Id == id);
            if (n == null) return NotFound();
            var p = Court(provenance, 100);
            if (p == null) TempData["Erreur"] = "Saisissez la provenance (pays ou zone).";
            else if (tauxDroits is < 0 or > 1000) TempData["Erreur"] = "Le taux doit être compris entre 0 et 1000 %.";
            else
            {
                var existant = n.Provenances.FirstOrDefault(x => string.Equals(x.Provenance.Trim(), p, StringComparison.OrdinalIgnoreCase));
                if (existant != null) existant.TauxDroits = tauxDroits;
                else n.Provenances.Add(new TauxNgpProvenance { Provenance = p, TauxDroits = tauxDroits });
                await _db.SaveChangesAsync();
                TempData["Succes"] = $"Taux « {p} » enregistré pour le code {n.Code}.";
            }
            return RedirectToPage();
        }

        public async Task<IActionResult> OnPostRetirerProvenanceAsync(int id)
        {
            var t = await _db.TauxNgpProvenances.FindAsync(id);
            if (t == null) return NotFound();
            _db.TauxNgpProvenances.Remove(t);
            await _db.SaveChangesAsync();
            TempData["Succes"] = $"Taux « {t.Provenance} » retiré.";
            return RedirectToPage();
        }

        private async Task ChargerAsync()
        {
            var q = _db.CodesNgp.AsNoTracking().Include(n => n.Provenances).AsQueryable();
            if (!string.IsNullOrWhiteSpace(Recherche))
            {
                var r = Recherche.Trim();
                q = q.Where(n => n.Code.Contains(r) || (n.Libelle != null && n.Libelle.Contains(r)));
            }
            Codes = await q.OrderBy(n => n.Code).Take(1000).ToListAsync();
        }

        private static string? Normaliser(string? code) =>
            string.IsNullOrWhiteSpace(code) ? null : code.Trim().ToUpperInvariant();
        private static string? Court(string? texte, int max) =>
            string.IsNullOrWhiteSpace(texte) ? null : texte.Trim().Length > max ? texte.Trim()[..max] : texte.Trim();
    }
}
