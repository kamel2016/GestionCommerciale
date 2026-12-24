using GestionCommerciale.Data;
using GestionCommerciale.Models;
using Microsoft.EntityFrameworkCore;

namespace GestionCommerciale.Services
{
    public sealed record ClientAVisiter(int ClientId, string Code, string Nom, string? Ville, string? Telephone, string? Commercial, DateTime? DerniereVisite, int? Jours);
    public sealed record VisiteVue(int Id, DateTime DatePrevue, DateTime? DateVisite, StatutVisite Statut, ResultatVisite? Resultat, string? CompteRendu,
        int ClientId, string Client, string? Ville, string? Telephone, string Commercial, int? CommandeId, string? Commande);
    public sealed record StatsCommercial(int CommercialId, string Nom, int Faites, int AvecCommande, int PrevuesEnRetard, int AVisiter)
    {
        public decimal? TauxCommande => Faites == 0 ? null : Math.Round(100m * AvecCommande / Faites, 0);
    }

    /// <summary>
    /// S63 : visites des commerciaux. Une visite est prévue (par le commercial ou le bureau), puis faite avec un compte rendu,
    /// ou annulée. Une commande envoyée du téléphone compte comme visite faite (résultat « Commande prise »).
    /// Un client sans visite faite depuis « JoursSansVisite » jours (paramètre, 30 par défaut) est « à visiter ».
    /// </summary>
    public sealed class VisiteService
    {
        private readonly ApplicationDbContext _db;
        public VisiteService(ApplicationDbContext db) => _db = db;

        /// <summary>Une visite faite termine la visite prévue la plus ancienne, même si elle était prévue jusqu'à 7 jours plus tard.</summary>
        public const int JoursAvance = 7;

        public async Task<int> JoursSansVisiteAsync()
            => await _db.ParametresSociete.AsNoTracking().Select(p => (int?)p.JoursSansVisite).FirstOrDefaultAsync() ?? 30;

        public async Task<string?> PlanifierAsync(int commercialId, int clientId, DateTime date, string? utilisateur, DateTime aujourdhui)
        {
            date = date.Date;
            if (date < aujourdhui.Date) return "La date de visite est déjà passée.";
            if (date > aujourdhui.Date.AddYears(1)) return "La date de visite est trop lointaine.";
            if (!await _db.Commerciaux.AnyAsync(c => c.Id == commercialId && c.EstActif)) return "Commercial introuvable.";
            if (!await _db.Clients.AnyAsync(c => c.Id == clientId && c.EstActif)) return "Client introuvable.";
            if (await _db.Visites.AnyAsync(v => v.ClientId == clientId && v.CommercialId == commercialId && v.Statut == StatutVisite.Prevue && v.DatePrevue == date))
                return "Une visite est déjà prévue ce jour-là chez ce client.";
            _db.Visites.Add(new Visite { CommercialId = commercialId, ClientId = clientId, DatePrevue = date, Statut = StatutVisite.Prevue, CreePar = utilisateur });
            await _db.SaveChangesAsync();
            return null;
        }

        /// <summary>Compte rendu : termine la visite prévue (en retard, du jour ou des 7 prochains jours) ou en crée une ; planifie la suivante si demandé.</summary>
        public async Task<string?> NoterAsync(int commercialId, int clientId, ResultatVisite? resultat, string? compteRendu, DateTime? prochaine, string? utilisateur, DateTime maintenant)
        {
            if (resultat == null || !Enum.IsDefined(resultat.Value)) return "Choisissez le résultat de la visite.";
            compteRendu = string.IsNullOrWhiteSpace(compteRendu) ? null : compteRendu.Trim();
            if (compteRendu is { Length: > 1000 }) return "Le compte rendu ne doit pas dépasser 1000 caractères.";
            if (prochaine != null && prochaine.Value.Date <= maintenant.Date) return "La prochaine visite doit être après aujourd'hui.";
            if (!await _db.Clients.AnyAsync(c => c.Id == clientId && c.EstActif)) return "Client introuvable.";
            var v = await _db.Visites.Where(x => x.ClientId == clientId && x.CommercialId == commercialId && x.Statut == StatutVisite.Prevue && x.DatePrevue <= maintenant.Date.AddDays(JoursAvance))
                .OrderBy(x => x.DatePrevue).FirstOrDefaultAsync();
            if (v == null)
            {
                v = new Visite { CommercialId = commercialId, ClientId = clientId, DatePrevue = maintenant.Date, CreePar = utilisateur };
                _db.Visites.Add(v);
            }
            v.Statut = StatutVisite.Faite; v.DateVisite = maintenant; v.Resultat = resultat; v.CompteRendu = compteRendu;
            await _db.SaveChangesAsync();
            return prochaine == null ? null : await PlanifierAsync(commercialId, clientId, prochaine.Value, utilisateur, maintenant);
        }

        /// <summary>Commande envoyée du téléphone : la visite du jour est faite avec « Commande prise » (le compte rendu déjà saisi est conservé).</summary>
        public async Task CommandePriseAsync(int commercialId, int clientId, int commandeId, string? utilisateur, DateTime maintenant)
        {
            var faite = await _db.Visites.Where(x => x.ClientId == clientId && x.CommercialId == commercialId && x.Statut == StatutVisite.Faite && x.DateVisite >= maintenant.Date)
                .OrderByDescending(x => x.DateVisite).FirstOrDefaultAsync();
            if (faite != null)
            {
                faite.CommandeClientId ??= commandeId;
                faite.Resultat = ResultatVisite.Commande;   // la commande prime ; le compte rendu saisi reste
                await _db.SaveChangesAsync();
                return;
            }
            var v = await _db.Visites.Where(x => x.ClientId == clientId && x.CommercialId == commercialId && x.Statut == StatutVisite.Prevue && x.DatePrevue <= maintenant.Date.AddDays(JoursAvance))
                .OrderBy(x => x.DatePrevue).FirstOrDefaultAsync();
            if (v == null) { v = new Visite { CommercialId = commercialId, ClientId = clientId, DatePrevue = maintenant.Date, CreePar = utilisateur }; _db.Visites.Add(v); }
            v.Statut = StatutVisite.Faite; v.DateVisite = maintenant; v.Resultat = ResultatVisite.Commande; v.CommandeClientId = commandeId;
            await _db.SaveChangesAsync();
        }

        /// <summary>Annulation d'une visite prévue (commercialId : limite au commercial connecté ; null = bureau).</summary>
        public async Task<string?> AnnulerAsync(int visiteId, int? commercialId)
        {
            var v = await _db.Visites.FirstOrDefaultAsync(x => x.Id == visiteId && (commercialId == null || x.CommercialId == commercialId));
            if (v == null) return "Visite introuvable.";
            if (v.Statut != StatutVisite.Prevue) return "Seule une visite prévue peut être annulée.";
            v.Statut = StatutVisite.Annulee;
            await _db.SaveChangesAsync();
            return null;
        }

        private IQueryable<VisiteVue> Vues(IQueryable<Visite> q) => q.Select(v => new VisiteVue(v.Id, v.DatePrevue, v.DateVisite, v.Statut, v.Resultat, v.CompteRendu,
            v.ClientId, v.Client.Nom, v.Client.Ville, v.Client.Mobile ?? v.Client.Telephone, v.Commercial.Nom, v.CommandeClientId,
            _db.CommandesClient.Where(c => c.Id == v.CommandeClientId).Select(c => c.NumeroCommande).FirstOrDefault()));

        /// <summary>Visites prévues jusqu'à la date donnée (celles en retard d'abord), pour un commercial ou pour tous.</summary>
        public async Task<List<VisiteVue>> PrevuesAsync(int? commercialId, DateTime jusquA)
        {
            var q = _db.Visites.AsNoTracking().Where(v => v.Statut == StatutVisite.Prevue && v.DatePrevue <= jusquA.Date);
            if (commercialId != null) q = q.Where(v => v.CommercialId == commercialId);
            return await Vues(q.OrderBy(v => v.DatePrevue).ThenBy(v => v.Client.Nom)).Take(200).ToListAsync();
        }

        public async Task<List<VisiteVue>> FaitesAsync(int? commercialId, int? clientId, DateTime depuis, int max = 50)
        {
            var q = _db.Visites.AsNoTracking().Where(v => v.Statut == StatutVisite.Faite && v.DateVisite >= depuis);
            if (commercialId != null) q = q.Where(v => v.CommercialId == commercialId);
            if (clientId != null) q = q.Where(v => v.ClientId == clientId);
            return await Vues(q.OrderByDescending(v => v.DateVisite)).Take(max).ToListAsync();
        }

        /// <summary>Clients actifs (du commercial, ou attribués à un commercial) sans visite faite depuis le seuil et sans visite prévue à venir.</summary>
        public async Task<List<ClientAVisiter>> AVisiterAsync(int? commercialId, DateTime aujourdhui, int? jours = null)
        {
            var seuil = jours ?? await JoursSansVisiteAsync();
            var limite = aujourdhui.Date.AddDays(-seuil);
            var clients = _db.Clients.AsNoTracking().Where(c => c.EstActif && c.CommercialId != null);
            if (commercialId != null) clients = clients.Where(c => c.CommercialId == commercialId);
            var liste = await clients
                .Select(c => new
                {
                    c.Id, c.Code, c.Nom, c.Ville, Tel = c.Mobile ?? c.Telephone,
                    Commercial = _db.Commerciaux.Where(x => x.Id == c.CommercialId).Select(x => x.Nom).FirstOrDefault(),
                    Derniere = _db.Visites.Where(v => v.ClientId == c.Id && v.Statut == StatutVisite.Faite).Max(v => v.DateVisite),
                    Prevue = _db.Visites.Any(v => v.ClientId == c.Id && v.Statut == StatutVisite.Prevue && v.DatePrevue >= aujourdhui.Date)
                })
                .Where(x => !x.Prevue && (x.Derniere == null || x.Derniere < limite))
                .ToListAsync();
            return liste.Select(x => new ClientAVisiter(x.Id, x.Code, x.Nom, x.Ville, x.Tel, x.Commercial, x.Derniere, x.Derniere == null ? null : (int)(aujourdhui.Date - x.Derniere.Value.Date).TotalDays))
                .OrderBy(x => x.DerniereVisite ?? DateTime.MinValue).ThenBy(x => x.Nom).ToList();
        }

        public async Task<List<StatsCommercial>> StatsAsync(DateTime du, DateTime au, DateTime aujourdhui)
        {
            var commerciaux = await _db.Commerciaux.AsNoTracking().Where(c => c.EstActif).OrderBy(c => c.Nom).Select(c => new { c.Id, c.Nom }).ToListAsync();
            var faites = await _db.Visites.AsNoTracking().Where(v => v.Statut == StatutVisite.Faite && v.DateVisite >= du.Date && v.DateVisite < au.Date.AddDays(1))
                .GroupBy(v => v.CommercialId).Select(g => new { g.Key, N = g.Count(), C = g.Count(v => v.Resultat == ResultatVisite.Commande) }).ToListAsync();
            var retard = await _db.Visites.AsNoTracking().Where(v => v.Statut == StatutVisite.Prevue && v.DatePrevue < aujourdhui.Date)
                .GroupBy(v => v.CommercialId).Select(g => new { g.Key, N = g.Count() }).ToListAsync();
            var aVisiter = (await AVisiterAsync(null, aujourdhui)).GroupBy(a => a.Commercial).ToDictionary(g => g.Key ?? "", g => g.Count());
            return commerciaux.Select(c => new StatsCommercial(c.Id, c.Nom,
                faites.FirstOrDefault(f => f.Key == c.Id)?.N ?? 0, faites.FirstOrDefault(f => f.Key == c.Id)?.C ?? 0,
                retard.FirstOrDefault(r => r.Key == c.Id)?.N ?? 0, aVisiter.GetValueOrDefault(c.Nom))).ToList();
        }
    }
}
