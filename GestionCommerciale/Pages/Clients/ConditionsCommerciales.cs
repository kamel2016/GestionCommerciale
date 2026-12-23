using GestionCommerciale.Data;
using GestionCommerciale.Models;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;

namespace GestionCommerciale.Pages.Clients
{
    /// <summary>S34 : listes et règles du bloc « Conditions commerciales » de la fiche client (création et modification).</summary>
    public class ConditionsCommerciales
    {
        public bool GrillesActives { get; init; }
        public bool EstAdmin { get; init; }
        public decimal RemiseMaximale { get; init; } = 100m;
        public List<SelectListItem> Grilles { get; init; } = new();

        public static async Task<ConditionsCommerciales> ChargerAsync(ApplicationDbContext? db, bool estAdmin)
        {
            if (db == null) return new ConditionsCommerciales { EstAdmin = estAdmin };
            var p = await db.ParametresSociete.AsNoTracking().FirstOrDefaultAsync() ?? new ParametresSociete();
            return new ConditionsCommerciales
            {
                EstAdmin = estAdmin,
                GrillesActives = p.GrillesTarifairesActives,
                RemiseMaximale = p.RemiseMaximaleVendeur,
                Grilles = await db.GrillesTarifaires.AsNoTracking().OrderBy(g => g.Nom)
                    .Select(g => new SelectListItem { Value = g.Id.ToString(), Text = g.EstActive ? g.Nom : g.Nom + " (désactivée)" }).ToListAsync()
            };
        }

        /// <summary>Un vendeur ne change pas la grille d'un client et ne dépasse pas la remise maximale (sauf à garder la remise déjà accordée).</summary>
        public void Appliquer(Client saisie, Client? existant, ModelStateDictionary erreurs)
        {
            if (EstAdmin) return;
            saisie.GrilleTarifaireId = existant?.GrilleTarifaireId;
            if (saisie.RemiseDefaut != (existant?.RemiseDefaut ?? 0m) && saisie.RemiseDefaut > RemiseMaximale)
                erreurs.AddModelError("Client.RemiseDefaut",
                    $"Remise maximale pour un vendeur : {RemiseMaximale.ToString("0.##", new System.Globalization.CultureInfo("fr-FR"))} %. Demandez à un administrateur.");
        }
    }
}
