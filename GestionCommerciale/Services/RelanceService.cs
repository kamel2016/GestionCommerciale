using System.Globalization;
using System.Text.RegularExpressions;
using GestionCommerciale.Data;
using GestionCommerciale.Infrastructure;
using GestionCommerciale.Models;
using Microsoft.EntityFrameworkCore;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace GestionCommerciale.Services
{
    public record ClientARelancer(int ClientId, string Nom, string? Email, string? Telephone, int NbFactures, decimal ResteEnRetard,
        int RetardMax, DateTime? DerniereRelance, int NbRelances);

    public record RelanceNotee(DateTime Date, string Utilisateur, string Detail);

    public class DossierRelance
    {
        public Client Client { get; init; } = default!;
        public ParametresSociete Societe { get; init; } = new();
        public List<LigneEcheancier> Factures { get; init; } = new();
        public List<RelanceNotee> Historique { get; init; } = new();
        public decimal TotalReste => Factures.Sum(f => f.Reste);
        public DateTime Date { get; init; }
    }

    /// <summary>
    /// S29 : relances des factures en retard (échéance strictement passée, reste dû positif : même règle que l'échéancier).
    /// Une relance (lettre PDF, e-mail ou appel) est notée au journal des actions, action « Relance », détail commençant par
    /// « client #id » : c'est ce qui donne la date de la dernière relance, sans nouvelle table. Aucun montant n'est ajouté (pénalités,
    /// intérêts de retard : non prévus, règle à confirmer avec le comptable).
    /// </summary>
    public class RelanceService
    {
        public const string ActionJournal = "Relance";
        private static readonly CultureInfo Fr = CultureInfo.GetCultureInfo("fr-FR");
        private static readonly Regex ClientDuDetail = new(@"^client #(\d+) ", RegexOptions.Compiled, TimeSpan.FromSeconds(1));

        private readonly ApplicationDbContext _db;
        private readonly EcheancierService _echeancier;
        private readonly Securite.Journal _journal;
        private readonly IEnvoiCourriel _envoi;
        private readonly Interface.IFacturePdfService _pdf;

        public RelanceService(ApplicationDbContext db, EcheancierService echeancier, Securite.Journal journal, IEnvoiCourriel envoi, Interface.IFacturePdfService pdf)
        {
            _db = db; _echeancier = echeancier; _journal = journal; _envoi = envoi; _pdf = pdf;
        }

        public bool EnvoiConfigure => _envoi.EstConfigure;

        /// <summary>Envoie la lettre de relance par e-mail, avec les factures en retard en PDF ; note la relance au journal.</summary>
        public async Task<string> EnvoyerAsync(DossierRelance d, string a, string? copie, string objet, string texte, CancellationToken ct = default)
        {
            if (!_envoi.EstConfigure) throw new InvalidOperationException("L'envoi d'e-mails n'est pas configuré sur ce serveur : voir Paramètres de la société.");
            if (!AdresseCourriel.EstValide(a)) throw new InvalidOperationException("Adresse du destinataire invalide (une seule adresse).");
            if (!string.IsNullOrWhiteSpace(copie) && !AdresseCourriel.EstValide(copie)) throw new InvalidOperationException("Adresse en copie invalide (une seule adresse).");
            if (d.Factures.Count == 0) throw new InvalidOperationException("Ce client n'a plus de facture en retard.");

            var pieces = new List<PieceJointe> { new($"Relance-{d.Date:yyyy-MM-dd}.pdf", LettrePdf(d, texte, d.Societe.LogoContenu)) };
            foreach (var f in d.Factures) pieces.Add(new PieceJointe($"Facture-{f.Numero}.pdf", await _pdf.GenererAsync(f.FactureId)));
            try
            {
                await _envoi.EnvoyerAsync(new Courriel(a.Trim(), copie, objet.Trim(), texte, pieces,
                    AdresseCourriel.EstValide(d.Societe.Email) ? d.Societe.Email : null), ct);
            }
            catch (Exception ex) when (ex is not InvalidOperationException and not OperationCanceledException)
            {
                throw new InvalidOperationException("L'e-mail n'a pas pu être envoyé (serveur d'envoi injoignable ou adresse refusée). Réessayez ou vérifiez les réglages d'envoi.", ex);
            }
            await NoterAsync(d, $"e-mail à {a.Trim()}");
            return $"Relance envoyée à {a.Trim()} ({d.Factures.Count} facture(s) jointe(s)).";
        }

        private async Task<List<(int ClientId, JournalAction Ligne)>> RelancesNoteesAsync(int? clientId = null)
        {
            var prefixe = clientId == null ? "client #" : $"client #{clientId} ";
            var lignes = await _db.Journal.AsNoTracking().Where(j => j.Action == ActionJournal && j.Detail.StartsWith(prefixe))
                .OrderByDescending(j => j.Date).ToListAsync();
            return lignes.Select(j => (int.Parse(ClientDuDetail.Match(j.Detail).Groups[1].Value), j)).ToList();
        }

        public async Task<List<ClientARelancer>> ListerAsync(DateTime aujourdhui)
        {
            var enRetard = (await _echeancier.ListerAsync(aujourdhui)).Lignes.Where(l => l.JoursRetard > 0 && l.ClientId > 0).ToList();
            var ids = enRetard.Select(l => l.ClientId).Distinct().ToList();
            var clients = await _db.Clients.AsNoTracking().Where(c => ids.Contains(c.Id))
                .Select(c => new { c.Id, c.Nom, c.Email, c.Telephone }).ToDictionaryAsync(c => c.Id);
            var relances = (await RelancesNoteesAsync()).GroupBy(r => r.ClientId).ToDictionary(g => g.Key, g => g.Select(x => x.Ligne).ToList());

            return enRetard.GroupBy(l => l.ClientId).Select(g =>
            {
                var c = clients.GetValueOrDefault(g.Key);
                var r = relances.GetValueOrDefault(g.Key);
                return new ClientARelancer(g.Key, c?.Nom ?? g.First().ClientNom, c?.Email, c?.Telephone, g.Count(), g.Sum(x => x.Reste),
                    g.Max(x => x.JoursRetard), r?.First().Date, r?.Count ?? 0);
            })
            .OrderByDescending(x => x.RetardMax).ThenByDescending(x => x.ResteEnRetard).ToList();
        }

        public async Task<DossierRelance?> DossierAsync(int clientId, DateTime aujourdhui)
        {
            var client = await _db.Clients.AsNoTracking().FirstOrDefaultAsync(c => c.Id == clientId);
            if (client == null) return null;
            var lignes = (await _echeancier.ListerAsync(aujourdhui, clientId)).Lignes.Where(l => l.JoursRetard > 0).ToList();
            return new DossierRelance
            {
                Client = client,
                Societe = await _db.ParametresSociete.AsNoTracking().FirstOrDefaultAsync() ?? new ParametresSociete(),
                Factures = lignes,
                Historique = (await RelancesNoteesAsync(clientId)).Select(r => new RelanceNotee(r.Ligne.Date, r.Ligne.Utilisateur, r.Ligne.Detail)).ToList(),
                Date = aujourdhui.Date
            };
        }

        public static string TexteParDefaut(DossierRelance d)
        {
            var liste = string.Join("\n", d.Factures.Select(f => $"- facture {f.Numero}, échue le {f.DateEcheance:dd/MM/yyyy} : reste {f.Reste.ToString("N3", Fr)} DT"));
            return $"Bonjour,\n\nSauf erreur de notre part, les factures suivantes restent impayées à ce jour :\n\n{liste}\n\n" +
                   $"Total restant dû : {d.TotalReste.ToString("N3", Fr)} DT.\n\n" +
                   "Nous vous remercions de bien vouloir procéder à leur règlement dans les meilleurs délais. Si votre paiement a été " +
                   "effectué entre-temps, merci de ne pas tenir compte de ce message et de nous en communiquer la référence.\n\n" +
                   $"Cordialement,\n{d.Societe.RaisonSociale}";
        }

        /// <summary>Note une relance au journal (lettre, e-mail ou appel).</summary>
        public Task NoterAsync(DossierRelance d, string mode)
            => _journal.NoterAsync(ActionJournal,
                $"client #{d.Client.Id} {d.Client.Nom} : {d.Factures.Count} facture(s) en retard ({string.Join(", ", d.Factures.Select(f => f.Numero))}), " +
                $"{d.TotalReste.ToString("N3", Fr)} DT — {mode}");

        // ---------- Lettre de relance (PDF) ----------
        public static byte[] LettrePdf(DossierRelance d, string texte, byte[]? logo = null)
        {
            string M(decimal v) => v.ToString("N3", Fr);
            return Document.Create(container => container.Page(page =>
            {
                page.Size(PageSizes.A4);
                page.Margin(40);
                page.DefaultTextStyle(t => t.FontSize(10));

                page.Header().Row(row =>
                {
                    row.RelativeItem().Column(c =>
                    {
                        if (logo != null) c.Item().Height(45).AlignLeft().Image(logo).FitHeight();
                        c.Item().Text(d.Societe.RaisonSociale).Bold().FontSize(14);
                        foreach (var l in new[] { d.Societe.Adresse, d.Societe.Telephone, d.Societe.Email })
                            if (!string.IsNullOrWhiteSpace(l)) c.Item().Text(l);
                    });
                    row.RelativeItem().AlignRight().PaddingTop(30).Column(c =>
                    {
                        c.Item().Text(d.Client.Nom).Bold();
                        if (!string.IsNullOrWhiteSpace(d.Client.Adresse)) c.Item().Text(d.Client.Adresse);
                        if (!string.IsNullOrWhiteSpace(d.Client.MatriculeFiscale)) c.Item().Text($"MF : {d.Client.MatriculeFiscale}");
                    });
                });

                page.Content().PaddingVertical(20).Column(col =>
                {
                    col.Item().AlignRight().Text($"Le {d.Date.ToString("dd/MM/yyyy", Fr)}");
                    col.Item().PaddingTop(12).Text("Objet : relance – factures impayées").Bold();
                    col.Item().PaddingTop(12).Text(texte);

                    col.Item().PaddingTop(16).Table(t =>
                    {
                        t.ColumnsDefinition(c => { c.RelativeColumn(2); c.RelativeColumn(1.4f); c.RelativeColumn(1.2f); c.RelativeColumn(1.6f); c.RelativeColumn(1.6f); });
                        static IContainer E(IContainer c) => c.Background(Colors.Grey.Lighten3).Padding(4).DefaultTextStyle(x => x.Bold());
                        static IContainer C(IContainer c) => c.BorderBottom(0.5f).BorderColor(Colors.Grey.Lighten1).Padding(4);
                        t.Header(h =>
                        {
                            h.Cell().Element(E).Text("Facture");
                            h.Cell().Element(E).Text("Date d'échéance");
                            h.Cell().Element(E).AlignRight().Text("Retard (jours)");
                            h.Cell().Element(E).AlignRight().Text("Total TTC");
                            h.Cell().Element(E).AlignRight().Text("Reste dû");
                        });
                        foreach (var f in d.Factures)
                        {
                            t.Cell().Element(C).Text(f.Numero ?? "");
                            t.Cell().Element(C).Text(f.DateEcheance?.ToString("dd/MM/yyyy", Fr) ?? "");
                            t.Cell().Element(C).AlignRight().Text(f.JoursRetard.ToString());
                            t.Cell().Element(C).AlignRight().Text(M(f.TotalTtc));
                            t.Cell().Element(C).AlignRight().Text(M(f.Reste));
                        }
                    });
                    col.Item().PaddingTop(8).AlignRight().Text($"Total restant dû : {M(d.TotalReste)} DT").Bold();
                });

                page.Footer().AlignCenter().Text(t => { t.Span("Page "); t.CurrentPageNumber(); t.Span(" / "); t.TotalPages(); });
            })).GeneratePdf();
        }
    }
}
