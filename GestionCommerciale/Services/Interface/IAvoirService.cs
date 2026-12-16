using GestionCommerciale.Models;

namespace GestionCommerciale.Services.Interface
{
    public interface IAvoirService
    {
        /// <summary>
        /// Crée un avoir en BROUILLON sur une facture validée (règle de calcul 2). Pour chaque ligne : la ligne de la facture, la quantité à
        /// créditer (entière, jamais plus que le facturé moins les avoirs déjà faits) et si les articles reviennent en stock. Motif obligatoire.
        /// Lève InvalidOperationException avec un message clair ; dans ce cas rien n'est enregistré.
        /// </summary>
        Task<Avoir> CreerAsync(int factureId, string? motif, IEnumerable<(int LigneFactureId, int Quantite, bool RetourStock)> lignes);

        /// <summary>Valide l'avoir : numéro AV, retour en stock des lignes cochées, déduction du reste dû de la facture. Tout ou rien.</summary>
        Task<(bool Succes, string? Erreur)> ValiderAsync(int avoirId);

        /// <summary>Abandonne un avoir en brouillon. Un avoir validé ne s'annule pas.</summary>
        Task AnnulerBrouillonAsync(int avoirId);
    }
}
