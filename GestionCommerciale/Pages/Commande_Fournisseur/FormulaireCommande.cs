using GestionCommerciale.Data;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;

namespace GestionCommerciale.Pages.Commande_Fournisseur
{
    /// <summary>S20 : saisie d'une commande fournisseur (création et modification). Les montants sont recalculés par AchatService.</summary>
    public class FormulaireCommande
    {
        public class Ligne
        {
            public int? ArticleId { get; set; }
            public int? Quantite { get; set; }
            public decimal? PrixUnitaireHT { get; set; }
        }

        public int? FournisseurId { get; set; }
        public DateTime? DateLivraisonPrevue { get; set; }
        public string? Commentaire { get; set; }
        public List<Ligne> Lignes { get; set; } = new() { new Ligne { Quantite = 1 } };
    }

    /// <summary>Listes de choix du formulaire : fournisseurs actifs, articles actifs avec leur prix d'achat et leur TVA.</summary>
    public class ListesCommande
    {
        public sealed record ArticleChoix(int Id, string Texte, decimal PrixAchatHT, decimal TauxTVA);

        public List<SelectListItem> Fournisseurs { get; private set; } = new();
        public List<ArticleChoix> Articles { get; private set; } = new();

        public static async Task<ListesCommande> ChargerAsync(ApplicationDbContext db, int? fournisseurInactifAGarder = null)
        {
            return new ListesCommande
            {
                Fournisseurs = await db.Fournisseurs.AsNoTracking()
                    .Where(f => f.EstActif || f.Id == fournisseurInactifAGarder)
                    .OrderBy(f => f.Nom)
                    .Select(f => new SelectListItem { Value = f.Id.ToString(), Text = f.Nom })
                    .ToListAsync(),
                Articles = await db.Articles.AsNoTracking()
                    .Where(a => a.EstActif)
                    .OrderBy(a => a.Libelle)
                    .Select(a => new ArticleChoix(a.ID, a.Reference + " - " + a.Libelle, a.PrixAchatHT, a.TauxTVA))
                    .ToListAsync()
            };
        }
    }
}
