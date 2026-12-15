using GestionCommerciale.Models;

namespace GestionCommerciale.Services.Interface
{
    public interface IFactureService
    {
        Task<Facture> CreerDepuisBonLivraisonAsync(int blId);
        /// <summary>Facture directe BROUILLON pour un client passager : lignes (article, quantité entière) au prix, TVA et FODEC de l'article, figés.</summary>
        Task<Facture> CreerDirecteAsync(int clientId, IEnumerable<(int ArticleId, int Quantite)> lignes);
        void Recalculer(Facture f, ParametresSociete p);
        Task<(bool, string?)> ValiderAsync(int id);
        Task<(bool, string?)> AnnulerAsync(int id);
    }
}