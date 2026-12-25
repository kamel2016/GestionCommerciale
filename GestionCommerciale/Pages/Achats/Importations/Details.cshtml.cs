using ClosedXML.Excel;
using GestionCommerciale.Data;
using GestionCommerciale.Models;
using GestionCommerciale.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;

namespace GestionCommerciale.Pages.Achats.Importations
{
    /// <summary>S70 : fiche d'un dossier d'importation (coût de revient par article, charges, droits par NGP), clôture.</summary>
    public class DetailsModel : PageModel
    {
        private readonly ApplicationDbContext _db;
        private readonly DossierImportService _service;
        public DetailsModel(ApplicationDbContext db, DossierImportService service) { _db = db; _service = service; }

        public DossierImport Dossier { get; set; } = null!;
        public CoutRevientImport.Resultat Calcul { get; set; } = null!;
        public List<string> Receptions { get; set; } = new();
        public bool PrixAchatParDefaut { get; set; }
        public List<(string Code, decimal ValeurDouane, decimal Taux, decimal Droits)> ParNgp { get; set; } = new();

        public async Task<IActionResult> OnGetAsync(int id)
        {
            if (!await ChargerAsync(id)) return NotFound();
            return Page();
        }

        public async Task<IActionResult> OnPostCloturerAsync(int id, bool majPrixAchat)
        {
            var (ok, erreur) = await _service.CloturerAsync(id, majPrixAchat, User.Identity?.Name);
            TempData[ok ? "Succes" : "Erreur"] = ok
                ? "Dossier clôturé : les coûts sont figés." + (majPrixAchat ? " Le prix d'achat des articles a été mis à jour." : "")
                : erreur;
            return RedirectToPage(new { id });
        }

        public async Task<IActionResult> OnPostRouvrirAsync(int id)
        {
            var (ok, erreur) = await _service.RouvrirAsync(id);
            TempData[ok ? "Succes" : "Erreur"] = ok ? "Dossier rouvert : il est de nouveau modifiable." : erreur;
            return RedirectToPage(new { id });
        }

        public async Task<IActionResult> OnPostSupprimerAsync(int id)
        {
            var (ok, erreur) = await _service.SupprimerAsync(id);
            if (!ok) { TempData["Erreur"] = erreur; return RedirectToPage(new { id }); }
            TempData["Succes"] = "Dossier supprimé.";
            return RedirectToPage("Index");
        }

        public async Task<IActionResult> OnGetExcelAsync(int id)
        {
            if (!await ChargerAsync(id)) return NotFound();
            using var classeur = new XLWorkbook();
            var f = classeur.Worksheets.Add("Coût de revient");
            var entetes = new[] { "Article", "Quantité", "Prix unitaire (devise)", "Valeur (DT)", "Poids (kg)", "Volume (m³)", "Code NGP",
                "Droits (%)", "Charges (DT)", "Valeur en douane (DT)", "Droits et taxes (DT)", "Coût de revient (DT)", "Coût unitaire (DT)", "Coefficient" };
            for (var i = 0; i < entetes.Length; i++) f.Cell(1, i + 1).Value = entetes[i];
            var r = 2;
            foreach (var l in Dossier.Lignes)
            {
                object[] v = { l.Article?.Libelle ?? "", l.Quantite, l.PrixUnitaireDevise, l.ValeurTnd, l.PoidsKg, l.VolumeM3, l.CodeNgp ?? "",
                    l.TauxDroits, l.PartCharges, l.ValeurDouane, l.Droits, l.CoutRevientTotal, l.CoutRevientUnitaire, l.Coefficient };
                for (var i = 0; i < v.Length; i++) f.Cell(r, i + 1).Value = XLCellValue.FromObject(v[i]);
                r++;
            }
            f.Cell(r, 1).Value = "Total";
            f.Cell(r, 4).Value = Calcul.TotalValeur; f.Cell(r, 9).Value = Calcul.TotalCharges;
            f.Cell(r, 11).Value = Calcul.TotalDroits; f.Cell(r, 12).Value = Calcul.TotalCoutRevient; f.Cell(r, 14).Value = Calcul.Coefficient;
            f.Row(1).Style.Font.Bold = true; f.Row(r).Style.Font.Bold = true;
            f.Range(2, 3, r, 13).Style.NumberFormat.Format = "#,##0.000";
            f.Range(2, 14, r, 14).Style.NumberFormat.Format = "0.0000";
            f.Columns().AdjustToContents();

            var c = classeur.Worksheets.Add("Charges");
            c.Cell(1, 1).Value = "Charge"; c.Cell(1, 2).Value = "Type"; c.Cell(1, 3).Value = "Répartition"; c.Cell(1, 4).Value = "Montant saisi";
            c.Cell(1, 5).Value = "Valeur en douane"; c.Cell(1, 6).Value = "Total réparti (DT)";
            r = 2;
            foreach (var ch in Dossier.Charges)
            {
                c.Cell(r, 1).Value = ch.Libelle; c.Cell(r, 2).Value = ch.Nature == NatureCharge.Fixe ? "Fixe" : "Variable";
                c.Cell(r, 3).Value = CoutRevientImport.Nom(ch.Cle); c.Cell(r, 4).Value = ch.Montant;
                c.Cell(r, 5).Value = ch.EntreValeurDouane ? "Oui" : "Non"; c.Cell(r, 6).Value = Calcul.MontantParCharge.GetValueOrDefault(ch);
                r++;
            }
            c.Row(1).Style.Font.Bold = true;
            c.Columns().AdjustToContents();

            using var flux = new MemoryStream();
            classeur.SaveAs(flux);
            return File(flux.ToArray(), "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", $"{Dossier.Numero}.xlsx");
        }

        private async Task<bool> ChargerAsync(int id)
        {
            var d = await _db.DossiersImport.AsNoTracking()
                .Include(x => x.Lignes).ThenInclude(l => l.Article)
                .Include(x => x.Lignes).ThenInclude(l => l.CommandeFournisseur)
                .Include(x => x.Charges).Include(x => x.Fournisseur).Include(x => x.Devise)
                .AsSplitQuery().FirstOrDefaultAsync(x => x.Id == id);
            if (d == null) return false;
            d.Lignes = d.Lignes.OrderBy(l => l.Id).ToList();
            d.Charges = d.Charges.OrderBy(c => c.Ordre).ToList();
            Dossier = d;
            // Copie non suivie : le calcul redonne les montants par charge ; un dossier clôturé garde ses chiffres figés.
            var figes = d.Lignes.Select(l => (l.ValeurTnd, l.PartCharges, l.ValeurDouane, l.Droits, l.CoutRevientTotal, l.CoutRevientUnitaire, l.Coefficient)).ToList();
            Calcul = CoutRevientImport.Calculer(d);
            if (d.Statut == StatutDossierImport.Cloture || !Calcul.Succes)
                for (var i = 0; i < d.Lignes.Count; i++)
                {
                    var l = d.Lignes.ElementAt(i);
                    (l.ValeurTnd, l.PartCharges, l.ValeurDouane, l.Droits, l.CoutRevientTotal, l.CoutRevientUnitaire, l.Coefficient) = figes[i];
                }
            var tv = d.Lignes.Sum(l => l.ValeurTnd);
            var tcout = d.Lignes.Sum(l => l.CoutRevientTotal);
            Calcul = Calcul with
            {
                TotalValeur = tv, TotalCharges = d.Lignes.Sum(l => l.PartCharges), TotalDroits = d.Lignes.Sum(l => l.Droits),
                TotalCoutRevient = tcout, Coefficient = tv > 0 ? Math.Round(tcout / tv, 4, MidpointRounding.AwayFromZero) : 0
            };
            ParNgp = d.Lignes.GroupBy(l => (Code: string.IsNullOrWhiteSpace(l.CodeNgp) ? "(sans code)" : l.CodeNgp!, l.TauxDroits))
                .Select(g => (g.Key.Code, g.Sum(l => l.ValeurDouane), g.Key.TauxDroits, g.Sum(l => l.Droits))).OrderBy(x => x.Code).ToList();
            Receptions = await _service.ReceptionsUtilisantAsync(id);
            PrixAchatParDefaut = await _db.ParametresSociete.Select(p => p.PrixAchatSuitDerniereReception).FirstOrDefaultAsync();
            return true;
        }
    }
}
