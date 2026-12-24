using GestionCommerciale.Data;
using Microsoft.EntityFrameworkCore;

namespace GestionCommerciale.Services
{
    /// <summary>Une étape de mise en place : faite ou non (détecté dans les données), avec la page où la faire.</summary>
    public record EtapeDemarrage(string Code, string Titre, string Pourquoi, bool Faite, string Lien, string Action,
                                 string? LienAlternatif = null, string? ActionAlternative = null, string Icone = "fa-circle");

    public record EtatDemarrage(IReadOnlyList<EtapeDemarrage> Etapes, bool Masque)
    {
        public int Faites => Etapes.Count(e => e.Faite);
        public bool Termine => Faites == Etapes.Count;
        public int Pourcent => Etapes.Count == 0 ? 100 : Faites * 100 / Etapes.Count;
        public EtapeDemarrage? Suivante => Etapes.FirstOrDefault(e => !e.Faite);
        /// <summary>Affiché sur l'accueil tant que tout n'est pas fait et que l'administrateur ne l'a pas masqué.</summary>
        public bool AfficherSurAccueil => !Termine && !Masque;
    }

    /// <summary>S56 : assistant de démarrage. Chaque étape est cochée d'après les données réelles, sans rien saisir de plus
    /// (seule la vérification des taux de TVA se confirme d'un clic).</summary>
    public class DemarrageService
    {
        private readonly ApplicationDbContext _db;
        public DemarrageService(ApplicationDbContext db) => _db = db;

        public async Task<EtatDemarrage> EtatAsync()
        {
            var p = await _db.ParametresSociete.AsNoTracking().FirstOrDefaultAsync();
            var etapes = new List<EtapeDemarrage>
            {
                new("societe", "Renseigner la société", "Raison sociale, matricule fiscal et adresse s'impriment sur chaque facture : sans eux, la facturation est bloquée.",
                    p?.EstCompletPourFacturer() ?? false, "/Parametres", "Ouvrir les paramètres", Icone: "fa-building"),
                new("tva", "Vérifier les taux de TVA", "Les taux proposés (19 %, 13 %, 7 %, 0 %) sont à confirmer avec votre comptable.",
                    p?.DemarrageTvaVerifiee ?? false, "/Parametres/TauxTva", "Voir les taux", Icone: "fa-percent"),
                new("utilisateurs", "Créer les comptes de l'équipe", "Un compte par personne, avec son profil : ventes, stock, commercial, livreur.",
                    await _db.Users.CountAsync() >= 2, "/Utilisateurs", "Gérer les utilisateurs", Icone: "fa-users"),
                new("articles", "Ajouter les articles", "Référence, prix d'achat et de vente, TVA, stock minimum, pièces par carton, code-barres.",
                    await _db.Articles.AnyAsync(), "/Articles/Create", "Créer un article", "/Import?Type=Articles", "Importer depuis Excel", "fa-box"),
                new("clients", "Ajouter les clients", "Matricule fiscal, remise, plafond de crédit, délai de paiement, commercial attitré.",
                    await _db.Clients.AnyAsync(), "/Clients/Create", "Créer un client", "/Import?Type=Clients", "Importer depuis Excel", "fa-address-book"),
                new("fournisseurs", "Ajouter les fournisseurs", "Leur délai de livraison sert au calcul du réapprovisionnement.",
                    await _db.Fournisseurs.AnyAsync(), "/Fournisseurs/Create", "Créer un fournisseur", "/Import?Type=Fournisseurs", "Importer depuis Excel", "fa-industry"),
                new("facture", "Faire une première vente", "Un devis ou une commande, le bon de livraison, puis la facture : le circuit complet.",
                    await _db.Factures.AnyAsync(f => f.Statut == Enums.StatutFacture.Validee), "/Commande_Client/Create", "Saisir une commande",
                    "/Factures/CreateDirecte", "Facture directe", "fa-file-invoice"),
            };
            return new EtatDemarrage(etapes, p?.DemarrageMasque ?? false);
        }

        /// <summary>Confirme la vérification des taux de TVA, ou masque / réaffiche l'assistant. Faux si la société n'est pas encore créée.</summary>
        public async Task<bool> MarquerAsync(bool? tvaVerifiee = null, bool? masque = null)
        {
            var p = await _db.ParametresSociete.FirstOrDefaultAsync();
            if (p == null) return false;
            if (tvaVerifiee is bool t) p.DemarrageTvaVerifiee = t;
            if (masque is bool m) p.DemarrageMasque = m;
            await _db.SaveChangesAsync();
            return true;
        }
    }
}
