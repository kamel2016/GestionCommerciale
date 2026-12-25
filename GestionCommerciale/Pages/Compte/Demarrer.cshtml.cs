using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace GestionCommerciale.Pages.Compte;

/// <summary>
/// S68 : page d'ouverture de l'application installée (manifest « start_url »). Chacun arrive sur son espace : le livreur
/// sur ses livraisons, le commercial sur ses clients, le client revendeur sur son portail, les autres sur l'accueil.
/// Non connecté : la connexion est demandée puis ramène ici (dossier /Compte réservé aux comptes connectés).
/// </summary>
public class DemarrerModel : PageModel
{
    public IActionResult OnGet() => LocalRedirect(Securite.Roles.Accueil(User.IsInRole));
}
