// Models/BonLivraison.cs
using System.ComponentModel.DataAnnotations;
using GestionCommerciale.Enums;

namespace GestionCommerciale.Models
{
    public class BonLivraison
    {
        public int ID { get; set; }

        [Display(Name = "N° BL")]
        public string Numero { get; set; } = string.Empty;

        [Display(Name = "Date")]
        public DateTime Date { get; set; } = DateTime.Now;

        public int? ClientId { get; set; }
        public Client? Client { get; set; }

        public int? CommandeClientId { get; set; }
        public CommandeClient? CommandeClient { get; set; }

        public StatutBonLivraison Statut { get; set; } = StatutBonLivraison.Brouillon;

        public string? Commentaire { get; set; }

        /// <summary>S37 : dépôt d'où la marchandise est sortie (null : dépôt principal).</summary>
        public int? DepotId { get; set; }

        // ── S38 : livraison sur le terrain ──
        public int? TourneeId { get; set; }
        public Tournee? Tournee { get; set; }
        /// <summary>Ordre de passage dans la tournée (1, 2, 3…).</summary>
        public int OrdreTournee { get; set; }
        /// <summary>
        /// Suivi de livraison. Vide pour les BL validés avant S38 (déjà livrés, non suivis) : ils n'apparaissent pas dans les
        /// bons à livrer. Un BL validé depuis S38 commence à « À livrer ».
        /// </summary>
        public StatutLivraison? StatutLivraison { get; set; }
        public DateTime? DateLivraisonEffective { get; set; }
        [System.ComponentModel.DataAnnotations.StringLength(80)] public string? Receptionnaire { get; set; }
        [System.ComponentModel.DataAnnotations.StringLength(200)] public string? MotifEchec { get; set; }
        /// <summary>Somme remise au livreur à la livraison (pour le contrôle de la caisse au retour ; le règlement se saisit sur la facture).</summary>
        public decimal? MontantEncaisse { get; set; }
        public GestionCommerciale.Models.Enums.ModeReglement? ModeEncaissement { get; set; }

        public ICollection<LigneBonLivraison> Lignes { get; set; } = new List<LigneBonLivraison>();

        public decimal TotalHT => Lignes.Sum(l => l.TotalHT);
    }
}