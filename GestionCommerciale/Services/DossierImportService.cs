using GestionCommerciale.Data;
using GestionCommerciale.Models;
using GestionCommerciale.Services.Interface;
using Microsoft.EntityFrameworkCore;

namespace GestionCommerciale.Services
{
    /// <summary>
    /// S70 : dossiers d'importation (coût de revient des marchandises importées).
    /// Brouillon : modifiable, recalculé à chaque enregistrement. Clôturé : coûts figés ; la réception des commandes fournisseur
    /// liées reprend alors ce coût de revient (au lieu du prix + frais d'approche du bon), donc le coût moyen du stock aussi.
    /// </summary>
    public class DossierImportService
    {
        private readonly ApplicationDbContext _db;
        private readonly INumerotationService _numerotation;

        public DossierImportService(ApplicationDbContext db, INumerotationService numerotation)
        {
            _db = db;
            _numerotation = numerotation;
        }

        /// <summary>Crée le dossier (numéro DI-année-n) ou remplace le contenu d'un brouillon, puis recalcule.</summary>
        public async Task<(bool Succes, string? Erreur, int Id)> EnregistrerAsync(DossierImport saisie)
        {
            var erreur = await ControlerAsync(saisie);
            if (erreur != null) return (false, erreur, saisie.Id);

            await using var tx = await _db.Database.BeginTransactionAsync();
            DossierImport dossier;
            if (saisie.Id == 0)
            {
                dossier = new DossierImport { Numero = await _numerotation.ProchainNumeroAsync("DI", saisie.Date) };
                _db.DossiersImport.Add(dossier);
            }
            else
            {
                dossier = await _db.DossiersImport.Include(d => d.Lignes).Include(d => d.Charges).FirstOrDefaultAsync(d => d.Id == saisie.Id)
                          ?? throw new InvalidOperationException("Dossier introuvable.");
                if (dossier.Statut != StatutDossierImport.Brouillon) return (false, "Ce dossier est clôturé : rouvrez-le pour le modifier.", dossier.Id);
                _db.LignesDossierImport.RemoveRange(dossier.Lignes);
                _db.ChargesDossierImport.RemoveRange(dossier.Charges);
                dossier.Lignes.Clear();
                dossier.Charges.Clear();
                dossier.DateModification = DateTime.Now;
            }

            dossier.Date = saisie.Date;
            dossier.FournisseurId = saisie.FournisseurId;
            dossier.Provenance = Nettoyer(saisie.Provenance);
            dossier.ModeChargement = Nettoyer(saisie.ModeChargement);
            dossier.ReferenceDouane = Nettoyer(saisie.ReferenceDouane);
            dossier.DeviseId = saisie.DeviseId;
            dossier.TauxChange = saisie.DeviseId == null ? 1m : saisie.TauxChange;
            dossier.Commentaire = Nettoyer(saisie.Commentaire);
            foreach (var l in saisie.Lignes)
                dossier.Lignes.Add(new LigneDossierImport
                {
                    ArticleId = l.ArticleId, CommandeFournisseurId = l.CommandeFournisseurId, Quantite = l.Quantite,
                    PrixUnitaireDevise = l.PrixUnitaireDevise, PoidsKg = l.PoidsKg, VolumeM3 = l.VolumeM3,
                    CodeNgp = Nettoyer(l.CodeNgp)?.ToUpperInvariant(), TauxDroits = l.TauxDroits
                });
            var ordre = 0;
            foreach (var c in saisie.Charges)
                dossier.Charges.Add(new ChargeDossierImport
                {
                    Libelle = c.Libelle.Trim(), Nature = c.Nature, Cle = c.Cle, Montant = c.Montant,
                    EntreValeurDouane = c.EntreValeurDouane, Ordre = ordre++
                });

            var calcul = CoutRevientImport.Calculer(dossier);
            if (!calcul.Succes) { _db.ChangeTracker.Clear(); return (false, calcul.Erreur, saisie.Id); }
            await _db.SaveChangesAsync();
            await tx.CommitAsync();
            return (true, null, dossier.Id);
        }

        /// <summary>Fige les coûts. Option : le prix d'achat des fiches articles prend le coût de revient unitaire.</summary>
        public async Task<(bool Succes, string? Erreur)> CloturerAsync(int id, bool majPrixAchat, string? utilisateur)
        {
            var dossier = await _db.DossiersImport.Include(d => d.Lignes).ThenInclude(l => l.Article).Include(d => d.Charges)
                .FirstOrDefaultAsync(d => d.Id == id);
            if (dossier == null) return (false, "Dossier introuvable.");
            if (dossier.Statut != StatutDossierImport.Brouillon) return (false, "Ce dossier est déjà clôturé.");
            var calcul = CoutRevientImport.Calculer(dossier);
            if (!calcul.Succes) return (false, calcul.Erreur);

            dossier.Statut = StatutDossierImport.Cloture;
            dossier.DateCloture = DateTime.Now;
            dossier.CloturePar = utilisateur;
            if (majPrixAchat)
                foreach (var g in dossier.Lignes.GroupBy(l => l.ArticleId))
                {
                    // Plusieurs lignes du même article : coût moyen pondéré des lignes.
                    var qte = g.Sum(l => l.Quantite);
                    g.First().Article!.PrixAchatHT = Helpers.CalculTotaux.Arrondir(g.Sum(l => l.CoutRevientTotal) / qte);
                    g.First().Article!.DateModification = DateTime.Now;
                }
            await _db.SaveChangesAsync();
            return (true, null);
        }

        /// <summary>Repasse en brouillon, sauf si une réception a déjà repris ses coûts (le stock a été valorisé avec).</summary>
        public async Task<(bool Succes, string? Erreur)> RouvrirAsync(int id)
        {
            var dossier = await _db.DossiersImport.FirstOrDefaultAsync(d => d.Id == id);
            if (dossier == null) return (false, "Dossier introuvable.");
            if (dossier.Statut != StatutDossierImport.Cloture) return (false, "Ce dossier n'est pas clôturé.");
            var bons = await ReceptionsUtilisantAsync(id);
            if (bons.Count > 0)
                return (false, $"Impossible de rouvrir : le coût de ce dossier a déjà servi à valider {string.Join(", ", bons)}.");
            dossier.Statut = StatutDossierImport.Brouillon;
            dossier.DateCloture = null;
            dossier.CloturePar = null;
            dossier.DateModification = DateTime.Now;
            await _db.SaveChangesAsync();
            return (true, null);
        }

        public async Task<(bool Succes, string? Erreur)> SupprimerAsync(int id)
        {
            var dossier = await _db.DossiersImport.FirstOrDefaultAsync(d => d.Id == id);
            if (dossier == null) return (false, "Dossier introuvable.");
            if (dossier.Statut != StatutDossierImport.Brouillon) return (false, "Seul un brouillon peut être supprimé.");
            _db.DossiersImport.Remove(dossier);   // lignes et charges supprimées en cascade
            await _db.SaveChangesAsync();
            return (true, null);
        }

        /// <summary>Numéros des bons de réception validés qui ont repris le coût de ce dossier.</summary>
        public async Task<List<string>> ReceptionsUtilisantAsync(int dossierId) =>
            await _db.Set<LigneBonReception>().Where(l => l.DossierImportId == dossierId)
                .Join(_db.BonsReception.Where(b => b.Statut != Enums.StatutBonReception.Annule), l => l.BonReceptionId, b => b.Id, (l, b) => b.NumeroInterne)
                .Distinct().OrderBy(n => n).ToListAsync();

        /// <summary>
        /// Coût de revient à reprendre à la réception d'une commande : pour chaque article, la ligne du dossier clôturé le plus récent
        /// rattachée à cette commande (coût moyen pondéré si l'article y figure sur plusieurs lignes).
        /// </summary>
        public static async Task<Dictionary<int, (int DossierId, decimal Cout)>> CoutsPourCommandeAsync(ApplicationDbContext db, int commandeId)
        {
            var lignes = await db.LignesDossierImport.AsNoTracking()
                .Where(l => l.CommandeFournisseurId == commandeId && l.DossierImport!.Statut == StatutDossierImport.Cloture)
                .Select(l => new { l.ArticleId, l.DossierImportId, l.Quantite, l.CoutRevientTotal, l.DossierImport!.DateCloture })
                .ToListAsync();
            return lignes.GroupBy(l => l.ArticleId).ToDictionary(g => g.Key, g =>
            {
                var dossier = g.OrderByDescending(l => l.DateCloture).ThenByDescending(l => l.DossierImportId).First().DossierImportId;
                var siennes = g.Where(l => l.DossierImportId == dossier).ToList();
                return (dossier, Helpers.CalculTotaux.Arrondir(siennes.Sum(l => l.CoutRevientTotal) / siennes.Sum(l => l.Quantite)));
            });
        }

        private async Task<string?> ControlerAsync(DossierImport d)
        {
            if (d.Date == default) return "La date est obligatoire.";
            if (d.DeviseId != null)
            {
                if (!await _db.Devises.AnyAsync(x => x.Id == d.DeviseId)) return "Devise introuvable.";
                if (d.TauxChange <= 0) return "Saisissez le cours de la devise (1 unité = combien de dinars).";
            }
            if (d.FournisseurId != null && !await _db.Fournisseurs.AnyAsync(f => f.Id == d.FournisseurId)) return "Fournisseur introuvable.";
            if (d.Lignes.Count == 0) return "Ajoutez au moins un article au dossier.";
            var ids = d.Lignes.Select(l => l.ArticleId).Distinct().ToList();
            if (await _db.Articles.CountAsync(a => ids.Contains(a.ID)) != ids.Count) return "Un article du dossier est introuvable.";
            var commandes = d.Lignes.Where(l => l.CommandeFournisseurId != null).Select(l => l.CommandeFournisseurId!.Value).Distinct().ToList();
            if (await _db.CommandesFournisseur.CountAsync(c => commandes.Contains(c.Id)) != commandes.Count) return "Une commande fournisseur du dossier est introuvable.";
            if (d.Charges.Any(c => string.IsNullOrWhiteSpace(c.Libelle))) return "Chaque charge doit avoir un libellé.";
            if (d.Charges.Any(c => c.Libelle.Trim().Length > 100)) return "Le libellé d'une charge ne doit pas dépasser 100 caractères.";
            if (d.Charges.Any(c => !Enum.IsDefined(c.Nature) || !Enum.IsDefined(c.Cle))) return "Type ou répartition de charge inconnu.";
            if (d.Lignes.Any(l => (l.CodeNgp ?? "").Trim().Length > 20)) return "Un code NGP ne doit pas dépasser 20 caractères.";
            return null;
        }

        private static string? Nettoyer(string? texte) => string.IsNullOrWhiteSpace(texte) ? null : texte.Trim();
    }
}
