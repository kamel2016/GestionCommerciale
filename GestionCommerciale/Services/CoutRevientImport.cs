using GestionCommerciale.Helpers;
using GestionCommerciale.Models;

namespace GestionCommerciale.Services
{
    /// <summary>
    /// S70 : calcul du coût de revient d'un dossier d'importation. Calcul pur (aucun accès à la base), testé seul.
    ///
    /// Pour chaque ligne :
    ///   valeur (DT)        = quantité × prix en devise × cours
    ///   part des charges   = charges fixes réparties selon leur clé + charges variables (taux × valeur, kg, m³ ou unités)
    ///   valeur en douane   = valeur + part des charges cochées « entre dans la valeur en douane »
    ///   droits et taxes    = calculés par code NGP (et taux) sur la valeur en douane du groupe, puis répartis sur ses lignes
    ///   coût de revient    = valeur + part des charges + droits ; unitaire = coût ÷ quantité
    ///   coefficient        = coût de revient ÷ valeur
    /// Tous les montants sont au millime ; une répartition tombe toujours juste (le millime d'écart va aux plus gros restes).
    /// </summary>
    public static class CoutRevientImport
    {
        public sealed record Resultat(bool Succes, string? Erreur, decimal TotalValeur, decimal TotalCharges, decimal TotalDroits,
            decimal TotalCoutRevient, decimal Coefficient, IReadOnlyDictionary<ChargeDossierImport, decimal> MontantParCharge);

        public static Resultat Calculer(DossierImport dossier)
        {
            var lignes = dossier.Lignes.ToList();
            var charges = dossier.Charges.OrderBy(c => c.Ordre).ToList();
            var parCharge = new Dictionary<ChargeDossierImport, decimal>();
            Resultat Erreur(string message) => new(false, message, 0, 0, 0, 0, 0, parCharge);

            if (lignes.Count == 0) return Erreur("Ajoutez au moins un article au dossier.");
            if (dossier.TauxChange <= 0) return Erreur("Le cours de la devise doit être supérieur à zéro.");
            if (lignes.Any(l => l.Quantite <= 0)) return Erreur("Les quantités doivent être supérieures à zéro.");
            if (lignes.Any(l => l.PrixUnitaireDevise < 0 || l.PoidsKg < 0 || l.VolumeM3 < 0 || l.TauxDroits < 0))
                return Erreur("Les prix, poids, volumes et taux ne peuvent pas être négatifs.");
            if (charges.Any(c => c.Montant < 0)) return Erreur("Le montant d'une charge ne peut pas être négatif.");

            foreach (var l in lignes) l.ValeurTnd = CalculTotaux.Arrondir(l.Quantite * l.PrixUnitaireDevise * dossier.TauxChange);
            var totalValeur = lignes.Sum(l => l.ValeurTnd);

            // 1. Charges : part de chaque ligne, et part « valeur en douane ».
            var partCharges = lignes.ToDictionary(l => l, _ => 0m);
            var partDouane = lignes.ToDictionary(l => l, _ => 0m);
            foreach (var c in charges)
            {
                var poids = lignes.Select(l => Base(l, c.Cle)).ToList();
                Dictionary<LigneDossierImport, decimal> parts;
                if (c.Nature == NatureCharge.Fixe)
                {
                    if (c.Montant > 0 && poids.Sum() <= 0)
                        return Erreur($"Charge « {c.Libelle} » : répartition selon {Nom(c.Cle)}, mais aucun article n'a de {Nom(c.Cle)} saisi.");
                    var reparti = Repartir(CalculTotaux.Arrondir(c.Montant), poids);
                    parts = lignes.Select((l, i) => (l, reparti[i])).ToDictionary(x => x.l, x => x.Item2);
                }
                else
                {
                    // Variable : % de la valeur, ou montant par kg / m³ / unité.
                    var diviseur = c.Cle == CleRepartition.Valeur ? 100m : 1m;
                    parts = lignes.Select((l, i) => (l, CalculTotaux.Arrondir(poids[i] * c.Montant / diviseur))).ToDictionary(x => x.l, x => x.Item2);
                }
                foreach (var (l, part) in parts)
                {
                    partCharges[l] += part;
                    if (c.EntreValeurDouane) partDouane[l] += part;
                }
                parCharge[c] = parts.Values.Sum();
            }

            // 2. Droits et taxes par code NGP (une ligne de déclaration par code et par taux).
            foreach (var l in lignes) { l.PartCharges = partCharges[l]; l.ValeurDouane = l.ValeurTnd + partDouane[l]; l.Droits = 0; }
            foreach (var groupe in lignes.GroupBy(l => (Code: (l.CodeNgp ?? "").Trim().ToUpperInvariant(), l.TauxDroits)))
            {
                var membres = groupe.ToList();
                var droits = CalculTotaux.Arrondir(membres.Sum(l => l.ValeurDouane) * groupe.Key.TauxDroits / 100m);
                var reparti = Repartir(droits, membres.Select(l => l.ValeurDouane).ToList());
                for (var i = 0; i < membres.Count; i++) membres[i].Droits = reparti[i];
            }

            // 3. Coût de revient et coefficient.
            foreach (var l in lignes)
            {
                l.CoutRevientTotal = l.ValeurTnd + l.PartCharges + l.Droits;
                l.CoutRevientUnitaire = CalculTotaux.Arrondir(l.CoutRevientTotal / l.Quantite);
                l.Coefficient = l.ValeurTnd > 0 ? Math.Round(l.CoutRevientTotal / l.ValeurTnd, 4, MidpointRounding.AwayFromZero) : 0;
            }
            var totalCout = lignes.Sum(l => l.CoutRevientTotal);
            var coef = totalValeur > 0 ? Math.Round(totalCout / totalValeur, 4, MidpointRounding.AwayFromZero) : 0;
            return new(true, null, totalValeur, lignes.Sum(l => l.PartCharges), lignes.Sum(l => l.Droits), totalCout, coef, parCharge);
        }

        /// <summary>Quantité de la ligne pour une clé : valeur en DT, kg, m³ ou unités.</summary>
        public static decimal Base(LigneDossierImport l, CleRepartition cle) => cle switch
        {
            CleRepartition.Poids => l.PoidsKg,
            CleRepartition.Volume => l.VolumeM3,
            CleRepartition.Quantite => l.Quantite,
            _ => l.ValeurTnd
        };

        public static string Nom(CleRepartition cle) => cle switch
        {
            CleRepartition.Poids => "poids",
            CleRepartition.Volume => "volume",
            CleRepartition.Quantite => "quantité",
            _ => "valeur"
        };

        /// <summary>Clé avec son article : « la valeur », « le poids », « le volume », « la quantité ».</summary>
        public static string NomAvecArticle(CleRepartition cle) => cle switch
        {
            CleRepartition.Poids => "le poids",
            CleRepartition.Volume => "le volume",
            CleRepartition.Quantite => "la quantité",
            _ => "la valeur"
        };

        /// <summary>Unité du montant d'une charge variable, selon sa clé.</summary>
        public static string UniteVariable(CleRepartition cle) => cle switch
        {
            CleRepartition.Poids => "DT / kg",
            CleRepartition.Volume => "DT / m³",
            CleRepartition.Quantite => "DT / unité",
            _ => "% de la valeur"
        };

        /// <summary>Répartit un montant au millime au prorata des poids ; la somme des parts est exactement le montant.
        /// Les millimes d'écart vont aux lignes dont la part exacte a le plus gros reste (à égalité, la première).</summary>
        public static decimal[] Repartir(decimal montant, IReadOnlyList<decimal> poids)
        {
            var n = poids.Count;
            var parts = new decimal[n];
            var total = poids.Sum();
            if (n == 0 || montant == 0 || total <= 0) return parts;
            var millimes = (long)Math.Round(montant * 1000m, MidpointRounding.AwayFromZero);
            var exactes = poids.Select(p => millimes * p / total).ToArray();
            var entiers = exactes.Select(e => (long)Math.Floor(e)).ToArray();
            var reste = millimes - entiers.Sum();
            foreach (var i in Enumerable.Range(0, n).OrderByDescending(i => exactes[i] - entiers[i]).ThenBy(i => i).Take((int)reste))
                entiers[i]++;
            for (var i = 0; i < n; i++) parts[i] = entiers[i] / 1000m;
            return parts;
        }

        /// <summary>Taux de droits proposé pour un code NGP et une provenance : taux de la provenance s'il existe, sinon taux général.</summary>
        public static decimal TauxPropose(CodeNgp? ngp, string? provenance)
        {
            if (ngp == null) return 0;
            var p = (provenance ?? "").Trim();
            var special = p.Length == 0 ? null
                : ngp.Provenances.FirstOrDefault(x => string.Equals(x.Provenance.Trim(), p, StringComparison.OrdinalIgnoreCase));
            return special?.TauxDroits ?? ngp.TauxDroits;
        }
    }
}
