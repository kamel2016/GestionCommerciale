using GestionCommerciale.Data;
using GestionCommerciale.Enums;
using GestionCommerciale.Helpers;
using GestionCommerciale.Models;
using GestionCommerciale.Services.Interface;
using Microsoft.EntityFrameworkCore;

namespace GestionCommerciale.Services
{
    /// <summary>
    /// Avoirs (S13). Un avoir corrige une facture validée SANS la modifier : il vient en déduction de son reste dû. Prix, remise, TVA et FODEC
    /// sont ceux des lignes de la facture ; la remise globale de la facture s'applique ; aucun timbre. Règles non encore validées par le
    /// comptable (série « AV », timbre jamais extourné, retenue à la source non touchée) : voir docs/REGLES-FISCALES.md §8.
    /// </summary>
    public class AvoirService : IAvoirService
    {
        public const string SourceAvoir = "Avoir";
        public const string TypeNumero = "AV";

        private readonly ApplicationDbContext _db;
        private readonly INumerotationService _numerotation;
        private readonly TimeProvider _temps;
        private readonly IStockService _stock;

        public AvoirService(ApplicationDbContext db, INumerotationService numerotation, TimeProvider? temps = null, IStockService? stock = null)
        {
            _db = db;
            _numerotation = numerotation;
            _temps = temps ?? TimeProvider.System;
            _stock = stock ?? new StockService(db);
        }

        public async Task<Avoir> CreerAsync(int factureId, string? motif, IEnumerable<(int LigneFactureId, int Quantite, bool RetourStock)> lignes)
        {
            var facture = await _db.Factures.Include(f => f.Lignes).FirstOrDefaultAsync(f => f.Id == factureId)
                ?? throw new InvalidOperationException("Facture introuvable.");
            if (facture.Statut != StatutFacture.Validee)
                throw new InvalidOperationException("Un avoir ne peut porter que sur une facture validée.");
            if (facture.RegleCalcul < 2)
                throw new InvalidOperationException("Cette ancienne facture n'a pas de lignes exploitables pour un avoir : voir le comptable.");

            motif = motif?.Trim();
            if (string.IsNullOrEmpty(motif))
                throw new InvalidOperationException("Indiquez le motif de l'avoir.");
            if (motif.Length > 250)
                throw new InvalidOperationException("Le motif est limité à 250 caractères.");

            var demandees = lignes.GroupBy(l => l.LigneFactureId)
                .Select(g => (Id: g.Key, Quantite: g.Sum(x => x.Quantite), Retour: g.Any(x => x.RetourStock))).ToList();
            if (demandees.Count == 0)
                throw new InvalidOperationException("L'avoir ne contient aucune ligne.");

            var dejaCredite = await _db.LignesAvoir.AsNoTracking()
                .Where(l => l.Avoir.FactureId == factureId && l.Avoir.Statut != StatutAvoir.Annule)
                .GroupBy(l => l.LigneFactureId).Select(g => new { Id = g.Key, Quantite = g.Sum(x => x.Quantite) })
                .ToDictionaryAsync(x => x.Id, x => x.Quantite);

            var avoir = new Avoir { FactureId = facture.Id, ClientId = facture.ClientId, Motif = motif, Date = _temps.GetLocalNow().Date, RemiseGlobalePourcent = facture.RemiseGlobalePourcent };
            foreach (var d in demandees)
            {
                var source = facture.Lignes.FirstOrDefault(l => l.Id == d.Id)
                    ?? throw new InvalidOperationException("Une des lignes n'appartient pas à cette facture.");
                if (d.Quantite <= 0)
                    throw new InvalidOperationException("Les quantités à créditer doivent être des nombres entiers supérieurs à zéro.");
                var deja = dejaCredite.GetValueOrDefault(source.Id);
                var reste = source.Quantite - deja;
                if (d.Quantite > reste)
                    throw new InvalidOperationException(
                        $"« {source.Designation} » : {source.Quantite:0.###} facturé(s), {deja:0.###} déjà crédité(s) : il reste {reste:0.###} à créditer au maximum.");

                avoir.Lignes.Add(new LigneAvoir
                {
                    LigneFactureId = source.Id, ArticleId = source.ArticleId, Designation = source.Designation, Quantite = d.Quantite,
                    PrixUnitaireHt = source.PrixUnitaireHt, RemisePourcent = source.RemisePourcent, TauxTva = source.TauxTva,
                    SoumiseFodec = source.SoumiseFodec, RetourStock = d.Retour,
                    TotalHt = CalculTotaux.Arrondir(d.Quantite * source.PrixUnitaireHt * (1 - source.RemisePourcent / 100m))
                });
            }

            var p = await _db.ParametresSociete.FirstOrDefaultAsync();
            if (p == null || !p.EstCompletPourFacturer())
                throw new InvalidOperationException(FactureService.MessageParametresNonRenseignes);
            avoir.TauxFodec = p.TauxFodec;
            avoir.BaseTvaInclutFodec = p.BaseTvaInclutFodec;
            var totaux = CalculTotaux.CalculerTotaux(avoir.Lignes.Select(l => (l.TotalHt, l.TauxTva, l.SoumiseFodec)),
                avoir.RemiseGlobalePourcent, p.TauxFodec, p.BaseTvaInclutFodec, 0m);     // timbre : jamais sur un avoir
            avoir.TotalHt = totaux.TotalHTNet;
            avoir.MontantFodec = totaux.MontantFodec;
            avoir.TotalTva = totaux.TotalTVA;
            avoir.TotalTtc = totaux.TotalTTC;

            _db.Avoirs.Add(avoir);
            await _db.SaveChangesAsync();
            return avoir;
        }

        public async Task<(bool Succes, string? Erreur)> ValiderAsync(int avoirId)
        {
            await using var tx = await _db.Database.BeginTransactionAsync();
            var avoir = await _db.Avoirs.Include(a => a.Lignes).Include(a => a.Facture).FirstOrDefaultAsync(a => a.Id == avoirId);
            if (avoir == null) return (false, "Avoir introuvable.");
            if (avoir.Statut != StatutAvoir.Brouillon) return (false, "Cet avoir est déjà validé ou annulé.");

            var facture = avoir.Facture;
            if (facture.Statut != StatutFacture.Validee) return (false, "La facture d'origine n'est plus validée : l'avoir ne peut pas être validé.");

            var reste = facture.TotalTtc - facture.TotalAvoirs - facture.MontantRegle - facture.RetenueRecue;
            if (avoir.TotalTtc > reste)
                return (false, $"L'avoir ({FormatMontants.Dinars(avoir.TotalTtc)} DT) dépasse le reste à payer de la facture ({FormatMontants.Dinars(Math.Max(0, reste))} DT). " +
                               "Le remboursement ou le crédit client d'une facture déjà réglée n'est pas encore géré : rien n'a été enregistré.");

            // Les quantités sont REVÉRIFIÉES ici : deux brouillons créés au même instant ont pu passer chacun le contrôle. Deux validations de la
            // même facture ne peuvent pas se croiser (la facture, lue avant, est réécrite avec contrôle de version).
            var ids = avoir.Lignes.Select(l => l.LigneFactureId).ToList();
            var facturees = await _db.LignesFacture.AsNoTracking().Where(l => ids.Contains(l.Id)).ToDictionaryAsync(l => l.Id, l => l.Quantite);
            var dejaValides = (await _db.LignesAvoir.AsNoTracking()
                    .Where(l => ids.Contains(l.LigneFactureId) && l.AvoirId != avoir.Id && l.Avoir.Statut == StatutAvoir.Valide)
                    .Select(l => new { l.LigneFactureId, l.Quantite }).ToListAsync())
                .GroupBy(l => l.LigneFactureId).ToDictionary(g => g.Key, g => g.Sum(l => l.Quantite));
            if (avoir.Lignes.GroupBy(l => l.LigneFactureId).Any(g => g.Sum(l => l.Quantite) + dejaValides.GetValueOrDefault(g.Key) > facturees[g.Key]))
                return (false, "La quantité créditée dépasserait la quantité facturée (un autre avoir a été validé). Rien n'a été enregistré : refaites ce brouillon.");

            var retours = avoir.Lignes.Where(l => l.RetourStock).GroupBy(l => l.ArticleId).OrderBy(g => g.Key)
                .Select(g => (ArticleId: g.Key, Quantite: (int)g.Sum(l => l.Quantite))).ToList();
            if (avoir.Lignes.Any(l => l.RetourStock && l.Quantite != decimal.Truncate(l.Quantite)))
                return (false, "Un retour en stock ne peut porter que sur des quantités entières.");

            var date = _temps.GetLocalNow().Date;
            avoir.Numero = await _numerotation.ProchainNumeroAsync(TypeNumero, date);
            avoir.Date = date;
            avoir.Statut = StatutAvoir.Valide;

            facture.TotalAvoirs += avoir.TotalTtc;
            facture.StatutPaiement = ReglementService.StatutPour(facture.TotalTtc, facture.TotalAvoirs, facture.MontantRegle, facture.RetenueRecue);
            _db.Entry(facture).Property(f => f.TotalAvoirs).IsModified = true;      // la facture est réécrite : contrôle de version

            foreach (var (articleId, quantite) in retours)
                await _stock.EnregistrerMouvementAsync(articleId, TypeMouvementStock.RetourClient, quantite,
                    $"Avoir {avoir.Numero}", avoir.Numero, SourceAvoir, avoir.Id);

            try
            {
                await _db.SaveChangesAsync();
                await tx.CommitAsync();
            }
            catch (DbUpdateConcurrencyException)
            {
                return (false, "Cette facture ou un de ses articles vient d'être modifié par une autre opération. Rien n'a été enregistré : rechargez la page et recommencez.");
            }
            return (true, null);
        }

        public async Task AnnulerBrouillonAsync(int avoirId)
        {
            var avoir = await _db.Avoirs.FirstOrDefaultAsync(a => a.Id == avoirId)
                ?? throw new InvalidOperationException("Avoir introuvable.");
            if (avoir.Statut != StatutAvoir.Brouillon)
                throw new InvalidOperationException("Seul un avoir en brouillon peut être annulé : un avoir validé est définitif.");
            avoir.Statut = StatutAvoir.Annule;
            try
            {
                await _db.SaveChangesAsync();
            }
            catch (DbUpdateConcurrencyException)
            {
                throw new InvalidOperationException("Cet avoir vient d'être modifié par une autre opération : rechargez la page.");
            }
        }
    }
}
