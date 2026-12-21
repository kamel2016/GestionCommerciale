using GestionCommerciale.Models;

namespace GestionCommerciale.Services.Interface
{
    public interface IReglementService
    {
        Task<List<Reglement>> GetByFactureAsync(int factureId);
        Task<Reglement> AjouterAsync(Reglement reglement);
        /// <summary>Annule un règlement (motif obligatoire) : la ligne est conservée, la facture est recalculée.</summary>
        Task AnnulerAsync(int reglementId, string? motif);

        /// <summary>Déclare impayé un chèque ou une traite : le règlement est annulé et marqué impayé, la créance se rouvre. Motif facultatif.</summary>
        Task DeclarerImpayeAsync(int reglementId, string? motif);
        Task RecalculerFactureAsync(int factureId);
    }
}