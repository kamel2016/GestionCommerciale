using GestionCommerciale.Data;
using GestionCommerciale.Enums;
using GestionCommerciale.Helpers;
using GestionCommerciale.Models;
using Microsoft.EntityFrameworkCore;

namespace GestionCommerciale.Services
{
    public record LigneImprimee(string Designation, decimal Quantite, decimal PrixUnitaireHt, decimal RemisePourcent, decimal TauxTva, decimal TotalHt);

    /// <summary>Tout ce qui est écrit sur une facture ou un avoir imprimé (préparé à part du dessin pour pouvoir être vérifié).</summary>
    public class DocumentImprimable
    {
        public string Titre { get; init; } = "";
        public string Numero { get; init; } = "";
        public DateTime Date { get; init; }
        public DateTime? Echeance { get; init; }
        public string? Filigrane { get; init; }
        public string? Reference { get; init; }
        public string? Motif { get; init; }

        public ParametresSociete Societe { get; init; } = new();
        public string ClientNom { get; init; } = "";
        public string? ClientAdresse { get; init; }
        public string? ClientMatricule { get; init; }

        public List<LigneImprimee> Lignes { get; init; } = new();
        public List<LigneTVA> RecapTva { get; init; } = new();

        public decimal RemiseGlobalePourcent { get; init; }
        public decimal TotalHt { get; init; }
        public decimal Fodec { get; init; }
        public decimal TotalTva { get; init; }
        public decimal Timbre { get; init; }
        public decimal TotalTtc { get; init; }

        /// <summary>Net à payer = TTC (décision de l'utilisateur) : règlements et avoirs postérieurs ne changent pas la facture imprimée.</summary>
        public decimal NetAPayer => TotalTtc;
        public decimal Retenue { get; init; }
        public decimal TauxRetenue { get; init; }
        public decimal AEncaisser => TotalTtc - Retenue;

        public string MontantEnLettres => Helpers.MontantEnLettres.ConvertirDinars(TotalTtc);

        /// <summary>Libellé de la date sous le numéro (« Échéance » sur une facture, « Valable jusqu'au » sur un devis).</summary>
        public string LibelleEcheance { get; init; } = "Échéance";
        /// <summary>Libellé du total final : « NET À PAYER » (facture), « TOTAL TTC » (avoir, devis).</summary>
        public string LibelleTotalFinal { get; init; } = "NET À PAYER";
        /// <summary>Début de la phrase « Arrêté… à la somme de ».</summary>
        public string Arrete { get; init; } = "Arrêtée la présente facture";
        /// <summary>S43 : libellés en français et en arabe (réglage de la société, ou client de langue arabe).</summary>
        public bool Bilingue { get; init; }
        /// <summary>Mentions imprimées sous le total (conditions d'un devis…).</summary>
        public List<string> Mentions { get; init; } = new();
    }

    public class DocumentImprimableFactory
    {
        private readonly ApplicationDbContext _db;
        public DocumentImprimableFactory(ApplicationDbContext db) => _db = db;

        public async Task<DocumentImprimable> FactureAsync(int id)
        {
            var f = await _db.Factures.AsNoTracking().Include(x => x.Client).Include(x => x.Lignes)
                .FirstOrDefaultAsync(x => x.Id == id) ?? throw new InvalidOperationException("Facture introuvable.");
            var societe = await SocieteAsync();

            // Récapitulatif TVA : seulement pour la règle 2, et seulement s'il retombe exactement sur la TVA enregistrée.
            var recap = f.RegleCalcul < 2 ? new List<LigneTVA>() : Recap(
                f.Lignes.Select(l => (l.TotalHt, l.TauxTva, l.SoumiseFodec)), f.RemiseGlobalePourcent,
                f.TauxFodec ?? societe.TauxFodec, f.BaseTvaInclutFodec ?? societe.BaseTvaInclutFodec, f.TotalTva);

            return new DocumentImprimable
            {
                Titre = "FACTURE",
                Bilingue = Bilingue(societe, f.Client),
                Numero = string.IsNullOrEmpty(f.Numero) ? "BROUILLON" : f.Numero,
                Date = f.Date,
                Echeance = f.DateEcheance,
                Filigrane = f.Statut == StatutFacture.Brouillon ? "BROUILLON" : f.Statut == StatutFacture.Annulee ? "ANNULÉE" : null,
                Societe = societe,
                ClientNom = f.Client?.Nom ?? "", ClientAdresse = f.Client?.Adresse, ClientMatricule = f.Client?.MatriculeFiscale,
                Lignes = f.Lignes.OrderBy(l => l.Id).Select(l => new LigneImprimee(l.Designation, l.Quantite, l.PrixUnitaireHt, l.RemisePourcent, l.TauxTva, l.TotalHt)).ToList(),
                RecapTva = recap,
                RemiseGlobalePourcent = f.RemiseGlobalePourcent,
                TotalHt = f.TotalHt, Fodec = f.MontantFodec, TotalTva = f.TotalTva, Timbre = f.TimbreFiscal, TotalTtc = f.TotalTtc,
                Retenue = f.RetenueSourceApplicable ? f.MontantRetenueSource : 0m,
                TauxRetenue = f.RetenueSourceApplicable ? f.TauxRetenueSource : 0m
            };
        }

        public async Task<DocumentImprimable> AvoirAsync(int id)
        {
            var a = await _db.Avoirs.AsNoTracking().Include(x => x.Client).Include(x => x.Facture).Include(x => x.Lignes)
                .FirstOrDefaultAsync(x => x.Id == id) ?? throw new InvalidOperationException("Avoir introuvable.");

            var societeAvoir = await SocieteAsync();
            return new DocumentImprimable
            {
                Titre = "AVOIR",
                Bilingue = Bilingue(societeAvoir, a.Client),
                LibelleTotalFinal = "TOTAL TTC",
                Arrete = "Arrêté le présent avoir",
                Numero = a.Numero ?? "BROUILLON",
                Date = a.Date,
                Filigrane = a.Statut == StatutAvoir.Brouillon ? "BROUILLON" : a.Statut == StatutAvoir.Annule ? "ANNULÉ" : null,
                Reference = $"Avoir sur la facture {a.Facture.Numero} du {a.Facture.Date:dd/MM/yyyy}",
                Motif = a.Motif,
                Societe = societeAvoir,
                ClientNom = a.Client?.Nom ?? "", ClientAdresse = a.Client?.Adresse, ClientMatricule = a.Client?.MatriculeFiscale,
                Lignes = a.Lignes.OrderBy(l => l.Id).Select(l => new LigneImprimee(l.Designation, l.Quantite, l.PrixUnitaireHt, l.RemisePourcent, l.TauxTva, l.TotalHt)).ToList(),
                RecapTva = Recap(a.Lignes.Select(l => (l.TotalHt, l.TauxTva, l.SoumiseFodec)), a.RemiseGlobalePourcent, a.TauxFodec, a.BaseTvaInclutFodec, a.TotalTva),
                RemiseGlobalePourcent = a.RemiseGlobalePourcent,
                TotalHt = a.TotalHt, Fodec = a.MontantFodec, TotalTva = a.TotalTva, TotalTtc = a.TotalTtc
            };
        }

        public async Task<DocumentImprimable> DevisAsync(int id)
        {
            var d = await _db.Devis.AsNoTracking().Include(x => x.Client).Include(x => x.Lignes)
                .FirstOrDefaultAsync(x => x.Id == id) ?? throw new InvalidOperationException("Devis introuvable.");

            var mentions = new List<string>();
            if (!string.IsNullOrWhiteSpace(d.Conditions)) mentions.Add("Conditions : " + d.Conditions.Trim());
            mentions.Add("Montants hors FODEC et timbre fiscal, ajoutés le cas échéant sur la facture.");

            var societeDevis = await SocieteAsync();
            return new DocumentImprimable
            {
                Titre = "DEVIS",
                Bilingue = Bilingue(societeDevis, d.Client),
                Numero = d.NumeroComplet,
                Date = d.DateDevis,
                Echeance = d.DateValidite,
                LibelleEcheance = "Valable jusqu'au",
                LibelleTotalFinal = "TOTAL TTC",
                Arrete = "Arrêté le présent devis",
                Filigrane = d.Statut switch
                {
                    StatutDevis.Refuse => "REFUSÉ",
                    StatutDevis.Expire => "EXPIRÉ",
                    StatutDevis.Remplace => "REMPLACÉ",
                    _ => null
                },
                Societe = societeDevis,
                ClientNom = d.Client?.Nom ?? d.NomProspect ?? "",
                ClientAdresse = d.Client != null ? d.Client.Adresse : d.AdresseProspect,
                ClientMatricule = d.Client != null ? d.Client.MatriculeFiscale : d.MatriculeFiscalProspect,
                Lignes = d.Lignes.OrderBy(l => l.Ordre).Select(l => new LigneImprimee(l.Designation, l.Quantite, l.PrixUnitaireHT, l.TauxRemise, l.TauxTVA, l.MontantHT)).ToList(),
                RecapTva = Recap(d.Lignes.Select(l => (l.MontantHT, l.TauxTVA, false)), 0m, 0m, false, d.MontantTVA),
                TotalHt = d.MontantHT, TotalTva = d.MontantTVA, TotalTtc = d.MontantTTC,
                Mentions = mentions
            };
        }

        /// <summary>S43 : bilingue pour tous (réglage) ou pour un client de langue arabe.</summary>
        private static bool Bilingue(ParametresSociete societe, Client? client)
            => societe.DocumentsBilingues || client?.Langue == LangueClient.Arabe;

        private async Task<ParametresSociete> SocieteAsync()
            => await _db.ParametresSociete.AsNoTracking().FirstOrDefaultAsync()
               ?? throw new InvalidOperationException("Renseignez d'abord les paramètres de la société.");

        private static List<LigneTVA> Recap(IEnumerable<(decimal, decimal, bool)> lignes, decimal remise, decimal tauxFodec, bool baseInclutFodec, decimal tvaEnregistree)
        {
            var totaux = CalculTotaux.CalculerTotaux(lignes, remise, tauxFodec, baseInclutFodec, 0m);
            return totaux.TotalTVA == tvaEnregistree ? totaux.DetailTVA.OrderBy(t => t.TauxTVA).ToList() : new List<LigneTVA>();
        }
    }
}
