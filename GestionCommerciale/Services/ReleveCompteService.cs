using System.Globalization;
using GestionCommerciale.Helpers;
using GestionCommerciale.Data;
using GestionCommerciale.Enums;
using GestionCommerciale.Models;
using Microsoft.EntityFrameworkCore;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace GestionCommerciale.Services
{
    public sealed record LigneReleve(DateTime Date, string Piece, string Libelle, decimal Debit, decimal Credit, decimal Solde);

    public sealed record ReleveCompte(Client Client, ParametresSociete Societe, DateTime Du, DateTime Au, decimal SoldeInitial,
                                      IReadOnlyList<LigneReleve> Lignes)
    {
        public decimal TotalDebit => Lignes.Sum(l => l.Debit);
        public decimal TotalCredit => Lignes.Sum(l => l.Credit);
        public decimal SoldeFinal => SoldeInitial + TotalDebit - TotalCredit;
    }

    /// <summary>
    /// S58 : relevé de compte client sur une période. Au débit : factures validées (TTC). Au crédit : avoirs validés (TTC)
    /// et règlements non annulés (montant encaissé + retenue à la source). Un chèque ou une traite reçu compte comme réglé
    /// dès sa réception ; s'il revient impayé, son règlement est annulé et ne figure plus (même règle que le reste à payer).
    /// Solde initial = tous les mouvements avant le début de la période. Solde positif = le client doit.
    /// </summary>
    public class ReleveCompteService
    {
        private static readonly CultureInfo Fr = CultureInfo.GetCultureInfo("fr-FR");
        private readonly ApplicationDbContext _db;
        public ReleveCompteService(ApplicationDbContext db) => _db = db;

        /// <summary>Période proposée par défaut : du 1er janvier de l'année en cours à aujourd'hui.</summary>
        public static (DateTime Du, DateTime Au) PeriodeParDefaut(DateTime aujourdhui) => (new DateTime(aujourdhui.Year, 1, 1), aujourdhui.Date);

        public async Task<ReleveCompte?> ReleveAsync(int clientId, DateTime du, DateTime au)
        {
            var client = await _db.Clients.AsNoTracking().FirstOrDefaultAsync(c => c.Id == clientId);
            if (client == null) return null;
            du = du.Date; au = au.Date;
            if (au < du) (du, au) = (au, du);
            var fin = au.AddDays(1);
            var societe = await _db.ParametresSociete.AsNoTracking().FirstOrDefaultAsync() ?? new ParametresSociete();

            var factures = await _db.Factures.AsNoTracking()
                .Where(f => f.ClientId == clientId && f.Statut == StatutFacture.Validee && f.Date < fin)
                .Select(f => new { f.Date, f.Numero, f.TotalTtc, f.DateEcheance, f.Id }).ToListAsync();
            var avoirs = await _db.Avoirs.AsNoTracking()
                .Where(a => (a.ClientId ?? a.Facture.ClientId) == clientId && a.Statut == StatutAvoir.Valide && a.Date < fin)
                .Select(a => new { a.Date, a.Numero, a.TotalTtc, Facture = a.Facture.Numero, a.Id }).ToListAsync();
            var reglements = await _db.Reglements.AsNoTracking()
                .Where(r => r.Facture.ClientId == clientId && !r.Annule && r.Facture.Statut == StatutFacture.Validee && r.DateReglement < fin)
                .Select(r => new { r.DateReglement, r.Mode, r.Reference, r.Montant, r.MontantRetenueSource, Facture = r.Facture.Numero, r.Id }).ToListAsync();

            // (date, ordre dans la journée, n°) : factures, puis avoirs, puis règlements.
            var mouvements = factures.Select(f => (f.Date.Date, 0, f.Id, f.Numero ?? "", $"Facture{(f.DateEcheance != null ? $", échéance {f.DateEcheance:dd/MM/yyyy}" : "")}", f.TotalTtc, 0m))
                .Concat(avoirs.Select(a => (a.Date.Date, 1, a.Id, a.Numero ?? "", $"Avoir sur facture {a.Facture}", 0m, a.TotalTtc)))
                .Concat(reglements.Select(r => (r.DateReglement.Date, 2, r.Id, r.Facture ?? "",
                    $"Règlement {r.Mode.Libelle().ToLower(Fr)}{(string.IsNullOrWhiteSpace(r.Reference) ? "" : " n° " + r.Reference)}{(r.MontantRetenueSource > 0 ? $" (dont retenue à la source {r.MontantRetenueSource.ToString("N3", Fr)})" : "")}",
                    0m, r.Montant + r.MontantRetenueSource)))
                .OrderBy(m => m.Item1).ThenBy(m => m.Item2).ThenBy(m => m.Item3).ToList();

            var initial = mouvements.Where(m => m.Item1 < du).Sum(m => m.Item6 - m.Item7);
            var solde = initial;
            var lignes = new List<LigneReleve>();
            foreach (var m in mouvements.Where(m => m.Item1 >= du))
            {
                solde += m.Item6 - m.Item7;
                lignes.Add(new LigneReleve(m.Item1, m.Item4, m.Item5, m.Item6, m.Item7, solde));
            }
            return new ReleveCompte(client, societe, du, au, initial, lignes);
        }

        public async Task<byte[]?> PdfAsync(int clientId, DateTime du, DateTime au)
        {
            var r = await ReleveAsync(clientId, du, au);
            return r == null ? null : Composer(r).GeneratePdf();
        }

        public static string NomFichier(ReleveCompte r) => $"releve_{r.Client.Code}_{r.Au:yyyyMMdd}.pdf";

        private static string M(decimal v) => v == 0 ? "" : v.ToString("N3", Fr);

        public static Document Composer(ReleveCompte r)
        {
            DocumentPdf.ChargerPolices();
            var s = r.Societe;
            var logo = s.LogoContenu is { Length: > 0 } ? s.LogoContenu : null;
            static IContainer Cellule(IContainer c) => c.BorderBottom(0.5f).BorderColor(Colors.Grey.Lighten2).PaddingVertical(3).PaddingHorizontal(2);
            static IContainer Entete(IContainer c) => c.Background(Colors.Grey.Lighten3).PaddingVertical(4).PaddingHorizontal(2).DefaultTextStyle(t => t.SemiBold());

            return Document.Create(doc => doc.Page(page =>
            {
                page.Size(PageSizes.A4);
                page.Margin(30);
                page.DefaultTextStyle(t => t.FontSize(9.5f).FontFamily(Fonts.Lato, DocumentPdf.PoliceArabe));
                page.Header().Row(row =>
                {
                    row.RelativeItem().Column(c =>
                    {
                        if (logo != null) c.Item().Height(45).AlignLeft().Image(logo).FitHeight();
                        c.Item().Text(s.RaisonSociale ?? "").Bold().FontSize(14);
                        if (!string.IsNullOrWhiteSpace(s.Adresse)) c.Item().Text(s.Adresse);
                        if (!string.IsNullOrWhiteSpace(s.MatriculeFiscale)) c.Item().Text($"MF : {s.MatriculeFiscale}");
                        if (!string.IsNullOrWhiteSpace(s.Telephone)) c.Item().Text($"Tél. : {s.Telephone}");
                    });
                    row.RelativeItem().AlignRight().Column(c =>
                    {
                        c.Item().AlignRight().Text("RELEVÉ DE COMPTE").Bold().FontSize(15);
                        c.Item().AlignRight().Text($"Du {r.Du:dd/MM/yyyy} au {r.Au:dd/MM/yyyy}");
                        c.Item().PaddingTop(8).AlignRight().Text(r.Client.NomComplet).SemiBold();
                        c.Item().AlignRight().Text($"Code client {r.Client.Code}");
                        if (!string.IsNullOrWhiteSpace(r.Client.MatriculeFiscale)) c.Item().AlignRight().Text($"MF : {r.Client.MatriculeFiscale}");
                        if (!string.IsNullOrWhiteSpace(r.Client.Adresse)) c.Item().AlignRight().Text(r.Client.Adresse);
                    });
                });
                page.Content().PaddingTop(16).Column(col =>
                {
                    col.Item().Table(t =>
                    {
                        t.ColumnsDefinition(c => { c.ConstantColumn(58); c.ConstantColumn(88); c.RelativeColumn(); c.ConstantColumn(70); c.ConstantColumn(70); c.ConstantColumn(74); });
                        t.Header(h =>
                        {
                            h.Cell().Element(Entete).Text("Date");
                            h.Cell().Element(Entete).Text("Pièce");
                            h.Cell().Element(Entete).Text("Libellé");
                            h.Cell().Element(Entete).AlignRight().Text("Débit");
                            h.Cell().Element(Entete).AlignRight().Text("Crédit");
                            h.Cell().Element(Entete).AlignRight().Text("Solde");
                        });
                        t.Cell().Element(Cellule).Text(r.Du.ToString("dd/MM/yyyy"));
                        t.Cell().Element(Cellule).Text("");
                        t.Cell().Element(Cellule).Text("Solde au début de la période").Italic();
                        t.Cell().Element(Cellule).Text("");
                        t.Cell().Element(Cellule).Text("");
                        t.Cell().Element(Cellule).AlignRight().Text(r.SoldeInitial.ToString("N3", Fr)).SemiBold();
                        foreach (var l in r.Lignes)
                        {
                            t.Cell().Element(Cellule).Text(l.Date.ToString("dd/MM/yyyy"));
                            t.Cell().Element(Cellule).Text(l.Piece);
                            t.Cell().Element(Cellule).Text(l.Libelle);
                            t.Cell().Element(Cellule).AlignRight().Text(M(l.Debit));
                            t.Cell().Element(Cellule).AlignRight().Text(M(l.Credit));
                            t.Cell().Element(Cellule).AlignRight().Text(l.Solde.ToString("N3", Fr));
                        }
                        t.Cell().ColumnSpan(3).Element(Entete).Text("Totaux de la période");
                        t.Cell().Element(Entete).AlignRight().Text(r.TotalDebit.ToString("N3", Fr));
                        t.Cell().Element(Entete).AlignRight().Text(r.TotalCredit.ToString("N3", Fr));
                        t.Cell().Element(Entete).Text("");
                    });
                    col.Item().PaddingTop(12).AlignRight().Text(txt =>
                    {
                        txt.Span(r.SoldeFinal >= 0 ? "Solde dû au " : "Solde en votre faveur au ").FontSize(11);
                        txt.Span($"{r.Au:dd/MM/yyyy} : ").FontSize(11);
                        txt.Span($"{Math.Abs(r.SoldeFinal).ToString("N3", Fr)} DT").Bold().FontSize(12);
                    });
                    col.Item().PaddingTop(18).Text("Sauf erreur ou omission de notre part. Les chèques et traites reçus sont comptés comme réglés à leur réception.")
                        .FontSize(8).FontColor(Colors.Grey.Darken1);
                });
                page.Footer().AlignCenter().Text(x => { x.Span("Page "); x.CurrentPageNumber(); x.Span(" / "); x.TotalPages(); });
            }));
        }
    }
}
