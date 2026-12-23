using System.ComponentModel.DataAnnotations;

namespace GestionCommerciale.Models.Enums
{
    /// <summary>S35 : suivi d'un chèque ou d'une traite reçus. Null : autre mode de règlement, ou effet saisi avant S35 (non suivi).
    /// Un effet impayé est un règlement annulé et marqué « Impaye » (règle existante).</summary>
    public enum EtatEffet
    {
        [Display(Name = "En portefeuille")] EnPortefeuille = 1,
        [Display(Name = "Remis en banque")] Remis = 2,
        [Display(Name = "Encaissé")] Encaisse = 3
    }

    /// <summary>S35 : que faire quand une commande fait dépasser le plafond de crédit du client.</summary>
    public enum ControlePlafond
    {
        [Display(Name = "Aucun contrôle")] Aucun = 0,
        [Display(Name = "Avertir")] Alerte = 1,
        [Display(Name = "Bloquer (un administrateur peut passer outre)")] Blocage = 2
    }
}
