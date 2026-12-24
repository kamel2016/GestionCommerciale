using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using ClosedXML.Excel;
using GestionCommerciale.Data;
using GestionCommerciale.Helpers;
using GestionCommerciale.Models;
using GestionCommerciale.Models.Enums;
using Microsoft.EntityFrameworkCore;

namespace GestionCommerciale.Services
{
    public sealed record LigneLue(DateTime Date, string Libelle, string? Reference, decimal Montant);
    public sealed record ReleveLu(IReadOnlyList<LigneLue> Lignes, string? Erreur, int LignesIgnorees = 0);
    public sealed record ResultatImportBanque(int Ajoutees, int Doublons, int RapprocheesAuto);

    /// <summary>Pièce de l'application qui peut correspondre à une ligne du relevé. Cle : « R:12 » règlement, « B:REM-2026-00003 » remise, « P:7 » paiement fournisseur.</summary>
    public sealed record Candidat(string Cle, DateTime Date, string Libelle, decimal Montant, int Ecart, bool ReferenceTrouvee)
    {
        public int Score => 100 - Math.Abs(Ecart) * 2 + (ReferenceTrouvee ? 40 : 0);
    }

    /// <summary>
    /// S62 : rapprochement bancaire. On importe le relevé de la banque (Excel ou CSV), puis chaque opération est reliée à
    /// la pièce correspondante : remise de chèques/traites, règlement client (virement, carte, versement d'espèces,
    /// effet encaissé seul) ou paiement fournisseur. Le montant doit être identique au millime ; la date de la pièce doit
    /// tomber entre 5 jours après et 15 jours avant l'opération bancaire (supposé, à confirmer selon vos banques).
    /// </summary>
    public sealed class RapprochementService
    {
        public const int JoursAvant = 15;   // la pièce peut précéder l'opération bancaire de 15 jours (chèque remis, virement annoncé)
        public const int JoursApres = 5;    // ou la suivre de 5 jours (saisie tardive)
        private readonly ApplicationDbContext _db;
        public RapprochementService(ApplicationDbContext db) => _db = db;

        // ===================================== Lecture du relevé =====================================

        public static ReleveLu Lire(Stream flux, string nomFichier)
        {
            List<string[]> lignes;
            try
            {
                lignes = Path.GetExtension(nomFichier).ToLowerInvariant() switch
                {
                    ".xlsx" => LireExcel(flux),
                    ".csv" or ".txt" => LireCsv(flux),
                    _ => throw new FormatException("Format non pris en charge : envoyez le relevé en Excel (.xlsx) ou en CSV.")
                };
            }
            catch (FormatException ex) { return new([], ex.Message); }
            catch (Exception) { return new([], "Le fichier n'a pas pu être lu. Vérifiez qu'il s'agit bien d'un relevé exporté en Excel ou en CSV."); }
            return Interpreter(lignes);
        }

        private static List<string[]> LireExcel(Stream flux)
        {
            using var classeur = new XLWorkbook(flux);
            var feuille = classeur.Worksheets.First();
            var plage = feuille.RangeUsed();
            if (plage == null) return [];
            var res = new List<string[]>();
            foreach (var ligne in plage.RowsUsed())
                res.Add(ligne.Cells(1, plage.ColumnCount()).Select(c => c.DataType == XLDataType.DateTime
                    ? c.GetDateTime().ToString("dd/MM/yyyy", CultureInfo.InvariantCulture)
                    : c.DataType == XLDataType.Number ? c.GetDouble().ToString(CultureInfo.InvariantCulture) : c.GetFormattedString()).ToArray());
            return res;
        }

        private static List<string[]> LireCsv(Stream flux)
        {
            using var lecteur = new StreamReader(flux, Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
            var texte = lecteur.ReadToEnd();
            var lignes = texte.Split('\n').Select(l => l.TrimEnd('\r')).Where(l => l.Trim().Length > 0).ToList();
            if (lignes.Count == 0) return [];
            // Séparateur : celui qui revient le plus dans les premières lignes (point-virgule, tabulation ou virgule).
            var sep = new[] { ';', '\t', ',' }.OrderByDescending(s => lignes.Take(10).Sum(l => l.Count(ch => ch == s))).First();
            return lignes.Select(l => DecouperCsv(l, sep)).ToList();
        }

        private static string[] DecouperCsv(string ligne, char sep)
        {
            var champs = new List<string>(); var sb = new StringBuilder(); var guillemets = false;
            for (var i = 0; i < ligne.Length; i++)
            {
                var c = ligne[i];
                if (c == '"') { if (guillemets && i + 1 < ligne.Length && ligne[i + 1] == '"') { sb.Append('"'); i++; } else guillemets = !guillemets; }
                else if (c == sep && !guillemets) { champs.Add(sb.ToString().Trim()); sb.Clear(); }
                else sb.Append(c);
            }
            champs.Add(sb.ToString().Trim());
            return champs.ToArray();
        }

        private static string Normaliser(string s) => new string(s.Normalize(NormalizationForm.FormD).Where(c => CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark).ToArray()).ToLowerInvariant().Trim();

        /// <summary>Trouve la ligne d'en-tête (Date, Libellé, Débit, Crédit ou Montant, Référence) puis lit les opérations.</summary>
        public static ReleveLu Interpreter(IReadOnlyList<string[]> lignes)
        {
            int entete = -1, cDate = -1, cLib = -1, cRef = -1, cDeb = -1, cCre = -1, cMnt = -1;
            for (var i = 0; i < Math.Min(lignes.Count, 30) && entete < 0; i++)
            {
                var t = lignes[i].Select(Normaliser).ToArray();
                int Col(Func<string, bool> f) => Array.FindIndex(t, x => f(x));
                var d = Col(x => x.StartsWith("date") && !x.Contains("valeur"));
                if (d < 0) d = Col(x => x.StartsWith("date"));
                var deb = Col(x => x.StartsWith("debit"));
                var cre = Col(x => x.StartsWith("credit"));
                var mnt = Col(x => x.StartsWith("montant"));
                if (d < 0 || (mnt < 0 && (deb < 0 || cre < 0))) continue;
                entete = i; cDate = d; cDeb = deb; cCre = cre; cMnt = deb >= 0 && cre >= 0 ? -1 : mnt;
                cLib = Col(x => !x.StartsWith("date") && (x.StartsWith("libell") || x.Contains("operation") || x.StartsWith("designation") || x.StartsWith("description") || x.StartsWith("motif") || x.StartsWith("nature")));
                cRef = Col(x => x.StartsWith("ref") || x.StartsWith("n°") || x.StartsWith("numero") || x.StartsWith("piece"));
            }
            if (entete < 0)
                return new([], "Colonnes introuvables : le relevé doit avoir une ligne de titres avec « Date », « Libellé » et soit « Débit » et « Crédit », soit « Montant ».");

            var res = new List<LigneLue>(); var ignorees = 0;
            for (var i = entete + 1; i < lignes.Count; i++)
            {
                var l = lignes[i];
                string Cell(int c) => c >= 0 && c < l.Length ? l[c] : "";
                if (!LireDate(Cell(cDate), out var date)) { ignorees++; continue; }   // lignes de solde, totaux, titres de page
                decimal montant;
                if (cMnt >= 0) { if (!LireMontant(Cell(cMnt), out montant)) { ignorees++; continue; } }
                else
                {
                    var okD = LireMontant(Cell(cDeb), out var deb); var okC = LireMontant(Cell(cCre), out var cre);
                    if (!okD && !okC) { ignorees++; continue; }
                    montant = Math.Abs(cre) - Math.Abs(deb);
                }
                if (montant == 0) { ignorees++; continue; }
                var lib = Cell(cLib); var reference = Cell(cRef);
                res.Add(new(date, lib.Length > 250 ? lib[..250] : lib, string.IsNullOrWhiteSpace(reference) ? null : reference.Length > 60 ? reference[..60] : reference, CalculTotaux.Arrondir(montant)));
            }
            return res.Count == 0 ? new([], "Aucune opération n'a été trouvée sous la ligne de titres.", ignorees) : new(res, null, ignorees);
        }

        private static readonly string[] FormatsDate = ["dd/MM/yyyy", "d/M/yyyy", "dd-MM-yyyy", "dd.MM.yyyy", "yyyy-MM-dd", "dd/MM/yy", "d/M/yy", "yyyy-MM-dd HH:mm:ss", "dd/MM/yyyy HH:mm:ss"];
        public static bool LireDate(string s, out DateTime date)
            => DateTime.TryParseExact(s.Trim(), FormatsDate, CultureInfo.InvariantCulture, DateTimeStyles.None, out date) && date.Year is > 2000 and < 2100;

        /// <summary>« 1 234,567 », « 1.234,567 », « 1,234.567 », « -12.5 », « (12,500) », « 12,500 DT ».</summary>
        public static bool LireMontant(string s, out decimal montant)
        {
            montant = 0;
            var t = new string(s.Where(c => char.IsDigit(c) || c is ',' or '.' or '-' or '(').ToArray());
            if (t.Length == 0 || !t.Any(char.IsDigit)) return false;
            var negatif = t.StartsWith('-') || t.StartsWith('(') || s.TrimEnd().EndsWith('-');
            t = t.Replace("-", "").Replace("(", "");
            int v = t.LastIndexOf(','), p = t.LastIndexOf('.');
            if (v >= 0 && p >= 0) t = v > p ? t.Replace(".", "").Replace(',', '.') : t.Replace(",", "");
            else if (v >= 0) t = t.Count(c => c == ',') > 1 ? t.Replace(",", "") : t.Replace(',', '.');
            else if (p >= 0 && t.Count(c => c == '.') > 1) t = t.Replace(".", "");
            if (!decimal.TryParse(t, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out montant)) return false;
            if (negatif) montant = -montant;
            return true;
        }

        // ===================================== Import =====================================

        public async Task<ResultatImportBanque> ImporterAsync(string compte, IReadOnlyList<LigneLue> lignes, string? utilisateur)
        {
            compte = string.IsNullOrWhiteSpace(compte) ? "Banque" : compte.Trim();
            if (compte.Length > 60) compte = compte[..60];
            var lot = DateTime.Now.ToString("yyyyMMddHHmmss") + "-" + Guid.NewGuid().ToString("N")[..6];
            var vues = new Dictionary<string, int>();
            var nouvelles = new List<LigneBanque>();
            foreach (var l in lignes)
            {
                var base_ = $"{compte}|{l.Date:yyyyMMdd}|{l.Montant.ToString(CultureInfo.InvariantCulture)}|{Normaliser(l.Libelle)}";
                vues[base_] = vues.GetValueOrDefault(base_) + 1;   // deux opérations identiques le même jour restent deux lignes
                var empreinte = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(base_ + "|" + vues[base_])));
                nouvelles.Add(new LigneBanque { Compte = compte, Date = l.Date, Libelle = l.Libelle, Reference = l.Reference, Montant = l.Montant, Empreinte = empreinte, Lot = lot });
            }
            var empreintes = nouvelles.Select(n => n.Empreinte).ToList();
            var existantes = (await _db.LignesBanque.Where(x => empreintes.Contains(x.Empreinte)).Select(x => x.Empreinte).ToListAsync()).ToHashSet();
            var ajout = nouvelles.Where(n => !existantes.Contains(n.Empreinte)).ToList();
            _db.LignesBanque.AddRange(ajout);
            await _db.SaveChangesAsync();
            var auto = await RapprocherAutomatiquementAsync(utilisateur);
            return new(ajout.Count, nouvelles.Count - ajout.Count, auto);
        }

        // ===================================== Propositions =====================================

        public async Task<IReadOnlyList<Candidat>> CandidatsAsync(LigneBanque ligne)
            => (await CandidatsAsync([ligne]))[ligne.Id];

        public async Task<Dictionary<int, List<Candidat>>> CandidatsAsync(IReadOnlyList<LigneBanque> lignes)
        {
            var res = lignes.ToDictionary(l => l.Id, _ => new List<Candidat>());
            if (lignes.Count == 0) return res;
            var min = lignes.Min(l => l.Date).AddDays(-JoursAvant);
            var max = lignes.Max(l => l.Date).AddDays(JoursApres);
            var prisR = _db.LignesBanque.Where(x => x.ReglementId != null).Select(x => x.ReglementId);
            var prisB = _db.LignesBanque.Where(x => x.NumeroRemise != null).Select(x => x.NumeroRemise);
            var prisP = _db.LignesBanque.Where(x => x.PaiementFournisseurId != null).Select(x => x.PaiementFournisseurId);

            var credits = lignes.Where(l => l.Montant > 0).ToList();
            var debits = lignes.Where(l => l.Montant < 0).ToList();

            if (credits.Count > 0)
            {
                // Remises en banque : un seul crédit pour tout le bordereau. Les effets revenus impayés ont bien été crédités d'abord.
                var remises = (await _db.Reglements.AsNoTracking()
                        .Where(r => r.NumeroRemise != null && r.DateRemise >= min && r.DateRemise <= max && (!r.Annule || r.Impaye) && !prisB.Contains(r.NumeroRemise))
                        .Select(r => new { r.NumeroRemise, r.DateRemise, r.Montant, r.BanqueRemise })
                        .ToListAsync())
                    .GroupBy(r => r.NumeroRemise!)
                    .Select(g => new { Numero = g.Key, Date = g.Max(x => x.DateRemise!.Value), Montant = g.Sum(x => x.Montant), Nb = g.Count(), Banque = g.First().BanqueRemise })
                    .ToList();
                // Règlements versés directement sur le compte : virement, carte, espèces versées, effet encaissé hors bordereau.
                var reglements = await _db.Reglements.AsNoTracking()
                    .Where(r => !r.Annule && r.Montant > 0 && r.NumeroRemise == null && !prisR.Contains(r.Id)
                             && ((r.Mode == ModeReglement.Virement || r.Mode == ModeReglement.Carte || r.Mode == ModeReglement.Especes) && r.DateReglement >= min && r.DateReglement <= max
                                 || (r.Mode == ModeReglement.Cheque || r.Mode == ModeReglement.Traite) && r.DateEncaissement >= min && r.DateEncaissement <= max))
                    .Select(r => new { r.Id, r.Mode, r.Reference, r.Montant, Date = r.DateEncaissement ?? r.DateReglement, Client = r.Facture.Client != null ? r.Facture.Client.Nom : "", Facture = r.Facture.Numero })
                    .ToListAsync();
                foreach (var l in credits)
                {
                    var lib = Normaliser(l.Libelle + " " + l.Reference);
                    foreach (var b in remises.Where(b => b.Montant == l.Montant && Dans(b.Date, l.Date)))
                        res[l.Id].Add(new($"B:{b.Numero}", b.Date, $"Remise {b.Numero} : {b.Nb} effet{(b.Nb > 1 ? "s" : "")}" + (b.Banque != null ? $" ({b.Banque})" : ""), b.Montant, Ecart(b.Date, l.Date), Contient(lib, b.Numero)));
                    foreach (var r in reglements.Where(r => r.Montant == l.Montant && Dans(r.Date, l.Date)))
                        res[l.Id].Add(new($"R:{r.Id}", r.Date, $"{r.Mode.Libelle()}{(r.Reference != null ? " " + r.Reference : "")} de {r.Client}, facture {r.Facture}", r.Montant, Ecart(r.Date, l.Date),
                            Contient(lib, r.Reference) || Contient(lib, r.Client)));
                }
            }
            if (debits.Count > 0)
            {
                var paiements = await _db.PaiementsFournisseur.AsNoTracking()
                    .Where(p => !p.Annule && p.Montant > 0 && !prisP.Contains(p.Id) && (p.DateEcheance ?? p.DatePaiement) >= min && (p.DateEcheance ?? p.DatePaiement) <= max)
                    .Select(p => new { p.Id, p.Mode, p.Reference, p.Montant, Date = p.DateEcheance ?? p.DatePaiement, Fournisseur = p.FactureAchat.Fournisseur.Nom, Facture = p.FactureAchat.Numero })
                    .ToListAsync();
                foreach (var l in debits)
                {
                    var lib = Normaliser(l.Libelle + " " + l.Reference);
                    foreach (var p in paiements.Where(p => p.Montant == -l.Montant && Dans(p.Date, l.Date)))
                        res[l.Id].Add(new($"P:{p.Id}", p.Date, $"{p.Mode.Libelle()}{(p.Reference != null ? " " + p.Reference : "")} à {p.Fournisseur}, facture {p.Facture}", -p.Montant, Ecart(p.Date, l.Date),
                            Contient(lib, p.Reference) || Contient(lib, p.Fournisseur)));
                }
            }
            foreach (var k in res.Keys) res[k] = res[k].OrderByDescending(c => c.Score).ToList();
            return res;
        }

        private static bool Dans(DateTime piece, DateTime banque) => piece.Date >= banque.Date.AddDays(-JoursAvant) && piece.Date <= banque.Date.AddDays(JoursApres);
        private static int Ecart(DateTime piece, DateTime banque) => (int)(banque.Date - piece.Date).TotalDays;
        private static bool Contient(string libelle, string? mot)
        {
            if (string.IsNullOrWhiteSpace(mot)) return false;
            var m = Normaliser(mot);
            return m.Length >= 4 && libelle.Contains(m);
        }

        // ===================================== Rapprochement =====================================

        /// <summary>Relie automatiquement une ligne quand une seule pièce convient, ou quand une seule porte la référence dans le libellé.</summary>
        public async Task<int> RapprocherAutomatiquementAsync(string? utilisateur)
        {
            var lignes = await _db.LignesBanque.Where(l => l.Statut == StatutLigneBanque.ARapprocher).OrderBy(l => l.Date).ToListAsync();
            var candidats = await CandidatsAsync(lignes);
            // Combien de lignes du relevé chaque pièce pourrait-elle justifier ? Si plus d'une, on laisse l'utilisateur choisir.
            var demandes = candidats.Values.SelectMany(c => c.Select(x => x.Cle)).GroupBy(k => k).ToDictionary(g => g.Key, g => g.Count());
            var n = 0;
            foreach (var l in lignes)
            {
                var c = candidats[l.Id];
                var avecRef = c.Where(x => x.ReferenceTrouvee).ToList();
                var choix = c.Count == 1 ? c[0] : avecRef.Count == 1 ? avecRef[0] : null;
                if (choix == null || demandes[choix.Cle] > 1) continue;
                Relier(l, choix.Cle, utilisateur, automatique: true);
                n++;
            }
            await _db.SaveChangesAsync();
            return n;
        }

        public async Task<string?> RapprocherAsync(int ligneId, string cle, string? utilisateur)
        {
            var l = await _db.LignesBanque.FirstOrDefaultAsync(x => x.Id == ligneId);
            if (l == null) return "Ligne introuvable.";
            if (l.Statut != StatutLigneBanque.ARapprocher) return "Cette ligne est déjà traitée.";
            var c = await CandidatsAsync(l);
            if (!c.Any(x => x.Cle == cle)) return "Cette pièce ne correspond pas (montant, date) ou est déjà rapprochée.";
            Relier(l, cle, utilisateur, automatique: false);
            await _db.SaveChangesAsync();
            return null;
        }

        private static void Relier(LigneBanque l, string cle, string? utilisateur, bool automatique)
        {
            var valeur = cle[2..];
            switch (cle[0])
            {
                case 'R': l.ReglementId = int.Parse(valeur, CultureInfo.InvariantCulture); break;
                case 'B': l.NumeroRemise = valeur; break;
                case 'P': l.PaiementFournisseurId = int.Parse(valeur, CultureInfo.InvariantCulture); break;
                default: throw new ArgumentException("Clé inconnue", nameof(cle));
            }
            l.Statut = StatutLigneBanque.Rapprochee; l.Automatique = automatique;
            l.RapprochePar = utilisateur; l.DateRapprochement = DateTime.Now;
        }

        /// <summary>Frais, agios, commissions, virement interne… : ligne justifiée sans pièce de l'application.</summary>
        public async Task<string?> SansPieceAsync(int ligneId, string? commentaire, string? utilisateur)
        {
            var l = await _db.LignesBanque.FirstOrDefaultAsync(x => x.Id == ligneId);
            if (l == null) return "Ligne introuvable.";
            if (l.Statut != StatutLigneBanque.ARapprocher) return "Cette ligne est déjà traitée.";
            commentaire = commentaire?.Trim();
            if (string.IsNullOrEmpty(commentaire)) return "Indiquez ce que représente cette opération (frais bancaires, agios…).";
            l.Statut = StatutLigneBanque.Ignoree; l.Commentaire = commentaire.Length > 250 ? commentaire[..250] : commentaire;
            l.RapprochePar = utilisateur; l.DateRapprochement = DateTime.Now; l.Automatique = false;
            await _db.SaveChangesAsync();
            return null;
        }

        public async Task<string?> DefaireAsync(int ligneId)
        {
            var l = await _db.LignesBanque.FirstOrDefaultAsync(x => x.Id == ligneId);
            if (l == null) return "Ligne introuvable.";
            l.Statut = StatutLigneBanque.ARapprocher; l.ReglementId = null; l.NumeroRemise = null; l.PaiementFournisseurId = null;
            l.Commentaire = null; l.Automatique = false; l.RapprochePar = null; l.DateRapprochement = null;
            await _db.SaveChangesAsync();
            return null;
        }

        // ===================================== Pièces absentes du relevé =====================================

        public sealed record PieceNonVue(string Cle, DateTime Date, string Libelle, decimal Montant);

        /// <summary>
        /// Virements, remises et paiements fournisseurs de la période couverte par les relevés importés, vieux de plus de 15 jours,
        /// que la banque n'a toujours pas passés : à vérifier (oubli de remise, chèque perdu, virement annoncé jamais reçu).
        /// </summary>
        public async Task<IReadOnlyList<PieceNonVue>> PiecesNonVuesAsync(DateTime aujourdhui)
        {
            if (!await _db.LignesBanque.AnyAsync()) return [];
            var debut = await _db.LignesBanque.MinAsync(l => l.Date);
            var limite = aujourdhui.Date.AddDays(-JoursAvant);
            var res = new List<PieceNonVue>();
            var prisR = _db.LignesBanque.Where(x => x.ReglementId != null).Select(x => x.ReglementId);
            var prisB = _db.LignesBanque.Where(x => x.NumeroRemise != null).Select(x => x.NumeroRemise);
            var prisP = _db.LignesBanque.Where(x => x.PaiementFournisseurId != null).Select(x => x.PaiementFournisseurId);
            res.AddRange((await _db.Reglements.AsNoTracking()
                    .Where(r => r.NumeroRemise != null && r.DateRemise >= debut && r.DateRemise <= limite && (!r.Annule || r.Impaye) && !prisB.Contains(r.NumeroRemise))
                    .Select(r => new { r.NumeroRemise, r.DateRemise, r.Montant }).ToListAsync())
                .GroupBy(r => r.NumeroRemise!)
                .Select(g => new PieceNonVue($"B:{g.Key}", g.Max(x => x.DateRemise!.Value), $"Remise {g.Key} ({g.Count()} effet{(g.Count() > 1 ? "s" : "")})", g.Sum(x => x.Montant))));
            res.AddRange(await _db.Reglements.AsNoTracking()
                .Where(r => !r.Annule && r.Montant > 0 && r.NumeroRemise == null && r.Mode == ModeReglement.Virement && r.DateReglement >= debut && r.DateReglement <= limite && !prisR.Contains(r.Id))
                .Select(r => new PieceNonVue("R:" + r.Id, r.DateReglement, "Virement de " + (r.Facture.Client != null ? r.Facture.Client.Nom : "") + ", facture " + r.Facture.Numero, r.Montant))
                .ToListAsync());
            res.AddRange(await _db.PaiementsFournisseur.AsNoTracking()
                .Where(p => !p.Annule && p.Montant > 0 && p.Mode != ModeReglement.Especes && (p.DateEcheance ?? p.DatePaiement) >= debut && (p.DateEcheance ?? p.DatePaiement) <= limite && !prisP.Contains(p.Id))
                .Select(p => new PieceNonVue("P:" + p.Id, p.DateEcheance ?? p.DatePaiement, "Paiement à " + p.FactureAchat.Fournisseur.Nom + ", facture " + p.FactureAchat.Numero, -p.Montant))
                .ToListAsync());
            return res.OrderBy(p => p.Date).ToList();
        }
    }
}
