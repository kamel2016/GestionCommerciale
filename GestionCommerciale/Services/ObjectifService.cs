using GestionCommerciale.Data;
using GestionCommerciale.Helpers;
using GestionCommerciale.Models;
using Microsoft.EntityFrameworkCore;

namespace GestionCommerciale.Services
{
    public sealed record SuiviObjectif(int CommercialId, string Nom, bool Actif, decimal? Objectif, decimal Realise, decimal? Projection)
    {
        /// <summary>Part de l'objectif réalisée, en % (null sans objectif).</summary>
        public decimal? Pourcent => Objectif is > 0 ? Math.Round(Realise / Objectif.Value * 100m, 1) : null;
        public decimal? Reste => Objectif is decimal o ? Math.Max(0, o - Realise) : null;
        /// <summary>La projection de fin de mois atteint-elle l'objectif ?</summary>
        public bool? EnBonneVoie => Objectif is > 0 && Projection is decimal p ? p >= Objectif : null;
    }

    /// <summary>
    /// S54 : objectifs mensuels des commerciaux. Réalisé = chiffre d'affaires HT facturé net des avoirs du mois, attribué comme pour
    /// les commissions (commercial de la facture, à défaut celui du client). Projection (mois en cours) = réalisé ÷ jours écoulés × jours du mois.
    /// </summary>
    public class ObjectifService
    {
        private readonly ApplicationDbContext _db;
        private readonly PilotageService _pilotage;
        public ObjectifService(ApplicationDbContext db, PilotageService pilotage) { _db = db; _pilotage = pilotage; }

        public async Task<List<SuiviObjectif>> SuiviAsync(int annee, int mois, DateTime aujourdhui, int? commercialId = null)
        {
            var debut = new DateTime(annee, mois, 1);
            var fin = debut.AddMonths(1).AddDays(-1);
            var commissions = (await _pilotage.CommissionsAsync(debut, fin)).Where(l => l.CommercialId != null).ToDictionary(l => l.CommercialId!.Value);
            var objectifs = await _db.ObjectifsCommerciaux.AsNoTracking().Where(o => o.Annee == annee && o.Mois == mois)
                .ToDictionaryAsync(o => o.CommercialId, o => o.MontantHt);
            var commerciaux = await _db.Commerciaux.AsNoTracking().Where(c => commercialId == null || c.Id == commercialId).OrderBy(c => c.Nom).ToListAsync();
            var jour = aujourdhui.Date;
            var enCours = jour >= debut && jour <= fin;
            var ecoules = (jour - debut).Days + 1;
            return commerciaux
                .Select(c =>
                {
                    var realise = commissions.TryGetValue(c.Id, out var l) ? l.Facture - l.Avoirs : 0m;
                    decimal? projection = enCours ? CalculTotaux.Arrondir(realise / ecoules * fin.Day) : jour > fin ? realise : null;
                    return new SuiviObjectif(c.Id, c.Nom, c.EstActif, objectifs.TryGetValue(c.Id, out var o) ? o : null, realise, projection);
                })
                .Where(s => s.Actif || s.Objectif != null || s.Realise != 0)
                .ToList();
        }

        /// <summary>Enregistre les objectifs du mois (montant vide ou nul = pas d'objectif).</summary>
        public async Task<string?> EnregistrerAsync(int annee, int mois, IReadOnlyDictionary<int, decimal?> montants)
        {
            if (montants.Values.Any(m => m is < 0 or >= 1_000_000_000)) return "Les objectifs doivent être positifs.";
            var ids = montants.Keys.ToList();
            if (await _db.Commerciaux.CountAsync(c => ids.Contains(c.Id)) != ids.Count) return "Commercial inconnu.";
            var existants = await _db.ObjectifsCommerciaux.Where(o => o.Annee == annee && o.Mois == mois && ids.Contains(o.CommercialId)).ToListAsync();
            foreach (var (id, montant) in montants)
            {
                var o = existants.FirstOrDefault(x => x.CommercialId == id);
                if (montant is not > 0) { if (o != null) _db.ObjectifsCommerciaux.Remove(o); continue; }
                if (o == null) _db.ObjectifsCommerciaux.Add(new ObjectifCommercial { CommercialId = id, Annee = annee, Mois = mois, MontantHt = Math.Round(montant.Value, 3) });
                else o.MontantHt = Math.Round(montant.Value, 3);
            }
            await _db.SaveChangesAsync();
            return null;
        }

        /// <summary>Reprend les objectifs du mois précédent pour les commerciaux qui n'en ont pas encore ce mois-ci.</summary>
        public async Task<int> CopierMoisPrecedentAsync(int annee, int mois)
        {
            var precedent = new DateTime(annee, mois, 1).AddMonths(-1);
            var avant = await _db.ObjectifsCommerciaux.AsNoTracking().Where(o => o.Annee == precedent.Year && o.Mois == precedent.Month).ToListAsync();
            var deja = await _db.ObjectifsCommerciaux.Where(o => o.Annee == annee && o.Mois == mois).Select(o => o.CommercialId).ToListAsync();
            var nouveaux = avant.Where(o => !deja.Contains(o.CommercialId)).ToList();
            _db.ObjectifsCommerciaux.AddRange(nouveaux.Select(o => new ObjectifCommercial { CommercialId = o.CommercialId, Annee = annee, Mois = mois, MontantHt = o.MontantHt }));
            await _db.SaveChangesAsync();
            return nouveaux.Count;
        }
    }
}
