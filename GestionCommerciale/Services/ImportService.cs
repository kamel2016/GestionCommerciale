using System.ComponentModel.DataAnnotations;
using System.Globalization;
using ClosedXML.Excel;
using GestionCommerciale.Data;
using GestionCommerciale.Enums;
using GestionCommerciale.Models;
using GestionCommerciale.Services.Interface;
using Microsoft.EntityFrameworkCore;

namespace GestionCommerciale.Services
{
    public enum TypeImport { Articles, Clients, Fournisseurs }
    public enum StatutLigne { Cree, Ignore, Erreur }
    public record LigneImport(int Numero, StatutLigne Statut, string Libelle, string Message);
    public record ColonneImport(string Nom, bool Obligatoire, string Aide);

    public class ResultatImport
    {
        public bool Simulation { get; init; }
        public string? ErreurFichier { get; set; }
        public List<LigneImport> Lignes { get; } = new();
        public int Crees => Lignes.Count(l => l.Statut == StatutLigne.Cree);
        public int Ignores => Lignes.Count(l => l.Statut == StatutLigne.Ignore);
        public int Erreurs => Lignes.Count(l => l.Statut == StatutLigne.Erreur);
        public bool Reussi => ErreurFichier == null && Erreurs == 0;
    }

    /// <summary>
    /// Import Excel : tout ou rien, doublons ignorés (jamais de mise à jour). La simulation exécute exactement le même travail puis annule la
    /// transaction. Articles et clients passent par leurs services (mêmes contrôles que les écrans).
    /// </summary>
    public class ImportService
    {
        public const int LignesMaximum = 5000;

        private readonly ApplicationDbContext _db;
        private readonly IArticleService _articles;
        private readonly IClientService _clients;
        private readonly IStockService _stock;

        public ImportService(ApplicationDbContext db, IArticleService articles, IClientService clients, IStockService stock)
        {
            _db = db;
            _articles = articles;
            _clients = clients;
            _stock = stock;
        }

        // ------------------------------------------------------------------ colonnes et modèle

        public static IReadOnlyList<ColonneImport> Colonnes(TypeImport type) => type switch
        {
            TypeImport.Articles => new ColonneImport[]
            {
                new("Reference", true, "Référence unique de l'article"), new("Libelle", true, "Désignation"),
                new("CodeBarre", false, "Unique ; laisser vide s'il n'y en a pas"), new("Categorie", false, "Nom ou code d'une catégorie DÉJÀ créée dans l'application"),
                new("PrixAchatHT", false, "En dinars ; sert de coût de départ du stock"), new("PrixVenteHT", true, "En dinars"), new("PrixVenteTTC", true, "En dinars"),
                new("TauxTVA", true, "En nombre : 19 (et non 0,19 ni 19 %)"), new("Fodec", false, "Oui ou Non (Non par défaut)"), new("Unite", false, "Pièce par défaut"),
                new("Quantite", false, "Stock d'ouverture, nombre entier"), new("StockMin", false, "Seuil d'alerte, nombre entier")
            },
            TypeImport.Clients => new ColonneImport[]
            {
                new("Nom", true, "Nom ou raison sociale"), new("Prenom", false, "Particuliers"), new("ModeFacturation", true, "« En compte » (BL puis facture) ou « Passager » (facture directe)"),
                new("TypeClient", false, "Particulier (par défaut) ou Société"), new("MatriculeFiscale", false, "Unique"), new("Email", false, ""), new("Telephone", false, ""),
                new("Adresse", false, ""), new("Ville", false, ""), new("CodePostal", false, ""), new("Gouvernorat", false, ""),
                new("PlafondCredit", false, "En dinars"), new("DelaiPaiement", false, "En jours"), new("RemiseDefaut", false, "En %, de 0 à 100"),
                new("SoumisRetenue", false, "Oui ou Non (Non par défaut)"), new("TauxRetenue", false, "En % ; taux habituel de l'application si vide")
            },
            _ => new ColonneImport[]
            {
                new("Nom", true, "Raison sociale"), new("MatriculeFiscale", false, "Unique"), new("Email", false, ""), new("Telephone", false, ""),
                new("Adresse", false, ""), new("Ville", false, ""), new("CodePostal", false, ""), new("Gouvernorat", false, ""),
                new("PersonneContact", false, ""), new("DelaiPaiement", false, "En jours")
            }
        };

        public static byte[] Modele(TypeImport type)
        {
            using var classeur = new XLWorkbook();
            var feuille = classeur.AddWorksheet(type.ToString());
            var aide = classeur.AddWorksheet("Aide");
            aide.Cell(1, 1).Value = "Colonne"; aide.Cell(1, 2).Value = "Obligatoire"; aide.Cell(1, 3).Value = "Contenu";
            var colonnes = Colonnes(type);
            for (var i = 0; i < colonnes.Count; i++)
            {
                feuille.Cell(1, i + 1).Value = colonnes[i].Nom;
                aide.Cell(i + 2, 1).Value = colonnes[i].Nom;
                aide.Cell(i + 2, 2).Value = colonnes[i].Obligatoire ? "Oui" : "Non";
                aide.Cell(i + 2, 3).Value = colonnes[i].Aide;
                // Texte : les zéros de tête des codes, matricules et téléphones sont conservés.
                if (colonnes[i].Nom is "Reference" or "CodeBarre" or "MatriculeFiscale" or "Telephone" or "CodePostal")
                    feuille.Column(i + 1).Style.NumberFormat.Format = "@";
            }
            feuille.Row(1).Style.Font.Bold = true;
            aide.Row(1).Style.Font.Bold = true;
            feuille.Columns().Width = 18;
            aide.Columns().AdjustToContents();
            using var flux = new MemoryStream();
            classeur.SaveAs(flux);
            return flux.ToArray();
        }

        // ------------------------------------------------------------------ import

        public async Task<ResultatImport> ImporterAsync(TypeImport type, Stream fichier, bool simulation)
        {
            var resultat = new ResultatImport { Simulation = simulation };
            List<(int Numero, Dictionary<string, string> Valeurs)> lignes;
            try
            {
                lignes = Lire(fichier, type, resultat);
            }
            catch (Exception)
            {
                resultat.ErreurFichier = "Ce fichier n'est pas un classeur Excel (.xlsx) lisible.";
                return resultat;
            }
            if (resultat.ErreurFichier != null) return resultat;

            await using var transaction = await _db.Database.BeginTransactionAsync();
            foreach (var (numero, valeurs) in lignes)
            {
                var ligne = new Ligne(valeurs);
                var (statut, message) = type switch
                {
                    TypeImport.Articles => await ArticleAsync(ligne),
                    TypeImport.Clients => await ClientAsync(ligne),
                    _ => await FournisseurAsync(ligne)
                };
                var libelle = ligne.Texte(type == TypeImport.Articles ? "Reference" : "Nom") ?? "";
                resultat.Lignes.Add(new LigneImport(numero, statut, libelle, message));
            }

            if (!simulation && resultat.Reussi) await transaction.CommitAsync();
            else await transaction.RollbackAsync();
            _db.ChangeTracker.Clear();
            return resultat;
        }

        private static List<(int, Dictionary<string, string>)> Lire(Stream fichier, TypeImport type, ResultatImport resultat)
        {
            var lignes = new List<(int, Dictionary<string, string>)>();
            using var classeur = new XLWorkbook(fichier);
            var feuille = classeur.Worksheets.First();
            var entete = feuille.Row(1).CellsUsed().ToDictionary(c => c.Address.ColumnNumber, c => c.GetString().Trim());
            var colonnes = Colonnes(type);

            var inconnues = entete.Values.Where(n => !colonnes.Any(c => c.Nom.Equals(n, StringComparison.OrdinalIgnoreCase))).ToList();
            var manquantes = colonnes.Where(c => c.Obligatoire && !entete.Values.Contains(c.Nom, StringComparer.OrdinalIgnoreCase)).Select(c => c.Nom).ToList();
            var doubles = entete.Values.GroupBy(n => n, StringComparer.OrdinalIgnoreCase).Where(g => g.Count() > 1).Select(g => g.Key).ToList();
            if (inconnues.Count + manquantes.Count + doubles.Count > 0)
            {
                resultat.ErreurFichier = "En-tête incorrect (utilisez le modèle)."
                    + (manquantes.Count > 0 ? " Colonnes absentes : " + string.Join(", ", manquantes) + "." : "")
                    + (inconnues.Count > 0 ? " Colonnes inconnues : " + string.Join(", ", inconnues) + "." : "")
                    + (doubles.Count > 0 ? " Colonnes en double : " + string.Join(", ", doubles) + "." : "");
                return lignes;
            }

            var derniere = feuille.LastRowUsed()?.RowNumber() ?? 1;
            for (var n = 2; n <= derniere; n++)
            {
                var valeurs = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                foreach (var (colonne, nom) in entete)
                {
                    var v = feuille.Cell(n, colonne).Value;
                    var texte = (v.IsNumber ? v.GetNumber().ToString("0.##########", CultureInfo.InvariantCulture) : v.ToString(CultureInfo.InvariantCulture)).Trim();
                    if (texte.Length > 0) valeurs[nom] = texte;
                }
                if (valeurs.Count > 0) lignes.Add((n, valeurs));
                if (lignes.Count > LignesMaximum)
                {
                    resultat.ErreurFichier = $"Le fichier dépasse {LignesMaximum} lignes : découpez-le.";
                    break;
                }
            }
            return lignes;
        }

        /// <summary>Lecture typée d'une ligne ; les erreurs de format sont accumulées.</summary>
        private sealed class Ligne
        {
            private readonly Dictionary<string, string> _v;
            public List<string> Erreurs { get; } = new();
            public Ligne(Dictionary<string, string> valeurs) => _v = valeurs;

            public string? Texte(string nom) => _v.GetValueOrDefault(nom);

            public decimal Nombre(string nom, decimal defaut = 0m, bool obligatoire = false)
            {
                var t = Texte(nom);
                if (t == null)
                {
                    if (obligatoire) Erreurs.Add($"{nom} : valeur obligatoire.");
                    return defaut;
                }
                var propre = t.Replace(" ", "").Replace(" ", "").Replace(" ", "").Replace(',', '.');
                if (decimal.TryParse(propre, NumberStyles.AllowDecimalPoint | NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var d) && d >= 0)
                    return d;
                Erreurs.Add($"{nom} : « {t} » n'est pas un nombre positif.");
                return defaut;
            }

            public int Entier(string nom)
            {
                var d = Nombre(nom);
                if (d == Math.Truncate(d) && d <= StockService.QuantiteMaximaleParMouvement) return (int)d;
                Erreurs.Add($"{nom} : nombre entier attendu (au plus {StockService.QuantiteMaximaleParMouvement}).");
                return 0;
            }

            public bool OuiNon(string nom)
            {
                var t = Texte(nom)?.ToLowerInvariant();
                if (t is null or "non" or "false" or "0") return false;
                if (t is "oui" or "true" or "1") return true;
                Erreurs.Add($"{nom} : écrivez Oui ou Non.");
                return false;
            }

            public (StatutLigne, string) Echec() => (StatutLigne.Erreur, string.Join(" ", Erreurs));
        }

        private async Task<(StatutLigne, string)> ArticleAsync(Ligne l)
        {
            var reference = l.Texte("Reference") ?? "";
            var cle = reference.ToLower();
            if (cle.Length > 0 && await _db.Articles.AnyAsync(a => a.Reference.Trim().ToLower() == cle))
                return (StatutLigne.Ignore, "Référence déjà existante.");

            var article = new Article
            {
                Reference = reference,
                Libelle = l.Texte("Libelle") ?? "",
                CodeBarre = l.Texte("CodeBarre"),
                Unite = l.Texte("Unite") ?? "Pièce",
                PrixAchatHT = l.Nombre("PrixAchatHT"),
                PrixVenteHT = l.Nombre("PrixVenteHT", obligatoire: true),
                PrixVenteTTC = l.Nombre("PrixVenteTTC", obligatoire: true),
                TauxTVA = l.Nombre("TauxTVA", obligatoire: true),
                Fodec = l.OuiNon("Fodec"),
                StockMin = l.Entier("StockMin")
            };
            var quantite = l.Entier("Quantite");
            // Une cellule au format « pourcentage » vaut 0,19 pour 19 % : refusé plutôt que de facturer à 0,19 %.
            if (article.TauxTVA > 0 && article.TauxTVA < 1) l.Erreurs.Add("TauxTVA : écrivez 19 et non 0,19 ni 19 %.");

            if (l.Texte("Categorie") is { } categorie)
            {
                var nom = categorie.ToLower();
                article.CategoryId = await _db.Categories.Where(c => c.Name.ToLower() == nom || c.Code.ToLower() == nom).Select(c => (int?)c.Id).FirstOrDefaultAsync();
                if (article.CategoryId == null) l.Erreurs.Add($"Catégorie « {categorie} » inconnue : créez-la d'abord.");
            }
            if (l.Erreurs.Count > 0) return l.Echec();

            var creation = await _articles.CreerAsync(article);
            if (!creation.Succes) return (StatutLigne.Erreur, string.Join(" ", creation.Erreurs.Select(e => e.Message)));

            if (quantite > 0)
            {
                var mouvement = await _stock.EnregistrerMouvementManuelAsync(article.ID, TypeMouvementStock.AjustementPositif, quantite, "Stock d'ouverture (import Excel)");
                if (!mouvement.Succes) return (StatutLigne.Erreur, mouvement.Message ?? "Stock refusé.");
                var cree = await _db.Articles.FirstAsync(a => a.ID == article.ID);
                cree.CMUP = cree.PrixAchatHT;
                await _db.SaveChangesAsync();
            }
            return (StatutLigne.Cree, quantite > 0 ? $"Stock d'ouverture : {quantite}." : "");
        }

        private async Task<(StatutLigne, string)> ClientAsync(Ligne l)
        {
            var mode = l.Texte("ModeFacturation")?.ToLowerInvariant().Replace(" ", "") switch
            {
                "encompte" => ModeFacturation.EnCompte,
                "passager" => ModeFacturation.Passager,
                _ => (ModeFacturation?)null
            };
            if (mode == null) l.Erreurs.Add("ModeFacturation : écrivez « En compte » ou « Passager ».");
            var typeClient = l.Texte("TypeClient")?.ToLowerInvariant() switch
            {
                null or "particulier" => TypeClient.Particulier,
                "société" or "societe" => TypeClient.Societe,
                _ => (TypeClient?)null
            };
            if (typeClient == null) l.Erreurs.Add("TypeClient : écrivez Particulier ou Société.");

            var client = new Client
            {
                Code = "CLI-TMP",   // remplacé par le service
                Nom = l.Texte("Nom") ?? "",
                Prenom = l.Texte("Prenom"),
                ModeFacturation = mode ?? ModeFacturation.EnCompte,
                TypeClient = typeClient ?? TypeClient.Particulier,
                MatriculeFiscale = l.Texte("MatriculeFiscale"),
                Email = l.Texte("Email"),
                Telephone = l.Texte("Telephone"),
                Adresse = l.Texte("Adresse"),
                Ville = l.Texte("Ville"),
                CodePostal = l.Texte("CodePostal"),
                Gouvernorat = l.Texte("Gouvernorat"),
                PlafondCredit = l.Nombre("PlafondCredit"),
                DelaiPaiement = l.Entier("DelaiPaiement"),
                RemiseDefaut = l.Nombre("RemiseDefaut"),
                SoumisRetenueSource = l.OuiNon("SoumisRetenue")
            };
            client.TauxRetenueSource = l.Nombre("TauxRetenue", client.TauxRetenueSource);

            var nom = client.Nom.ToLower();
            var prenom = (client.Prenom ?? "").ToLower();
            var matricule = client.MatriculeFiscale?.ToLower();
            if (nom.Length > 0 && await _db.Clients.AnyAsync(c => (c.Nom.ToLower() == nom && (c.Prenom ?? "").ToLower() == prenom)
                    || (matricule != null && c.MatriculeFiscale != null && c.MatriculeFiscale.ToLower() == matricule)))
                return (StatutLigne.Ignore, "Client déjà existant (même nom ou même matricule fiscal).");

            Controler(client, l);
            if (l.Erreurs.Count > 0) return l.Echec();

            var creation = await _clients.CreerAsync(client);
            return creation.Succes ? (StatutLigne.Cree, client.Code) : (StatutLigne.Erreur, string.Join(" ", creation.Erreurs.Select(e => e.Message)));
        }

        private async Task<(StatutLigne, string)> FournisseurAsync(Ligne l)
        {
            var f = new Fournisseur
            {
                Nom = l.Texte("Nom") ?? "",
                MatriculeFiscale = l.Texte("MatriculeFiscale")?.Trim().ToUpperInvariant(),   // S18e : majuscules
                Email = l.Texte("Email"),
                Telephone = l.Texte("Telephone"),
                Adresse = l.Texte("Adresse"),
                Ville = l.Texte("Ville"),
                CodePostal = l.Texte("CodePostal"),
                Gouvernorat = l.Texte("Gouvernorat"),
                PersonneContact = l.Texte("PersonneContact"),
                DelaiPaiement = l.Entier("DelaiPaiement"),
                DateCreation = DateTime.Now
            };

            var nom = f.Nom.ToLower();
            var matricule = f.MatriculeFiscale?.ToLower();
            if (nom.Length > 0 && await _db.Fournisseurs.AnyAsync(x => x.Nom.ToLower() == nom
                    || (matricule != null && x.MatriculeFiscale != null && x.MatriculeFiscale.ToLower() == matricule)))
                return (StatutLigne.Ignore, "Fournisseur déjà existant (même nom ou même matricule fiscal).");

            Controler(f, l);
            if (l.Erreurs.Count > 0) return l.Echec();

            _db.Fournisseurs.Add(f);
            await _db.SaveChangesAsync();
            return (StatutLigne.Cree, "");
        }

        /// <summary>Contrôles des annotations du modèle (obligatoires, longueurs, e-mail, bornes), comme sur les écrans.</summary>
        private static void Controler(object entite, Ligne l)
        {
            var erreurs = new List<ValidationResult>();
            if (!Validator.TryValidateObject(entite, new ValidationContext(entite), erreurs, validateAllProperties: true))
                l.Erreurs.AddRange(erreurs.Select(e => $"{string.Join(", ", e.MemberNames)} : {e.ErrorMessage}"));
        }
    }
}
