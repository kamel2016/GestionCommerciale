using GestionCommerciale.Data;
using GestionCommerciale.Helpers;
using GestionCommerciale.Models;
using Microsoft.EntityFrameworkCore;

namespace GestionCommerciale.Services
{
    /// <summary>Un événement signalé par la cloche (S59).</summary>
    public sealed record Notification(string Type, DateTime Date, string Titre, string Detail, string Lien, string Icone);

    /// <summary>
    /// S59 : notifications de la cloche. Rien n'est stocké : on relit les 7 derniers jours à chaque appel,
    /// et le navigateur retient jusqu'à quand l'utilisateur a déjà regardé (pas de migration).
    /// </summary>
    public sealed class NotificationService
    {
        public const int Jours = 7;
        public const int Maximum = 20;
        private readonly ApplicationDbContext _db;
        public NotificationService(ApplicationDbContext db) => _db = db;

        /// <summary>Commandes : Admin et Vente. Livraisons en échec : Admin, Vente et Stock.</summary>
        public static bool VoitCommandes(Func<string, bool> estDansRole) => estDansRole("Admin") || estDansRole("Vente");
        public static bool VoitLivraisons(Func<string, bool> estDansRole) => estDansRole("Admin") || estDansRole("Vente") || estDansRole("Stock");

        public async Task<IReadOnlyList<Notification>> ListeAsync(Func<string, bool> estDansRole, DateTime maintenant, CancellationToken ct = default)
        {
            var depuis = maintenant.AddDays(-Jours);
            var liste = new List<Notification>();

            if (VoitCommandes(estDansRole))
            {
                var commandes = await _db.CommandesClient.AsNoTracking()
                    .Where(c => c.Origine != OrigineCommande.Bureau && c.DateCreation >= depuis)
                    .OrderByDescending(c => c.DateCreation).Take(Maximum)
                    .Select(c => new { c.Id, c.NumeroCommande, c.DateCreation, c.Origine, c.MontantTTC, Client = c.Client != null ? c.Client.Nom : "", c.Statut })
                    .ToListAsync(ct);
                liste.AddRange(commandes.Select(c => new Notification(
                    c.Origine == OrigineCommande.Portail ? "portail" : "terrain",
                    c.DateCreation,
                    (c.Origine == OrigineCommande.Portail ? "Commande du portail " : "Commande d'un commercial ") + c.NumeroCommande,
                    $"{c.Client}, {FormatMontants.Dinars(c.MontantTTC)} DT TTC" + (c.Statut == Enums.StatutCommande.EnAttente ? ", à confirmer" : ""),
                    $"/Commande_Client/Details?id={c.Id}",
                    c.Origine == OrigineCommande.Portail ? "fa-store" : "fa-mobile-screen")));
            }

            if (VoitLivraisons(estDansRole))
            {
                var echecs = await _db.BonsLivraison.AsNoTracking()
                    .Where(b => b.StatutLivraison == StatutLivraison.Echec && b.DateLivraisonEffective != null && b.DateLivraisonEffective >= depuis)
                    .OrderByDescending(b => b.DateLivraisonEffective).Take(Maximum)
                    .Select(b => new { b.ID, b.Numero, Date = b.DateLivraisonEffective!.Value, b.MotifEchec, b.TourneeId, Client = b.Client != null ? b.Client.Nom : "" })
                    .ToListAsync(ct);
                var lienBl = estDansRole("Admin") || estDansRole("Vente");
                liste.AddRange(echecs.Select(b => new Notification(
                    "echec", b.Date, "Livraison en échec " + b.Numero,
                    b.Client + (string.IsNullOrWhiteSpace(b.MotifEchec) ? "" : " : " + b.MotifEchec),
                    lienBl ? $"/BonsLivraison/Details/{b.ID}" : b.TourneeId != null ? $"/Livraisons/Tournee/{b.TourneeId}" : "/Livraisons",
                    "fa-truck-ramp-box")));
            }

            return liste.OrderByDescending(n => n.Date).Take(Maximum).ToList();
        }
    }
}
