using GestionCommerciale.Data;
using GestionCommerciale.Enums;
using GestionCommerciale.Helpers;
using GestionCommerciale.Models;
using GestionCommerciale.Models.Enums;
using GestionCommerciale.Services.Interface;
using Microsoft.EntityFrameworkCore;

namespace GestionCommerciale.Services
{
    public sealed record LigneComptoir(int ArticleId, int Quantite);
    public sealed record LigneCalculee(int ArticleId, string Reference, string Libelle, int Quantite, decimal PrixHt, decimal TauxTva, decimal TotalTtc, int Stock);
    public sealed record CalculComptoir(List<LigneCalculee> Lignes, decimal TotalHt, decimal TotalTva, decimal Timbre, decimal TotalTtc, decimal Remise, string? Erreur);
    public sealed record ResultatComptoir(Facture? Facture, string? Erreur, bool ConfirmationEspeces = false, string? Avertissement = null);
    public sealed record VentesDuJour(int Nombre, decimal Total, decimal Especes, decimal Carte, decimal Cheque);

    /// <summary>
    /// S64 : vente au comptoir. Une vente = une facture DIRECTE (mêmes prix, remises, TVA, FODEC et timbre que la facture directe),
    /// validée tout de suite (numéro, sortie de stock) puis réglée en totalité (espèces, carte ou chèque). Client : le « Client comptoir »
    /// (passager, créé à la première vente) ou un client passager choisi (facture à son nom, avec son matricule).
    /// </summary>
    public sealed class ComptoirService
    {
        private readonly ApplicationDbContext _db;
        private readonly IFactureService _factures;
        private readonly IReglementService _reglements;
        private readonly IClientService _clients;

        public ComptoirService(ApplicationDbContext db, IFactureService factures, IReglementService reglements, IClientService clients)
        { _db = db; _factures = factures; _reglements = reglements; _clients = clients; }

        public static readonly ModeReglement[] Modes = { ModeReglement.Especes, ModeReglement.Carte, ModeReglement.Cheque };

        /// <summary>Client comptoir : celui du paramètre s'il est actif et passager ; sinon un client « Client comptoir » est créé et retenu.</summary>
        public async Task<Client> ClientComptoirAsync()
        {
            var p = await _db.ParametresSociete.FirstOrDefaultAsync() ?? throw new InvalidOperationException(FactureService.MessageParametresNonRenseignes);
            if (p.ClientComptoirId is int id)
            {
                var c = await _db.Clients.FirstOrDefaultAsync(x => x.Id == id && x.EstActif && x.ModeFacturation == ModeFacturation.Passager);
                if (c != null) return c;
            }
            var nouveau = new Client { Nom = "Client comptoir", ModeFacturation = ModeFacturation.Passager, TypeClient = TypeClient.Particulier };
            var r = await _clients.CreerAsync(nouveau);
            if (!r.Succes) throw new InvalidOperationException("Impossible de créer le client comptoir : " + string.Join(" ", r.Erreurs.Select(e => e.Message)));
            p.ClientComptoirId = nouveau.Id;
            await _db.SaveChangesAsync();
            return await _db.Clients.FirstAsync(x => x.Id == nouveau.Id);
        }

        private async Task<Client?> ClientAsync(int? clientId)
        {
            if (clientId == null) return await ClientComptoirAsync();
            return await _db.Clients.FirstOrDefaultAsync(c => c.Id == clientId && c.EstActif && c.ModeFacturation == ModeFacturation.Passager);
        }

        private static List<LigneComptoir> Regrouper(IEnumerable<LigneComptoir> lignes)
            => lignes.Where(l => l.Quantite > 0).GroupBy(l => l.ArticleId).Select(g => new LigneComptoir(g.Key, g.Sum(l => l.Quantite))).ToList();

        /// <summary>Calcul du panier sans rien enregistrer (mêmes règles que la facture directe), pour l'affichage en direct.</summary>
        public async Task<CalculComptoir> CalculerAsync(int? clientId, IEnumerable<LigneComptoir> lignes)
        {
            var vide = new CalculComptoir(new(), 0, 0, 0, 0, 0, null);
            var panier = Regrouper(lignes);
            if (panier.Count == 0) return vide;
            var p = await _db.ParametresSociete.AsNoTracking().FirstOrDefaultAsync();
            if (p == null) return vide with { Erreur = FactureService.MessageParametresNonRenseignes };
            // Sans client choisi : le client comptoir s'il existe déjà, sinon un client passager fictif (rien n'est créé pour un simple calcul).
            var client = clientId != null ? await ClientAsync(clientId)
                : p.ClientComptoirId is int cc ? await _db.Clients.AsNoTracking().FirstOrDefaultAsync(c => c.Id == cc) : null;
            if (clientId != null && client == null) return vide with { Erreur = "Client introuvable (seuls les clients passagers actifs sont proposés)." };
            client ??= new Client { Nom = "Client comptoir", ModeFacturation = ModeFacturation.Passager, TypeClient = TypeClient.Particulier };
            var ids = panier.Select(l => l.ArticleId).ToList();
            var articles = await _db.Articles.AsNoTracking().Where(a => ids.Contains(a.ID) && a.EstActif).ToDictionaryAsync(a => a.ID);
            var tarif = await new TarifService(_db).TarifAsync(client.Id == 0 ? null : client.Id, ids);
            var f = new Facture { RegleCalcul = 2, RemiseGlobalePourcent = tarif.Remise, Client = client };
            var resultat = new List<LigneCalculee>();
            foreach (var l in panier)
            {
                if (!articles.TryGetValue(l.ArticleId, out var a)) continue;
                var prix = TarifService.Prix(tarif, a.ID, l.Quantite).PrixHT;
                f.Lignes.Add(new LigneFacture { ArticleId = a.ID, Designation = a.Libelle, Quantite = l.Quantite, PrixUnitaireHt = prix, TauxTva = a.TauxTVA, SoumiseFodec = a.Fodec });
                resultat.Add(new LigneCalculee(a.ID, a.Reference, a.Libelle, l.Quantite, prix, a.TauxTVA, 0, a.Quantite));
            }
            if (f.Lignes.Count == 0) return vide;
            _factures.Recalculer(f, p);
            // Prix TTC affiché par ligne (indicatif : la remise globale et le timbre ne sont comptés que dans le total).
            resultat = resultat.Select(r => r with { TotalTtc = CalculTotaux.Arrondir(r.PrixHt * r.Quantite * (1 + r.TauxTva / 100m)) }).ToList();
            return new CalculComptoir(resultat, f.TotalHt, f.TotalTva + f.MontantFodec, f.TimbreFiscal, f.TotalTtc, f.RemiseGlobalePourcent, null);
        }

        /// <summary>
        /// Vente : facture directe, validation (numéro, stock), règlement du total. Si la validation est refusée (stock, paramètres),
        /// le brouillon est supprimé : rien ne reste. Espèces au-delà du seuil d'alerte : confirmation demandée avant toute écriture.
        /// </summary>
        public async Task<ResultatComptoir> VendreAsync(int? clientId, IEnumerable<LigneComptoir> lignes, ModeReglement mode, decimal? especesRecues,
            string? reference, string? banque, bool confirmeEspeces)
        {
            if (!Modes.Contains(mode)) return new(null, "Choisissez le mode de paiement : espèces, carte ou chèque.");
            var panier = Regrouper(lignes);
            if (panier.Count == 0) return new(null, "Le panier est vide : scannez ou cherchez un article.");
            if (mode == ModeReglement.Cheque && string.IsNullOrWhiteSpace(reference)) return new(null, "Indiquez le numéro du chèque.");
            var client = await ClientAsync(clientId);
            if (client == null) return new(null, "Client introuvable (seuls les clients passagers actifs sont proposés).");

            var calcul = await CalculerAsync(client.Id, panier);
            if (calcul.Erreur != null) return new(null, calcul.Erreur);
            if (mode == ModeReglement.Especes)
            {
                if (especesRecues is decimal recu && recu < calcul.TotalTtc)
                    return new(null, $"Espèces reçues ({FormatMontants.Dinars(recu)} DT) inférieures au total ({FormatMontants.Dinars(calcul.TotalTtc)} DT).");
                var seuil = await _db.ParametresSociete.AsNoTracking().Select(p => (decimal?)p.SeuilAlerteEspeces).FirstOrDefaultAsync() ?? ReglementService.SeuilEspecesParDefaut;
                if (seuil > 0 && calcul.TotalTtc > seuil && !confirmeEspeces)
                    return new(null, $"Paiement en espèces de {FormatMontants.Dinars(calcul.TotalTtc)} DT : il dépasse le seuil d'alerte de {FormatMontants.Dinars(seuil)} DT. Cochez la confirmation pour encaisser malgré tout.", ConfirmationEspeces: true);
            }

            Facture brouillon;
            try { brouillon = await _factures.CreerDirecteAsync(client.Id, panier.Select(l => (l.ArticleId, l.Quantite))); }
            catch (InvalidOperationException ex) { return new(null, ex.Message); }

            var (ok, erreur) = await _factures.ValiderAsync(brouillon.Id);
            if (!ok)
            {
                _db.ChangeTracker.Clear();
                var d = await _db.Factures.Include(x => x.Lignes).FirstOrDefaultAsync(x => x.Id == brouillon.Id && x.Statut == StatutFacture.Brouillon);
                if (d != null) { _db.RemoveRange(d.Lignes); _db.Remove(d); await _db.SaveChangesAsync(); }
                return new(null, erreur);
            }

            _db.ChangeTracker.Clear();
            var facture = await _db.Factures.FirstAsync(x => x.Id == brouillon.Id);
            facture.VenteComptoir = true;
            facture.EspecesRecues = mode == ModeReglement.Especes ? especesRecues ?? facture.TotalTtc : null;
            await _db.SaveChangesAsync();
            try
            {
                await _reglements.AjouterAsync(new Reglement
                {
                    FactureId = facture.Id, DateReglement = DateTime.Now, Montant = facture.TotalTtc, Mode = mode,
                    Reference = string.IsNullOrWhiteSpace(reference) ? null : reference.Trim(),
                    Banque = string.IsNullOrWhiteSpace(banque) ? null : banque.Trim(),
                    DepassementEspecesConfirme = true   // seuil déjà contrôlé ci-dessus
                });
            }
            catch (InvalidOperationException ex)
            {
                return new(facture, null, Avertissement: $"Facture {facture.Numero} validée, mais le règlement n'a pas été enregistré ({ex.Message}). Enregistrez-le depuis la facture.");
            }
            return new(await _db.Factures.AsNoTracking().FirstAsync(x => x.Id == facture.Id), null);
        }

        public async Task<VentesDuJour> DuJourAsync(DateTime jour)
        {
            var d = jour.Date; var f = d.AddDays(1);
            var ventes = await _db.Factures.AsNoTracking().Where(x => x.VenteComptoir && x.Statut == StatutFacture.Validee && x.Date >= d && x.Date < f)
                .Select(x => x.TotalTtc).ToListAsync();
            var regl = await _db.Reglements.AsNoTracking().Where(r => !r.Annule && r.Facture!.VenteComptoir && r.DateReglement >= d && r.DateReglement < f)
                .Select(r => new { r.Mode, r.Montant }).ToListAsync();
            decimal Somme(ModeReglement m) => regl.Where(r => r.Mode == m).Sum(r => r.Montant);
            return new VentesDuJour(ventes.Count, ventes.Sum(), Somme(ModeReglement.Especes), Somme(ModeReglement.Carte), Somme(ModeReglement.Cheque));
        }
    }
}
