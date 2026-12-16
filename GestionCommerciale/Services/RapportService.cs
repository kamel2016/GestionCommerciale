using ClosedXML.Excel;
using GestionCommerciale.Data;
using GestionCommerciale.Enums;
using GestionCommerciale.Helpers;
using GestionCommerciale.Models;
using Microsoft.EntityFrameworkCore;

namespace GestionCommerciale.Services
{
    /// <summary>Un tableau : les cellules sont des textes, des dates ou des nombres (decimal/int).</summary>
    public record TableauRapport(string Titre, string[] Colonnes, List<object?[]> Lignes, object?[]? Totaux);

    public record Rapport(string Titre, string Note, List<TableauRapport> Tableaux);

    /// <summary>Rapports en lecture seule. Ventes et TVA : factures et avoirs VALIDÉS, à la date du document.</summary>
    public class RapportService
    {
        private readonly ApplicationDbContext _db;
        public RapportService(ApplicationDbContext db) => _db = db;

        /// <summary>Une facture, ou un avoir avec le signe -1.</summary>
        private record Piece(int Signe, DateTime Date, string Client, decimal Ht, decimal Fodec, decimal Tva, decimal Timbre, decimal Ttc,
            decimal Remise, decimal? TauxFodec, bool? BaseInclutFodec, int Regle, List<(string Designation, decimal Quantite, decimal Ht, decimal TauxTva, bool Fodec)> Lignes);

        private async Task<List<Piece>> PiecesAsync(DateTime du, DateTime au)
        {
            var debut = du.Date;
            var fin = au.Date.AddDays(1);
            var factures = await _db.Factures.AsNoTracking().Include(f => f.Client).Include(f => f.Lignes)
                .Where(f => f.Statut == StatutFacture.Validee && f.Date >= debut && f.Date < fin).ToListAsync();
            var avoirs = await _db.Avoirs.AsNoTracking().Include(a => a.Client).Include(a => a.Lignes)
                .Where(a => a.Statut == StatutAvoir.Valide && a.Date >= debut && a.Date < fin).ToListAsync();

            return factures.Select(f => new Piece(1, f.Date, f.Client?.Nom ?? "", f.TotalHt, f.MontantFodec, f.TotalTva, f.TimbreFiscal, f.TotalTtc,
                    f.RemiseGlobalePourcent, f.TauxFodec, f.BaseTvaInclutFodec, f.RegleCalcul,
                    f.Lignes.Select(l => (l.Designation, (decimal)l.Quantite, l.TotalHt, l.TauxTva, l.SoumiseFodec)).ToList()))
                .Concat(avoirs.Select(a => new Piece(-1, a.Date, a.Client?.Nom ?? "", a.TotalHt, a.MontantFodec, a.TotalTva, 0m, a.TotalTtc,
                    a.RemiseGlobalePourcent, a.TauxFodec, a.BaseTvaInclutFodec, 2,
                    a.Lignes.Select(l => (l.Designation, (decimal)l.Quantite, l.TotalHt, l.TauxTva, l.SoumiseFodec)).ToList())))
                .ToList();
        }

        private static string Periode(DateTime du, DateTime au) => $"du {du:dd/MM/yyyy} au {au:dd/MM/yyyy}";

        public async Task<Rapport> VentesAsync(DateTime du, DateTime au)
        {
            var pieces = await PiecesAsync(du, au);
            string[] montants = { "Total HT", "FODEC", "TVA", "Timbre", "Total TTC" };

            TableauRapport Groupe(string titre, string colonne, IEnumerable<IGrouping<string, Piece>> groupes)
                => new(titre, montants.Prepend(colonne).ToArray(), groupes.Select(g => Montants(g.Key, g)).ToList(),
                    pieces.Count == 0 ? null : Montants("TOTAL", pieces));

            static object?[] Montants(string nom, IEnumerable<Piece> p) => new object?[]
            {
                nom, p.Sum(x => x.Signe * x.Ht), p.Sum(x => x.Signe * x.Fodec), p.Sum(x => x.Signe * x.Tva), p.Sum(x => x.Signe * x.Timbre), p.Sum(x => x.Signe * x.Ttc)
            };

            var articles = pieces
                .SelectMany(p => p.Lignes.Select(l => (l.Designation, Quantite: p.Signe * l.Quantite, Ht: p.Signe * CalculTotaux.Arrondir(l.Ht * (1 - p.Remise / 100m)))))
                .GroupBy(l => l.Designation)
                .Select(g => new object?[] { g.Key, g.Sum(x => x.Quantite), g.Sum(x => x.Ht) })
                .OrderByDescending(l => (decimal)l[2]!).ToList();

            return new Rapport($"Ventes {Periode(du, au)}",
                "Factures validées à leur date, avoirs validés déduits. Brouillons et annulées exclus. Par article : HT après remise globale, arrondi ligne par ligne.",
                new()
                {
                    Groupe("Par mois", "Mois", pieces.OrderBy(p => p.Date).GroupBy(p => p.Date.ToString("MM/yyyy"))),
                    Groupe("Par client", "Client", pieces.GroupBy(p => p.Client).OrderByDescending(g => g.Sum(x => x.Signe * x.Ht))),
                    new TableauRapport("Par article", new[] { "Article", "Quantité", "Total HT" }, articles, null)
                });
        }

        public async Task<Rapport> TvaAsync(DateTime du, DateTime au)
        {
            var pieces = await PiecesAsync(du, au);
            var societe = await _db.ParametresSociete.AsNoTracking().FirstOrDefaultAsync() ?? new ParametresSociete();
            var parTaux = new SortedDictionary<decimal, (decimal Base, decimal Tva)>();
            decimal nonVentile = 0m;
            var piecesNonVentilees = 0;

            foreach (var p in pieces)
            {
                // Même règle que le PDF : la ventilation n'est retenue que si elle retombe exactement sur la TVA enregistrée.
                var totaux = p.Regle < 2 ? null : CalculTotaux.CalculerTotaux(p.Lignes.Select(l => (l.Ht, l.TauxTva, l.Fodec)), p.Remise,
                    p.TauxFodec ?? societe.TauxFodec, p.BaseInclutFodec ?? societe.BaseTvaInclutFodec, 0m);
                if (totaux == null || totaux.TotalTVA != p.Tva)
                {
                    nonVentile += p.Signe * p.Tva;
                    piecesNonVentilees++;
                    continue;
                }
                foreach (var d in totaux.DetailTVA)
                {
                    var (b, t) = parTaux.GetValueOrDefault(d.TauxTVA);
                    parTaux[d.TauxTVA] = (b + p.Signe * d.BaseHT, t + p.Signe * d.MontantTVA);
                }
            }

            var lignes = parTaux.Select(x => new object?[] { $"{x.Key:0.##} %", x.Value.Base, x.Value.Tva }).ToList();
            if (piecesNonVentilees > 0) lignes.Add(new object?[] { $"Non ventilée ({piecesNonVentilees} document(s))", null, nonVentile });

            return new Rapport($"TVA collectée {Periode(du, au)}",
                "TVA des VENTES seulement : la TVA déductible sur les achats n'est pas suivie par l'application. À vérifier par le comptable avant toute déclaration.",
                new()
                {
                    new TableauRapport("TVA collectée par taux", new[] { "Taux", "Base", "TVA" }, lignes,
                        lignes.Count == 0 ? null : new object?[] { "TOTAL", parTaux.Values.Sum(v => v.Base), parTaux.Values.Sum(v => v.Tva) + nonVentile }),
                    new TableauRapport("Autres montants", new[] { "Libellé", "Montant" },
                        pieces.Count == 0 ? new() : new()
                        {
                            new object?[] { "FODEC", pieces.Sum(p => p.Signe * p.Fodec) },
                            new object?[] { "Timbre fiscal", pieces.Sum(p => p.Signe * p.Timbre) }
                        }, null)
                });
        }

        public async Task<Rapport> RetenuesAsync(DateTime du, DateTime au)
        {
            var debut = du.Date;
            var fin = au.Date.AddDays(1);
            var reglements = await _db.Reglements.AsNoTracking().Include(r => r.Facture).ThenInclude(f => f.Client)
                .Where(r => !r.Annule && r.DateReglement >= debut && r.DateReglement < fin).ToListAsync();
            var lignes = reglements.Where(r => r.MontantRetenueSource > 0).OrderBy(r => r.DateReglement)
                .Select(r => new object?[]
                {
                    r.DateReglement, r.Facture.Client?.Nom, r.Facture.Client?.MatriculeFiscale, r.Facture.Numero,
                    string.IsNullOrWhiteSpace(r.ReferenceCertificat) ? "Manquant" : r.ReferenceCertificat, r.MontantRetenueSource
                }).ToList();

            return new Rapport($"Retenues à la source subies {Periode(du, au)}",
                "Retenues saisies sur les règlements non annulés, à la date du règlement.",
                new()
                {
                    new TableauRapport("Retenues", new[] { "Date", "Client", "Matricule fiscal", "Facture", "Certificat", "Retenue" }, lignes,
                        lignes.Count == 0 ? null : new object?[] { "TOTAL", null, null, null, null, lignes.Sum(l => (decimal)l[5]!) })
                });
        }

        public async Task<Rapport> BalanceAgeeAsync(DateTime reference)
        {
            var factures = await _db.Factures.AsNoTracking().Include(f => f.Client)
                .Where(f => f.Statut == StatutFacture.Validee).ToListAsync();

            static int Tranche(int retard) => retard <= 0 ? 0 : retard <= 30 ? 1 : retard <= 60 ? 2 : retard <= 90 ? 3 : 4;

            var lignes = factures.Where(f => f.ResteAPayer > 0).GroupBy(f => (f.ClientId, Nom: f.Client?.Nom ?? ""))
                .Select(g =>
                {
                    var t = new decimal[5];
                    foreach (var f in g) t[Tranche((reference.Date - (f.DateEcheance ?? f.Date).Date).Days)] += f.ResteAPayer;
                    return new object?[] { g.Key.Nom, t[0], t[1], t[2], t[3], t[4], t.Sum() };
                })
                .OrderByDescending(l => (decimal)l[6]!).ToList();

            object?[]? totaux = lignes.Count == 0 ? null
                : Enumerable.Range(1, 6).Select(i => (object?)lignes.Sum(l => (decimal)l[i]!)).Prepend("TOTAL").ToArray();

            return new Rapport($"Balance âgée au {reference:dd/MM/yyyy}",
                "Reste à payer d'aujourd'hui sur les factures validées, classé selon le retard sur la date d'échéance.",
                new() { new TableauRapport("Balance", new[] { "Client", "Non échu", "1 à 30 j", "31 à 60 j", "61 à 90 j", "Plus de 90 j", "Total" }, lignes, totaux) });
        }

        public async Task<Rapport> StockAsync()
        {
            var articles = await _db.Articles.AsNoTracking().Include(a => a.Category).Where(a => a.Quantite != 0).OrderBy(a => a.Reference).ToListAsync();
            var lignes = articles.Select(a => new object?[] { a.Reference, a.Libelle, a.Category?.Name, a.Quantite, a.PrixAchatHT, a.Quantite * a.PrixAchatHT }).ToList();
            var sansPrix = articles.Count(a => a.PrixAchatHT == 0);

            return new Rapport($"Stock valorisé au {DateTime.Today:dd/MM/yyyy}",
                "Estimation : quantité × prix d'achat HT de la fiche article. Ce n'est pas une valeur comptable."
                + (sansPrix > 0 ? $" Attention : {sansPrix} article(s) sans prix d'achat comptent pour zéro." : ""),
                new()
                {
                    new TableauRapport("Stock", new[] { "Référence", "Libellé", "Catégorie", "Quantité", "Prix d'achat HT", "Valeur" }, lignes,
                        lignes.Count == 0 ? null : new object?[] { "TOTAL", null, null, articles.Sum(a => a.Quantite), null, articles.Sum(a => a.Quantite * a.PrixAchatHT) })
                });
        }

        public static byte[] Excel(Rapport rapport)
        {
            using var classeur = new XLWorkbook();
            foreach (var t in rapport.Tableaux)
            {
                var feuille = classeur.AddWorksheet(t.Titre.Length <= 31 ? t.Titre : t.Titre[..31]);
                for (var c = 0; c < t.Colonnes.Length; c++) feuille.Cell(1, c + 1).Value = t.Colonnes[c];
                var lignes = t.Totaux == null ? t.Lignes : t.Lignes.Append(t.Totaux).ToList();
                for (var l = 0; l < lignes.Count; l++)
                    for (var c = 0; c < lignes[l].Length; c++)
                    {
                        var cellule = feuille.Cell(l + 2, c + 1);
                        cellule.Value = XLCellValue.FromObject(lignes[l][c]);
                        if (lignes[l][c] is decimal) cellule.Style.NumberFormat.Format = "#,##0.000";
                        if (lignes[l][c] is DateTime) cellule.Style.NumberFormat.Format = "dd/mm/yyyy";
                    }
                feuille.Row(1).Style.Font.Bold = true;
                if (t.Totaux != null) feuille.Row(lignes.Count + 1).Style.Font.Bold = true;
                feuille.Columns().AdjustToContents();
            }
            using var flux = new MemoryStream();
            classeur.SaveAs(flux);
            return flux.ToArray();
        }
    }
}
