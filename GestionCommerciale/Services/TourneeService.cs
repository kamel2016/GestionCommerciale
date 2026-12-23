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
    public sealed record SaisieLivraison(int BonLivraisonId, bool Livree, string? Receptionnaire, string? MotifEchec, decimal? MontantEncaisse, ModeReglement? Mode);

    public sealed record LigneChargement(string Reference, string Libelle, string? Emplacement, int Quantite, int? PiecesParCarton);

    /// <summary>
    /// S38 : livreurs, tournées de livraison (BL validés groupés par livreur et par date), suivi sur le terrain
    /// (livré / échec, réceptionnaire, somme remise au livreur), bon de préparation, feuille de chargement et feuille de route.
    /// Les livraisons n'ont aucun effet sur le stock ni sur la comptabilité : le stock est sorti à la validation du BL.
    /// </summary>
    public class TourneeService
    {
        private readonly ApplicationDbContext _db;
        private readonly INumerotationService _numerotation;
        private readonly Securite.Journal _journal;

        public TourneeService(ApplicationDbContext db, INumerotationService numerotation, Securite.Journal journal)
        {
            _db = db; _numerotation = numerotation; _journal = journal;
        }

        public Task<bool> ActivesAsync() => _db.ParametresSociete.AsNoTracking().Select(p => p.TourneesActives).FirstOrDefaultAsync();

        // ───────────── Livreurs ─────────────

        public async Task<string?> EnregistrerLivreurAsync(int? id, string? nom, string? telephone, string? vehicule, string? utilisateurId, bool actif)
        {
            nom = nom?.Trim(); telephone = Vide(telephone); vehicule = Vide(vehicule); utilisateurId = Vide(utilisateurId);
            if (string.IsNullOrEmpty(nom) || nom.Length > 80) return "Le nom est obligatoire (80 caractères au plus).";
            if (telephone is { Length: > 20 }) return "Le téléphone ne doit pas dépasser 20 caractères.";
            if (vehicule is { Length: > 40 }) return "Le véhicule ne doit pas dépasser 40 caractères.";
            if (utilisateurId != null && await _db.Livreurs.AnyAsync(l => l.UtilisateurId == utilisateurId && l.Id != id))
                return "Ce compte utilisateur est déjà relié à un autre livreur.";
            Livreur livreur;
            if (id == null) { livreur = new Livreur(); _db.Livreurs.Add(livreur); }
            else livreur = await _db.Livreurs.FindAsync(id.Value) ?? throw new InvalidOperationException("Livreur introuvable.");
            livreur.Nom = nom; livreur.Telephone = telephone; livreur.Vehicule = vehicule; livreur.UtilisateurId = utilisateurId; livreur.EstActif = actif;
            await _db.SaveChangesAsync();
            await _journal.NoterAsync("Livreur", $"{(id == null ? "Création" : "Modification")} : {nom}{(actif ? "" : " (inactif)")}");
            return null;
        }

        // ───────────── Tournées ─────────────

        /// <summary>BL validés (ou facturés) qui restent à livrer : sans tournée, ou en échec sur une tournée terminée ou annulée.</summary>
        public Task<List<BonLivraison>> BonsALivrerAsync()
            => _db.BonsLivraison.AsNoTracking().Include(b => b.Client).Include(b => b.Lignes)
                .Where(b => (b.Statut == StatutBonLivraison.Valide || b.Statut == StatutBonLivraison.Facture)
                            && (b.StatutLivraison == StatutLivraison.AFaire || b.StatutLivraison == StatutLivraison.Echec)
                            && (b.TourneeId == null || b.Tournee!.Statut == StatutTournee.Terminee || b.Tournee.Statut == StatutTournee.Annulee))
                .OrderBy(b => b.Date).ThenBy(b => b.ID).ToListAsync();

        public async Task<(Tournee? Tournee, string? Erreur)> CreerAsync(DateTime date, int livreurId, string? vehicule, string? commentaire, IReadOnlyList<int> bons)
        {
            var livreur = await _db.Livreurs.FirstOrDefaultAsync(l => l.Id == livreurId && l.EstActif);
            if (livreur == null) return (null, "Choisissez un livreur actif.");
            commentaire = Vide(commentaire); vehicule = Vide(vehicule) ?? livreur.Vehicule;
            if (commentaire is { Length: > 250 }) return (null, "Le commentaire ne doit pas dépasser 250 caractères.");
            if (vehicule is { Length: > 40 }) return (null, "Le véhicule ne doit pas dépasser 40 caractères.");
            if (date.Date < DateTime.Today.AddDays(-7)) return (null, "La date de la tournée est trop ancienne.");
            var tournee = new Tournee { Date = date.Date, LivreurId = livreurId, Vehicule = vehicule, Commentaire = commentaire,
                                        Numero = await _numerotation.ProchainNumeroAsync("TOU", date.Date) };
            _db.Tournees.Add(tournee);
            var erreur = await AttacherAsync(tournee, bons);
            if (erreur != null) { _db.ChangeTracker.Clear(); return (null, erreur); }
            await _db.SaveChangesAsync();
            await _journal.NoterAsync("Tournée", $"{tournee.Numero} créée : {livreur.Nom}, {tournee.Date:dd/MM/yyyy}, {bons.Count} BL");
            return (tournee, null);
        }

        public async Task<string?> AjouterBonsAsync(int tourneeId, IReadOnlyList<int> bons)
        {
            var tournee = await _db.Tournees.Include(t => t.Bons).FirstOrDefaultAsync(t => t.Id == tourneeId);
            if (tournee == null) return "Tournée introuvable.";
            if (tournee.Statut is StatutTournee.Terminee or StatutTournee.Annulee) return "Cette tournée est close.";
            var erreur = await AttacherAsync(tournee, bons);
            if (erreur != null) { _db.ChangeTracker.Clear(); return erreur; }
            await _db.SaveChangesAsync();
            await _journal.NoterAsync("Tournée", $"{tournee.Numero} : {bons.Count} BL ajouté(s)");
            return null;
        }

        private async Task<string?> AttacherAsync(Tournee tournee, IReadOnlyList<int> ids)
        {
            if (ids.Count == 0) return null;
            var disponibles = (await BonsALivrerAsync()).Select(b => b.ID).ToHashSet();
            if (ids.Any(id => !disponibles.Contains(id)))
                return "Un des bons choisis n'est plus à livrer (déjà dans une tournée, livré ou annulé). Rechargez la page.";
            var ordre = tournee.Bons.Count == 0 ? 0 : tournee.Bons.Max(b => b.OrdreTournee);
            foreach (var bl in await _db.BonsLivraison.Where(b => ids.Contains(b.ID)).ToListAsync())
            {
                bl.Tournee = tournee;
                bl.OrdreTournee = ++ordre;
                bl.StatutLivraison = StatutLivraison.AFaire;
                bl.DateLivraisonEffective = null; bl.Receptionnaire = null; bl.MotifEchec = null; bl.MontantEncaisse = null; bl.ModeEncaissement = null;
            }
            return null;
        }

        public async Task<string?> RetirerBonAsync(int tourneeId, int bonId)
        {
            var bl = await _db.BonsLivraison.Include(b => b.Tournee).FirstOrDefaultAsync(b => b.ID == bonId && b.TourneeId == tourneeId);
            if (bl == null) return "Ce bon n'est pas dans la tournée.";
            if (bl.Tournee!.Statut is StatutTournee.Terminee or StatutTournee.Annulee) return "Cette tournée est close.";
            if (bl.StatutLivraison == StatutLivraison.Livree) return "Ce bon est déjà livré.";
            bl.TourneeId = null; bl.OrdreTournee = 0; bl.StatutLivraison = StatutLivraison.AFaire;
            await _db.SaveChangesAsync();
            await _journal.NoterAsync("Tournée", $"{bl.Tournee.Numero} : BL {bl.Numero} retiré");
            return null;
        }

        /// <summary>Change l'ordre de passage : le bon monte (-1) ou descend (+1) d'un cran.</summary>
        public async Task<string?> DeplacerAsync(int tourneeId, int bonId, int sens)
        {
            var bons = await _db.BonsLivraison.Where(b => b.TourneeId == tourneeId).OrderBy(b => b.OrdreTournee).ThenBy(b => b.ID).ToListAsync();
            var i = bons.FindIndex(b => b.ID == bonId);
            if (i < 0) return "Ce bon n'est pas dans la tournée.";
            var j = i + Math.Sign(sens);
            if (j < 0 || j >= bons.Count) return null;
            (bons[i], bons[j]) = (bons[j], bons[i]);
            for (var k = 0; k < bons.Count; k++) bons[k].OrdreTournee = k + 1;
            await _db.SaveChangesAsync();
            return null;
        }

        public async Task<string?> DemarrerAsync(int tourneeId)
        {
            var t = await _db.Tournees.Include(x => x.Bons).FirstOrDefaultAsync(x => x.Id == tourneeId);
            if (t == null) return "Tournée introuvable.";
            if (t.Statut != StatutTournee.Planifiee) return "Cette tournée n'est pas en préparation.";
            if (t.Bons.Count == 0) return "Ajoutez au moins un bon de livraison.";
            t.Statut = StatutTournee.EnCours; t.DateDepart = DateTime.Now;
            await _db.SaveChangesAsync();
            await _journal.NoterAsync("Tournée", $"{t.Numero} : départ ({t.Bons.Count} BL)");
            return null;
        }

        /// <param name="livreurUtilisateurId">Si renseigné (compte livreur), seule une tournée de ce livreur peut être modifiée.</param>
        public async Task<string?> NoterLivraisonAsync(SaisieLivraison s, string? livreurUtilisateurId = null)
        {
            var bl = await _db.BonsLivraison.Include(b => b.Tournee).ThenInclude(t => t!.Livreur).FirstOrDefaultAsync(b => b.ID == s.BonLivraisonId);
            if (bl?.Tournee == null) return "Ce bon n'est dans aucune tournée.";
            if (livreurUtilisateurId != null && bl.Tournee.Livreur.UtilisateurId != livreurUtilisateurId) return "Cette tournée n'est pas la vôtre.";
            if (bl.Tournee.Statut is StatutTournee.Terminee or StatutTournee.Annulee) return "Cette tournée est close.";
            var receptionnaire = Vide(s.Receptionnaire); var motif = Vide(s.MotifEchec);
            if (receptionnaire is { Length: > 80 }) return "Le nom du réceptionnaire ne doit pas dépasser 80 caractères.";
            if (motif is { Length: > 200 }) return "Le motif ne doit pas dépasser 200 caractères.";
            if (!s.Livree && motif == null) return "Indiquez pourquoi la livraison n'a pas pu se faire.";
            if (s.MontantEncaisse is < 0 or > 10_000_000m) return "Le montant encaissé est invalide.";
            if (s.MontantEncaisse > 0 && s.Mode == null) return "Indiquez le mode de paiement de la somme encaissée.";
            if (bl.Tournee.Statut == StatutTournee.Planifiee) { bl.Tournee.Statut = StatutTournee.EnCours; bl.Tournee.DateDepart ??= DateTime.Now; }
            bl.StatutLivraison = s.Livree ? StatutLivraison.Livree : StatutLivraison.Echec;
            bl.DateLivraisonEffective = DateTime.Now;
            bl.Receptionnaire = s.Livree ? receptionnaire : null;
            bl.MotifEchec = s.Livree ? null : motif;
            bl.MontantEncaisse = s.Livree && s.MontantEncaisse > 0 ? CalculTotaux.Arrondir(s.MontantEncaisse.Value) : null;
            bl.ModeEncaissement = bl.MontantEncaisse != null ? s.Mode : null;
            await _db.SaveChangesAsync();
            await _journal.NoterAsync(s.Livree ? "Livraison" : "Échec de livraison",
                $"BL {bl.Numero} ({bl.Tournee.Numero})" + (s.Livree ? (receptionnaire != null ? $", reçu par {receptionnaire}" : "") + (bl.MontantEncaisse != null ? $", {FormatMontants.Dinars(bl.MontantEncaisse.Value)} DT encaissés ({bl.ModeEncaissement!.Value.Libelle()})" : "") : $" : {motif}"));
            return null;
        }

        public async Task<string?> TerminerAsync(int tourneeId)
        {
            var t = await _db.Tournees.Include(x => x.Bons).FirstOrDefaultAsync(x => x.Id == tourneeId);
            if (t == null) return "Tournée introuvable.";
            if (t.Statut != StatutTournee.EnCours) return "Seule une tournée en cours peut être terminée.";
            var restants = t.Bons.Where(b => b.StatutLivraison == StatutLivraison.AFaire).ToList();
            if (restants.Count > 0) return $"Il reste {restants.Count} bon(s) sans résultat : indiquez « Livré » ou « Non livré » pour chacun.";
            t.Statut = StatutTournee.Terminee; t.DateRetour = DateTime.Now;
            await _db.SaveChangesAsync();
            var echecs = t.Bons.Count(b => b.StatutLivraison == StatutLivraison.Echec);
            await _journal.NoterAsync("Tournée", $"{t.Numero} terminée : {t.Bons.Count - echecs} livré(s), {echecs} non livré(s)");
            return null;
        }

        public async Task<string?> AnnulerAsync(int tourneeId)
        {
            var t = await _db.Tournees.Include(x => x.Bons).FirstOrDefaultAsync(x => x.Id == tourneeId);
            if (t == null) return "Tournée introuvable.";
            if (t.Statut != StatutTournee.Planifiee) return "Seule une tournée pas encore partie peut être annulée.";
            foreach (var b in t.Bons) { b.TourneeId = null; b.OrdreTournee = 0; }
            t.Statut = StatutTournee.Annulee;
            await _db.SaveChangesAsync();
            await _journal.NoterAsync("Tournée", $"{t.Numero} annulée");
            return null;
        }

        public Task<Tournee?> ChargerAsync(int id)
            => _db.Tournees.AsNoTracking().Include(t => t.Livreur)
                .Include(t => t.Bons).ThenInclude(b => b.Client)
                .Include(t => t.Bons).ThenInclude(b => b.Lignes).ThenInclude(l => l.Article)
                .AsSplitQuery().FirstOrDefaultAsync(t => t.Id == id);

        /// <summary>Total par article de la tournée (feuille de chargement du camion), trié par emplacement.</summary>
        public static List<LigneChargement> Chargement(IEnumerable<BonLivraison> bons)
            => bons.SelectMany(b => b.Lignes)
                .GroupBy(l => l.ArticleId)
                .Select(g => { var a = g.First().Article!; return new LigneChargement(a.Reference, a.Libelle, a.Emplacement, g.Sum(l => l.Quantite), a.PiecesParCarton); })
                .OrderBy(l => l.Emplacement ?? "~").ThenBy(l => l.Reference).ToList();

        private static string? Vide(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();

        // ───────────── Documents ─────────────

        private static void EnTete(PageDescriptor page, string societe, string titre, params string[] droite)
        {
            page.Size(PageSizes.A4);
            page.Margin(28);
            page.DefaultTextStyle(t => t.FontSize(9));
            page.Header().PaddingBottom(10).Row(r =>
            {
                r.RelativeItem().Column(c => { c.Item().Text(societe).Bold().FontSize(12); c.Item().Text(titre).FontSize(11); });
                r.RelativeItem().AlignRight().Column(c => { foreach (var l in droite) c.Item().Text(l); });
            });
            page.Footer().AlignCenter().Text(x => { x.Span("Page "); x.CurrentPageNumber(); x.Span(" / "); x.TotalPages(); });
        }

        static IContainer E(IContainer c) => c.Background(Colors.Grey.Lighten3).Padding(4).DefaultTextStyle(x => x.Bold());
        static IContainer C(IContainer c) => c.BorderBottom(0.5f).BorderColor(Colors.Grey.Lighten1).PaddingVertical(5).PaddingHorizontal(4);

        private static void TableArticles(ColumnDescriptor col, IReadOnlyList<LigneChargement> lignes)
        {
            col.Item().Table(t =>
            {
                t.ColumnsDefinition(c => { c.ConstantColumn(18); c.RelativeColumn(1.2f); c.RelativeColumn(1.4f); c.RelativeColumn(3.4f); c.RelativeColumn(1); c.RelativeColumn(1.8f); });
                t.Header(h =>
                {
                    h.Cell().Element(E).Text(""); h.Cell().Element(E).Text("Emplacement"); h.Cell().Element(E).Text("Référence");
                    h.Cell().Element(E).Text("Désignation"); h.Cell().Element(E).AlignRight().Text("Pièces"); h.Cell().Element(E).Text("Cartons");
                });
                foreach (var l in lignes)
                {
                    t.Cell().Element(C).Width(10).Height(10).Border(0.8f);
                    t.Cell().Element(C).Text(l.Emplacement ?? "");
                    t.Cell().Element(C).Text(l.Reference);
                    t.Cell().Element(C).Text(l.Libelle);
                    t.Cell().Element(C).AlignRight().Text(FormatMontants.Entier(l.Quantite)).Bold();
                    t.Cell().Element(C).Text(ConditionnementService.EnCartons(l.Quantite, l.PiecesParCarton));
                }
            });
            col.Item().PaddingTop(6).AlignRight().Text($"{lignes.Count} article(s), {FormatMontants.Entier(lignes.Sum(l => l.Quantite))} pièce(s)").Bold();
        }

        /// <summary>Bon de préparation d'un BL : articles à prélever, triés par emplacement, avec cases à cocher.</summary>
        public static byte[] BonPreparationPdf(BonLivraison bl, string societe)
            => Document.Create(d => d.Page(page =>
            {
                EnTete(page, societe, $"Bon de préparation – BL {bl.Numero}", $"Client : {bl.Client?.NomComplet}", $"Date du BL : {bl.Date:dd/MM/yyyy}");
                page.Content().Column(col =>
                {
                    TableArticles(col, Chargement(new[] { bl }));
                    col.Item().PaddingTop(30).Row(r => { r.RelativeItem().Text("Préparé par : ____________________"); r.RelativeItem().Text("Contrôlé par : ____________________"); });
                });
            })).GeneratePdf();

        /// <summary>Feuille de chargement d'une tournée : total par article de tous ses BL.</summary>
        public static byte[] ChargementPdf(Tournee t, string societe)
            => Document.Create(d => d.Page(page =>
            {
                EnTete(page, societe, $"Feuille de chargement – tournée {t.Numero}", $"Date : {t.Date:dd/MM/yyyy}", $"Livreur : {t.Livreur.Nom}", $"Véhicule : {t.Vehicule}");
                page.Content().Column(col =>
                {
                    TableArticles(col, Chargement(t.Bons));
                    col.Item().PaddingTop(30).Row(r => { r.RelativeItem().Text("Chargé par : ____________________"); r.RelativeItem().Text("Livreur : ____________________"); });
                });
            })).GeneratePdf();

        /// <summary>Feuille de route : arrêts dans l'ordre, adresse, téléphone, colis, signature du client.</summary>
        public static byte[] FeuilleDeRoutePdf(Tournee t, string societe)
            => Document.Create(d => d.Page(page =>
            {
                EnTete(page, societe, $"Feuille de route – tournée {t.Numero}", $"Date : {t.Date:dd/MM/yyyy}", $"Livreur : {t.Livreur.Nom} {t.Livreur.Telephone}", $"Véhicule : {t.Vehicule}");
                page.Content().Column(col =>
                {
                    col.Item().Table(tab =>
                    {
                        tab.ColumnsDefinition(c => { c.ConstantColumn(22); c.RelativeColumn(1.3f); c.RelativeColumn(3.2f); c.RelativeColumn(1.2f); c.RelativeColumn(1.4f); c.RelativeColumn(2.2f); });
                        tab.Header(h =>
                        {
                            h.Cell().Element(E).Text("N°"); h.Cell().Element(E).Text("BL"); h.Cell().Element(E).Text("Client, adresse, téléphone");
                            h.Cell().Element(E).AlignRight().Text("Pièces"); h.Cell().Element(E).AlignRight().Text("Montant HT"); h.Cell().Element(E).Text("Reçu par / signature");
                        });
                        foreach (var b in t.Bons.OrderBy(b => b.OrdreTournee))
                        {
                            tab.Cell().Element(C).Text(b.OrdreTournee.ToString()).Bold();
                            tab.Cell().Element(C).Text(b.Numero);
                            tab.Cell().Element(C).Column(c =>
                            {
                                c.Item().Text(b.Client?.NomComplet ?? "").Bold();
                                c.Item().Text(string.Join(", ", new[] { b.Client?.Adresse, b.Client?.Ville }.Where(x => !string.IsNullOrWhiteSpace(x))));
                                if (!string.IsNullOrWhiteSpace(b.Client?.Telephone)) c.Item().Text("Tél. " + b.Client!.Telephone);
                            });
                            tab.Cell().Element(C).AlignRight().Text(FormatMontants.Entier(b.Lignes.Sum(l => l.Quantite)));
                            tab.Cell().Element(C).AlignRight().Text(FormatMontants.Dinars(b.TotalHT));
                            tab.Cell().Element(C).Height(34).Text("");
                        }
                    });
                    col.Item().PaddingTop(8).AlignRight().Text($"{t.Bons.Count} arrêt(s) – {FormatMontants.Entier(t.Bons.Sum(b => b.Lignes.Sum(l => l.Quantite)))} pièce(s)").Bold();
                    col.Item().PaddingTop(20).Text("Somme remise au retour : ____________ DT        Signature du livreur : ____________________");
                });
            })).GeneratePdf();
    }
}
