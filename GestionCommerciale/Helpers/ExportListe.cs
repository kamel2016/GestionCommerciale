using GestionCommerciale.Services;
using Microsoft.AspNetCore.Mvc;

namespace GestionCommerciale.Helpers
{
    /// <summary>
    /// S33 : export Excel d'une liste, avec les mêmes filtres et le même tri que l'écran, toutes pages confondues.
    /// Réutilise le format des rapports (montants à 3 décimales, dates jj/mm/aaaa). Les textes restent du texte (pas de formule).
    /// </summary>
    public static class ExportListe
    {
        public const string TypeExcel = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";
        /// <summary>Plafond de lignes exportées, pour qu'un export ne bloque pas le serveur.</summary>
        public const int MaxLignes = 50_000;

        public static FileContentResult Fichier(string nom, string feuille, string[] colonnes, List<object?[]> lignes)
        {
            var rapport = new Rapport(feuille, "", new() { new TableauRapport(feuille, colonnes, lignes, null) });
            return new FileContentResult(RapportService.Excel(rapport), TypeExcel) { FileDownloadName = $"{nom}-{DateTime.Today:yyyy-MM-dd}.xlsx" };
        }

        public static string OuiNon(bool v) => v ? "Oui" : "Non";
    }
}
