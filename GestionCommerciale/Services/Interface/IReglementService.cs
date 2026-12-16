using GestionCommerciale.Models;

namespace GestionCommerciale.Services.Interface
{
    public interface IReglementService
    {
        Task<List<Reglement>> GetByFactureAsync(int factureId);
        Task<Reglement> AjouterAsync(Reglement reglement);
        /// <summary>Annule un règlement (motif obligatoire) : la ligne est conservée, la facture est recalculée.</summary>
        Task AnnulerAsync(int reglementId, string? motif);
        Task RecalculerFactureAsync(int factureId);
    }
}