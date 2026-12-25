using GestionCommerciale.Data;
using GestionCommerciale.Infrastructure;
using GestionCommerciale.Enums;
using GestionCommerciale.Services.Interface;
using Microsoft.EntityFrameworkCore;
using QuestPDF.Fluent;

namespace GestionCommerciale.Services
{
    /// <summary>Bilan d'une action groupée : documents traités, et pour chaque refus le document et sa cause.</summary>
    public sealed record BilanGroupe(int Reussis, IReadOnlyList<string> Refus, IReadOnlyList<int> IdsCrees)
    {
        public static BilanGroupe Vide(string cause) => new(0, [cause], []);

        /// <summary>Phrase à afficher : « 3 factures validées. » puis la liste des refus.</summary>
        public string Message(string singulier, string pluriel)
            => Reussis == 0 ? "" : $"{Reussis} {(Reussis > 1 ? pluriel : singulier)}.";
    }

    /// <summary>
    /// S66 : actions sur plusieurs documents cochés dans une liste. Chaque document passe par le même service que l'action
    /// à l'unité (mêmes contrôles, même journal) ; un refus n'arrête pas les autres et le bilan dit lequel et pourquoi.
    /// Au plus <see cref="MaxDocuments"/> documents par action.
    /// </summary>
    public class ActionsGroupeesService
    {
        public const int MaxDocuments = 100;

        private readonly ApplicationDbContext _db;
        private readonly IFactureService _factures;
        private readonly IFacturePdfService _pdf;
        private readonly CourrielDocuments _courriel;

        public ActionsGroupeesService(ApplicationDbContext db, IFactureService factures, IFacturePdfService pdf, CourrielDocuments courriel)
        {
            _db = db; _factures = factures; _pdf = pdf; _courriel = courriel;
        }

        /// <summary>Identifiants distincts et positifs, ou null si la sélection est vide ou trop grande (message dans <paramref name="erreur"/>).</summary>
        public static List<int>? Selection(IEnumerable<int>? ids, out string? erreur)
        {
            var liste = (ids ?? []).Where(i => i > 0).Distinct().ToList();
            erreur = liste.Count == 0 ? "Cochez au moins un document."
                   : liste.Count > MaxDocuments ? $"{MaxDocuments} documents au plus à la fois." : null;
            return erreur == null ? liste : null;
        }

        private async Task<Dictionary<int, string>> NumerosFacturesAsync(List<int> ids)
            => await _db.Factures.AsNoTracking().Where(f => ids.Contains(f.Id))
                .ToDictionaryAsync(f => f.Id, f => f.Numero ?? $"brouillon n° {f.Id}");

        /// <summary>Valide les brouillons cochés (numéro, stock), dans l'ordre de création.</summary>
        public async Task<BilanGroupe> ValiderFacturesAsync(IEnumerable<int>? ids)
        {
            var liste = Selection(ids, out var erreur);
            if (liste == null) return BilanGroupe.Vide(erreur!);
            var factures = await _db.Factures.AsNoTracking().Where(f => liste.Contains(f.Id))
                .OrderBy(f => f.Id).Select(f => new { f.Id, f.Statut, f.Numero }).ToListAsync();
            int ok = 0; var refus = new List<string>();
            foreach (var f in factures)
            {
                var nom = f.Numero ?? $"Brouillon n° {f.Id}";
                if (f.Statut != StatutFacture.Brouillon) { refus.Add($"{nom} : déjà {LibelleStatut(f.Statut)}."); continue; }
                var (reussi, message) = await _factures.ValiderAsync(f.Id);
                if (reussi) ok++; else refus.Add($"{nom} : {message}");
                _db.ChangeTracker.Clear();
            }
            refus.AddRange(liste.Except(factures.Select(f => f.Id)).Select(id => $"Facture n° {id} introuvable."));
            return new BilanGroupe(ok, refus, []);
        }

        private static string LibelleStatut(StatutFacture s) => s switch
        {
            StatutFacture.Validee => "validée",
            StatutFacture.Annulee => "annulée",
            _ => Helpers.LibelleEnum.Libelle(s).ToLowerInvariant()
        };

        /// <summary>Un seul PDF avec les factures cochées (hors annulées), par date puis numéro, prêt à imprimer.</summary>
        public async Task<(byte[]? Pdf, BilanGroupe Bilan)> PdfFacturesAsync(IEnumerable<int>? ids)
        {
            var liste = Selection(ids, out var erreur);
            if (liste == null) return (null, BilanGroupe.Vide(erreur!));
            var factures = await _db.Factures.AsNoTracking().Where(f => liste.Contains(f.Id))
                .OrderBy(f => f.Date).ThenBy(f => f.Numero).ThenBy(f => f.Id)
                .Select(f => new { f.Id, f.Statut, f.Numero }).ToListAsync();
            var refus = factures.Where(f => f.Statut == StatutFacture.Annulee).Select(f => $"{f.Numero} : annulée, non imprimée.").ToList();
            var aImprimer = factures.Where(f => f.Statut != StatutFacture.Annulee).Select(f => f.Id).ToList();
            if (aImprimer.Count == 0) return (null, new BilanGroupe(0, refus.Count > 0 ? refus : ["Aucune facture à imprimer."], []));

            var pdfs = new List<byte[]>();
            foreach (var id in aImprimer) pdfs.Add(await _pdf.GenererAsync(id));
            return (Fusionner(pdfs), new BilanGroupe(aImprimer.Count, refus, []));
        }

        /// <summary>Assemble des PDF en un seul (QuestPDF / qpdf, fichiers temporaires effacés ensuite).</summary>
        public static byte[] Fusionner(IReadOnlyList<byte[]> pdfs)
        {
            if (pdfs.Count == 1) return pdfs[0];
            var dossier = Directory.CreateTempSubdirectory("gc-pdf-");
            try
            {
                var fichiers = pdfs.Select((p, i) => { var f = Path.Combine(dossier.FullName, $"{i:D3}.pdf"); File.WriteAllBytes(f, p); return f; }).ToList();
                var operation = DocumentOperation.LoadFile(fichiers[0]);
                foreach (var f in fichiers.Skip(1)) operation = operation.MergeFile(f);
                var sortie = Path.Combine(dossier.FullName, "groupe.pdf");
                operation.Save(sortie);
                return File.ReadAllBytes(sortie);
            }
            finally { dossier.Delete(recursive: true); }
        }

        /// <summary>
        /// Envoie chaque facture validée cochée à l'adresse e-mail de son client, avec l'objet et le texte proposés à l'unité.
        /// Refus : facture non validée, client sans adresse valide, envoi non configuré ou échoué.
        /// </summary>
        public async Task<BilanGroupe> EnvoyerFacturesAsync(IEnumerable<int>? ids, CancellationToken ct = default)
        {
            var liste = Selection(ids, out var erreur);
            if (liste == null) return BilanGroupe.Vide(erreur!);
            var numeros = await NumerosFacturesAsync(liste);
            int ok = 0; var refus = new List<string>();
            foreach (var id in liste.OrderBy(i => i))
            {
                if (!numeros.TryGetValue(id, out var nom)) { refus.Add($"Facture n° {id} introuvable."); continue; }
                try
                {
                    var b = await _courriel.PreparerAsync(DocumentEnvoye.Facture, id);
                    if (b == null) { refus.Add($"{nom} : introuvable."); continue; }
                    if (!AdresseCourriel.EstValide(b.A)) { refus.Add($"{nom} : le client n'a pas d'adresse e-mail valide."); continue; }
                    await _courriel.EnvoyerAsync(DocumentEnvoye.Facture, id, b.A!, null, b.Objet, b.Texte, ct);
                    ok++;
                }
                catch (InvalidOperationException ex) { refus.Add($"{nom} : {ex.Message}"); }
            }
            return new BilanGroupe(ok, refus, []);
        }

        /// <summary>Crée une facture (brouillon) pour chaque bon de livraison validé coché, comme « Nouvelle facture » à l'unité.</summary>
        public async Task<BilanGroupe> FacturerBonsAsync(IEnumerable<int>? ids)
        {
            var liste = Selection(ids, out var erreur);
            if (liste == null) return BilanGroupe.Vide(erreur!);
            var bons = await _db.BonsLivraison.AsNoTracking().Where(b => liste.Contains(b.ID))
                .OrderBy(b => b.ID).Select(b => new { b.ID, b.Numero, b.Statut }).ToListAsync();
            int ok = 0; var refus = new List<string>(); var crees = new List<int>();
            foreach (var b in bons)
            {
                if (b.Statut != StatutBonLivraison.Valide)
                {
                    refus.Add($"{b.Numero} : {(b.Statut == StatutBonLivraison.Facture ? "déjà facturé" : "doit d'abord être validé")}.");
                    continue;
                }
                try
                {
                    var f = await _factures.CreerDepuisBonLivraisonAsync(b.ID);
                    ok++; crees.Add(f.Id);
                }
                catch (Exception ex) when (ex is InvalidOperationException or DbUpdateException) { refus.Add($"{b.Numero} : {ex.Message}"); }
                _db.ChangeTracker.Clear();
            }
            refus.AddRange(liste.Except(bons.Select(b => b.ID)).Select(id => $"Bon de livraison n° {id} introuvable."));
            return new BilanGroupe(ok, refus, crees);
        }
    }
}
