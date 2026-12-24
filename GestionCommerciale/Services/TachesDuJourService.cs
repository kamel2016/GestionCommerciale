using GestionCommerciale.Data;
using GestionCommerciale.Enums;
using GestionCommerciale.Models;
using GestionCommerciale.Models.Enums;
using Microsoft.EntityFrameworkCore;

namespace GestionCommerciale.Services
{
    public enum UrgenceTache { Urgent = 1, AFaire = 2 }

    public enum DomaineTache
    {
        Ventes = 1,
        Encaissements = 2,
        Livraisons = 3,
        Achats = 4
    }

    /// <summary>Une chose à faire aujourd'hui : combien, pour quel montant, et où cliquer pour la traiter.</summary>
    public sealed record TacheDuJour(DomaineTache Domaine, UrgenceTache Urgence, string Titre, string Detail, int Nombre, decimal? Montant, string Lien, string Icone);

    /// <summary>Ce que le profil connecté peut voir (mêmes règles que les dossiers de pages).</summary>
    public sealed record ProfilTaches(bool Ventes, bool Stock, bool Livraisons, bool Admin);

    /// <summary>
    /// S50 : « À faire aujourd'hui » sur l'accueil. Chaque ligne est une action concrète, avec le lien qui y mène, et n'apparaît
    /// que s'il y a quelque chose à faire et que le profil peut ouvrir la page. Lecture seule ; les règles reprennent celles des
    /// pages ciblées (échéancier, portefeuille, réapprovisionnement…).
    /// </summary>
    public class TachesDuJourService
    {
        /// <summary>Un chèque ou une traite est « à remettre » dans ce nombre de jours avant l'échéance.</summary>
        public const int JoursAvantRemise = 2;
        /// <summary>Devis dont la validité expire dans ce nombre de jours.</summary>
        public const int JoursDevis = 3;
        /// <summary>Factures fournisseurs à payer dans ce nombre de jours.</summary>
        public const int JoursPaiementFournisseur = 7;

        private readonly ApplicationDbContext _db;
        private readonly ReapprovisionnementService _reappro;
        public TachesDuJourService(ApplicationDbContext db, ReapprovisionnementService reappro) { _db = db; _reappro = reappro; }

        private static readonly StatutCommande[] CommandesOuvertes = { StatutCommande.EnAttente, StatutCommande.Confirmee, StatutCommande.EnPreparation };

        public async Task<List<TacheDuJour>> ListerAsync(DateTime aujourdhui, ProfilTaches profil)
        {
            var jour = aujourdhui.Date;
            var taches = new List<TacheDuJour>();

            if (profil.Ventes)
            {
                var attente = await _db.CommandesClient.AsNoTracking().Where(c => c.Statut == StatutCommande.EnAttente)
                    .Select(c => new { c.Origine, c.MontantTTC }).ToListAsync();
                if (attente.Count > 0)
                {
                    var distance = attente.Count(c => c.Origine != OrigineCommande.Bureau);
                    taches.Add(new(DomaineTache.Ventes, distance > 0 ? UrgenceTache.Urgent : UrgenceTache.AFaire,
                        $"Confirmer {Pluriel(attente.Count, "commande client", "commandes clients")}",
                        distance > 0 ? $"dont {distance} des commerciaux ou du portail" : "en attente de confirmation",
                        attente.Count, attente.Sum(c => c.MontantTTC), "/Commande_Client?StatutFilter=EnAttente", "fa-cart-shopping"));
                }

                var echeancier = await new EcheancierService(_db).ListerAsync(jour);
                var retards = echeancier.Lignes.Where(l => l.JoursRetard > 0).ToList();
                if (retards.Count > 0)
                    taches.Add(new(DomaineTache.Ventes, retards.Any(l => l.JoursRetard > 30) ? UrgenceTache.Urgent : UrgenceTache.AFaire,
                        $"Relancer {Pluriel(retards.Select(l => l.ClientId).Distinct().Count(), "client", "clients")}",
                        $"{Pluriel(retards.Count, "facture en retard", "factures en retard")}, la plus ancienne de {retards.Max(l => l.JoursRetard)} jours",
                        retards.Count, retards.Sum(l => l.Reste), "/Factures/Relances", "fa-bell"));

                var limite = jour.AddDays(JoursDevis);
                var devis = await _db.Devis.AsNoTracking().Where(d => d.Statut == StatutDevis.Envoye && d.DateValidite >= jour && d.DateValidite <= limite).CountAsync();
                if (devis > 0)
                    taches.Add(new(DomaineTache.Ventes, UrgenceTache.AFaire, $"Rappeler pour {Pluriel(devis, "devis", "devis")}",
                        $"validité qui se termine d'ici {JoursDevis} jours", devis, null, "/Devis?statut=Envoye", "fa-file-signature"));

                var retours = await _db.RetoursClients.AsNoTracking().CountAsync(r => r.Statut == StatutRetour.Brouillon);
                if (retours > 0)
                    taches.Add(new(DomaineTache.Ventes, UrgenceTache.AFaire, $"Valider {Pluriel(retours, "retour client", "retours clients")}",
                        "saisis en brouillon : l'avoir n'est pas encore fait", retours, null, "/Retours", "fa-rotate-left"));

                var finRemise = jour.AddDays(JoursAvantRemise);
                var effets = await _db.Reglements.AsNoTracking()
                    .Where(r => !r.Annule && !r.Impaye && r.Etat == EtatEffet.EnPortefeuille && (r.DateEcheance == null || r.DateEcheance <= finRemise))
                    .Select(r => new { r.Montant, r.DateEcheance }).ToListAsync();
                if (effets.Count > 0)
                    taches.Add(new(DomaineTache.Encaissements, effets.Any(e => e.DateEcheance < jour) ? UrgenceTache.Urgent : UrgenceTache.AFaire,
                        $"Remettre en banque {Pluriel(effets.Count, "chèque ou traite", "chèques et traites")}",
                        effets.Any(e => e.DateEcheance < jour) ? "dont certains déjà échus" : $"à l'échéance d'ici {JoursAvantRemise} jours",
                        effets.Count, effets.Sum(e => e.Montant), "/Factures/Portefeuille?AEcheance=true", "fa-money-check"));
            }

            if (profil.Livraisons)
            {
                var aLivrer = await _db.BonsLivraison.AsNoTracking().Where(b => b.Statut == StatutBonLivraison.Valide && b.StatutLivraison == StatutLivraison.AFaire)
                    .Select(b => new { b.TourneeId }).ToListAsync();
                var sansTournee = aLivrer.Count(b => b.TourneeId == null);
                var tournees = await _db.ParametresSociete.AsNoTracking().Select(p => p.TourneesActives).FirstOrDefaultAsync();
                if (aLivrer.Count > 0)
                    taches.Add(new(DomaineTache.Livraisons, UrgenceTache.AFaire, $"Livrer {Pluriel(aLivrer.Count, "bon de livraison", "bons de livraison")}",
                        tournees && sansTournee > 0 ? $"dont {sansTournee} sans tournée" : "validés, pas encore livrés",
                        aLivrer.Count, null, "/Livraisons", "fa-truck"));
                var echecs = await _db.BonsLivraison.AsNoTracking().CountAsync(b => b.Statut == StatutBonLivraison.Valide && b.StatutLivraison == StatutLivraison.Echec);
                if (echecs > 0)
                    taches.Add(new(DomaineTache.Livraisons, UrgenceTache.Urgent, $"Replanifier {Pluriel(echecs, "livraison", "livraisons")}",
                        "le client n'a pas été livré", echecs, null, "/Livraisons", "fa-triangle-exclamation"));
            }

            if (profil.Stock)
            {
                var demandes = (await _db.LignesCommandeClient.AsNoTracking()
                        .Where(l => CommandesOuvertes.Contains(l.CommandeClient.Statut))
                        .Select(l => new { l.ArticleId, Reste = l.Quantite - l.QuantiteLivree }).ToListAsync())
                    .Where(l => l.Reste > 0).GroupBy(l => l.ArticleId).ToDictionary(g => g.Key, g => g.Sum(l => l.Reste));
                var ids = demandes.Keys.ToList();
                var stocks = await _db.Articles.AsNoTracking().Where(a => ids.Contains(a.ID)).Select(a => new { a.ID, a.Quantite }).ToListAsync();
                var manquants = stocks.Count(a => a.Quantite < demandes[a.ID]);
                if (manquants > 0)
                    taches.Add(new(DomaineTache.Achats, UrgenceTache.Urgent, $"Commander {Pluriel(manquants, "article manquant", "articles manquants")}",
                        "le stock ne couvre pas les commandes clients en cours", manquants, null, "/Stock/Reapprovisionnement", "fa-box-open"));

                var aCommander = (await _reappro.SuggestionsAsync()).Count;
                if (aCommander > 0)
                    taches.Add(new(DomaineTache.Achats, UrgenceTache.AFaire, $"Réapprovisionner {Pluriel(aCommander, "article", "articles")}",
                        "sous le seuil ou bientôt en rupture d'après les ventes", aCommander, null, "/Stock/Reapprovisionnement", "fa-boxes-stacked"));

                var enRetard = await _db.CommandesFournisseur.AsNoTracking()
                    .CountAsync(c => (c.Statut == StatutCommande.Confirmee || c.Statut == StatutCommande.EnPreparation) && c.DateLivraisonPrevue != null && c.DateLivraisonPrevue < jour);
                if (enRetard > 0)
                    taches.Add(new(DomaineTache.Achats, UrgenceTache.AFaire, $"Relancer {Pluriel(enRetard, "fournisseur", "fournisseurs")}",
                        $"{Pluriel(enRetard, "commande attendue", "commandes attendues")} avant aujourd'hui", enRetard, null, "/Commande_Fournisseur", "fa-truck-ramp-box"));

                var finPaiement = jour.AddDays(JoursPaiementFournisseur);
                var aPayer = await _db.FacturesAchat.AsNoTracking()
                    .Where(f => f.Statut == StatutFactureAchat.Enregistree && f.NetAPayer - f.MontantPaye > 0 && f.DateEcheance <= finPaiement)
                    .Select(f => new { Reste = f.NetAPayer - f.MontantPaye, f.DateEcheance }).ToListAsync();
                if (aPayer.Count > 0)
                    taches.Add(new(DomaineTache.Achats, aPayer.Any(f => f.DateEcheance < jour) ? UrgenceTache.Urgent : UrgenceTache.AFaire,
                        $"Payer {Pluriel(aPayer.Count, "facture fournisseur", "factures fournisseurs")}",
                        aPayer.Any(f => f.DateEcheance < jour) ? "dont certaines déjà échues" : $"échéance d'ici {JoursPaiementFournisseur} jours",
                        aPayer.Count, aPayer.Sum(f => f.Reste), "/Achats", "fa-file-invoice-dollar"));
            }

            return taches.OrderBy(t => t.Urgence).ThenBy(t => t.Domaine).ToList();
        }

        private static string Pluriel(int n, string un, string plusieurs) => $"{n} {(n > 1 ? plusieurs : un)}";
    }
}
