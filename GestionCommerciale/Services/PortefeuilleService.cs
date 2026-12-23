using GestionCommerciale.Data;
using GestionCommerciale.Enums;
using GestionCommerciale.Helpers;
using GestionCommerciale.Models;
using GestionCommerciale.Models.Enums;
using GestionCommerciale.Services.Interface;
using Microsoft.EntityFrameworkCore;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace GestionCommerciale.Services
{
    public enum VuePortefeuille { Portefeuille, Remis, Encaisses, Impayes }

    public sealed record LigneEffet(int Id, int FactureId, string Facture, int ClientId, string Client, ModeReglement Mode, string? Reference, string? Banque,
        decimal Montant, DateTime DateReglement, DateTime? DateEcheance, EtatEffet? Etat, string? NumeroRemise, DateTime? DateRemise,
        string? BanqueRemise, DateTime? DateEncaissement, bool Impaye, string? Motif);

    /// <summary>
    /// S35 : portefeuille des chèques et traites reçus. Un effet entre « en portefeuille » à sa saisie, est remis en banque
    /// (bordereau numéroté REM), puis encaissé, ou déclaré impayé (le règlement est annulé et la facture redevient due).
    /// </summary>
    public class PortefeuilleService
    {
        private readonly ApplicationDbContext _db;
        private readonly INumerotationService _numerotation;
        private readonly Securite.Journal _journal;

        public PortefeuilleService(ApplicationDbContext db, INumerotationService numerotation, Securite.Journal journal)
        {
            _db = db; _numerotation = numerotation; _journal = journal;
        }

        private IQueryable<Reglement> Effets() => _db.Reglements.AsNoTracking()
            .Where(r => r.Mode == ModeReglement.Cheque || r.Mode == ModeReglement.Traite);

        public async Task<List<LigneEffet>> ListerAsync(VuePortefeuille vue, DateTime? echeanceAuPlusTard = null, string? numeroRemise = null)
        {
            var q = Effets();
            q = vue switch
            {
                VuePortefeuille.Portefeuille => q.Where(r => !r.Annule && r.Etat == EtatEffet.EnPortefeuille),
                VuePortefeuille.Remis => q.Where(r => !r.Annule && r.Etat == EtatEffet.Remis),
                VuePortefeuille.Encaisses => q.Where(r => !r.Annule && r.Etat == EtatEffet.Encaisse),
                _ => q.Where(r => r.Impaye)
            };
            if (echeanceAuPlusTard != null) q = q.Where(r => (r.DateEcheance ?? r.DateReglement) <= echeanceAuPlusTard);
            if (!string.IsNullOrWhiteSpace(numeroRemise)) q = q.Where(r => r.NumeroRemise == numeroRemise);
            q = vue is VuePortefeuille.Portefeuille or VuePortefeuille.Remis
                ? q.OrderBy(r => r.DateEcheance ?? r.DateReglement).ThenBy(r => r.Id)
                : q.OrderByDescending(r => r.DateEncaissement ?? r.DateAnnulation ?? r.DateReglement).ThenByDescending(r => r.Id);
            return await q.Take(1000).Select(r => new LigneEffet(r.Id, r.FactureId, r.Facture.Numero ?? "", r.Facture.ClientId ?? 0, r.Facture.Client != null ? r.Facture.Client.Nom : "",
                r.Mode, r.Reference, r.Banque, r.Montant, r.DateReglement, r.DateEcheance, r.Etat, r.NumeroRemise, r.DateRemise,
                r.BanqueRemise, r.DateEncaissement, r.Impaye, r.MotifAnnulation)).ToListAsync();
        }

        public async Task<(decimal Portefeuille, decimal AEcheance, decimal Remis, decimal ImpayesMois)> TotauxAsync(DateTime aujourdhui)
        {
            var actifs = await Effets().Where(r => !r.Annule && (r.Etat == EtatEffet.EnPortefeuille || r.Etat == EtatEffet.Remis))
                .Select(r => new { r.Etat, r.Montant, Echeance = r.DateEcheance ?? r.DateReglement }).ToListAsync();
            var debutMois = new DateTime(aujourdhui.Year, aujourdhui.Month, 1);
            var impayes = (await Effets().Where(r => r.Impaye && r.DateAnnulation >= debutMois).Select(r => r.Montant).ToListAsync()).Sum();
            return (actifs.Where(r => r.Etat == EtatEffet.EnPortefeuille).Sum(r => r.Montant),
                    actifs.Where(r => r.Etat == EtatEffet.EnPortefeuille && r.Echeance <= aujourdhui).Sum(r => r.Montant),
                    actifs.Where(r => r.Etat == EtatEffet.Remis).Sum(r => r.Montant),
                    impayes);
        }

        /// <summary>Remise en banque : tous les effets choisis doivent être en portefeuille. Renvoie le numéro du bordereau.</summary>
        public async Task<string> RemettreAsync(IReadOnlyCollection<int> ids, string? banque, DateTime date)
        {
            banque = banque?.Trim();
            if (ids.Count == 0) throw new InvalidOperationException("Cochez au moins un chèque ou une traite.");
            if (string.IsNullOrEmpty(banque)) throw new InvalidOperationException("Indiquez la banque où les effets sont déposés.");
            if (banque.Length > 100) throw new InvalidOperationException("Le nom de la banque est limité à 100 caractères.");

            await using var transaction = await _db.Database.BeginTransactionAsync();
            var effets = await _db.Reglements.Where(r => ids.Contains(r.Id)).ToListAsync();
            if (effets.Count != ids.Count || effets.Any(r => r.Annule || r.Etat != EtatEffet.EnPortefeuille))
                throw new InvalidOperationException("Un des effets choisis n'est plus en portefeuille (déjà remis, encaissé ou annulé). Rechargez la page.");

            var numero = await _numerotation.ProchainNumeroAsync("REM", date);
            foreach (var r in effets)
            {
                r.Etat = EtatEffet.Remis; r.DateRemise = date.Date; r.BanqueRemise = banque; r.NumeroRemise = numero;
            }
            await _db.SaveChangesAsync();
            await transaction.CommitAsync();
            await _journal.NoterAsync("Remise en banque", $"{numero} : {effets.Count} effet(s), {FormatMontants.Dinars(effets.Sum(r => r.Montant))} DT, {banque}");
            return numero;
        }

        /// <summary>Encaissement constaté sur le relevé : effets remis (ou encore en portefeuille, encaissés au guichet).</summary>
        public async Task<int> EncaisserAsync(IReadOnlyCollection<int> ids, DateTime date)
        {
            if (ids.Count == 0) throw new InvalidOperationException("Cochez au moins un chèque ou une traite.");
            var effets = await _db.Reglements.Where(r => ids.Contains(r.Id)).ToListAsync();
            if (effets.Count != ids.Count || effets.Any(r => r.Annule || r.Etat is not (EtatEffet.Remis or EtatEffet.EnPortefeuille)))
                throw new InvalidOperationException("Un des effets choisis n'est plus à encaisser (déjà encaissé ou annulé). Rechargez la page.");
            foreach (var r in effets) { r.Etat = EtatEffet.Encaisse; r.DateEncaissement = date.Date; }
            await _db.SaveChangesAsync();
            await _journal.NoterAsync("Encaissement", $"{effets.Count} effet(s), {FormatMontants.Dinars(effets.Sum(r => r.Montant))} DT, le {date:dd/MM/yyyy}");
            return effets.Count;
        }

        public static byte[] BordereauPdf(string numero, IReadOnlyList<LigneEffet> effets, string societe)
        {
            var premier = effets.FirstOrDefault();
            return Document.Create(container => container.Page(page =>
            {
                page.Size(PageSizes.A4);
                page.Margin(30);
                page.DefaultTextStyle(t => t.FontSize(9));
                page.Header().PaddingBottom(10).Row(r =>
                {
                    r.RelativeItem().Column(c =>
                    {
                        c.Item().Text(societe).Bold().FontSize(12);
                        c.Item().Text($"Bordereau de remise {numero}").FontSize(11);
                    });
                    r.RelativeItem().AlignRight().Column(c =>
                    {
                        c.Item().Text($"Banque : {premier?.BanqueRemise}");
                        c.Item().Text($"Date de remise : {premier?.DateRemise:dd/MM/yyyy}");
                        c.Item().Text($"{effets.Count} effet(s)");
                    });
                });
                page.Content().Column(col =>
                {
                    col.Item().Table(t =>
                    {
                        t.ColumnsDefinition(c => { c.RelativeColumn(0.9f); c.RelativeColumn(1.3f); c.RelativeColumn(2.6f); c.RelativeColumn(1.8f); c.RelativeColumn(1.2f); c.RelativeColumn(1.3f); });
                        static IContainer E(IContainer c) => c.Background(Colors.Grey.Lighten3).Padding(4).DefaultTextStyle(x => x.Bold());
                        static IContainer C(IContainer c) => c.BorderBottom(0.5f).BorderColor(Colors.Grey.Lighten1).PaddingVertical(5).PaddingHorizontal(4);
                        t.Header(h =>
                        {
                            h.Cell().Element(E).Text("Type"); h.Cell().Element(E).Text("Numéro"); h.Cell().Element(E).Text("Tireur (client)");
                            h.Cell().Element(E).Text("Banque du tireur"); h.Cell().Element(E).Text("Échéance"); h.Cell().Element(E).AlignRight().Text("Montant (DT)");
                        });
                        foreach (var e in effets)
                        {
                            t.Cell().Element(C).Text(e.Mode == ModeReglement.Traite ? "Traite" : "Chèque");
                            t.Cell().Element(C).Text(e.Reference ?? "");
                            t.Cell().Element(C).Text(e.Client);
                            t.Cell().Element(C).Text(e.Banque ?? "");
                            t.Cell().Element(C).Text($"{e.DateEcheance ?? e.DateReglement:dd/MM/yyyy}");
                            t.Cell().Element(C).AlignRight().Text(FormatMontants.Dinars(e.Montant));
                        }
                    });
                    col.Item().PaddingTop(8).AlignRight().Text($"Total : {FormatMontants.Dinars(effets.Sum(e => e.Montant))} DT").Bold().FontSize(11);
                    col.Item().PaddingTop(30).Text("Signature et cachet : ______________________");
                });
                page.Footer().AlignCenter().Text(x => { x.Span("Page "); x.CurrentPageNumber(); x.Span(" / "); x.TotalPages(); });
            })).GeneratePdf();
        }
    }
}
