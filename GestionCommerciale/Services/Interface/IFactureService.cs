using GestionCommerciale.Models;

namespace GestionCommerciale.Services.Interface
{
    public interface IFactureService
    {
        Task<Facture> CreerDepuisBonLivraisonAsync(int blId);
        /// <summary>Facture directe BROUILLON pour un client passager : lignes (article, quantité entière) au prix, TVA et FODEC de l'article, figés.</summary>
        Task<Facture> CreerDirecteAsync(int clientId, IEnumerable<(int ArticleId, int Quantite)> lignes);
        /// <summary>BL validés d'un client en compte, non facturés, dont la date est dans le mois donné : ceux qu'une facture mensuelle peut regrouper.</summary>
        Task<List<BonLivraison>> BonsAFacturerAsync(int clientId, int annee, int mois);
        /// <summary>Facture mensuelle BROUILLON d'un client en compte : regroupe les BL donnés (tous validés, non facturés, du même client).</summary>
        Task<Facture> CreerMensuelleAsync(int clientId, IEnumerable<int> blIds);
        void Recalculer(Facture f, ParametresSociete p);
        Task<(bool, string?)> ValiderAsync(int id);
        Task<(bool, string?)> AnnulerAsync(int id);
    }
}