using GestionCommerciale.Data;
using GestionCommerciale.Models;
using GestionCommerciale.Models.Enums;
using GestionCommerciale.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;

namespace GestionCommerciale.Pages.Livraisons;

/// <summary>S38 : une tournée (ordre de passage, départ, résultats, retour, documents).</summary>
public class TourneeModel : PageModel
{
    private readonly ApplicationDbContext _db;
    private readonly TourneeService _tournees;
    public TourneeModel(ApplicationDbContext db, TourneeService tournees) { _db = db; _tournees = tournees; }

    public Tournee Tournee { get; private set; } = null!;
    public List<BonLivraison> ALivrer { get; private set; } = new();
    public HashSet<int> BonsAvecPreuve { get; private set; } = new();   // S45

    public async Task<IActionResult> OnGetAsync(int id)
    {
        if (!await ChargerAsync(id)) return NotFound();
        return Page();
    }

    private async Task<bool> ChargerAsync(int id)
    {
        var t = await _tournees.ChargerAsync(id);
        if (t == null) return false;
        Tournee = t;
        await Pages.Chauffeur.IndexModel.PreuvesAsync(_db, ViewData, t.Bons.Select(b => b.ID), BonsAvecPreuve);   // S45
        if (t.Statut is StatutTournee.Planifiee or StatutTournee.EnCours) ALivrer = await _tournees.BonsALivrerAsync();
        return true;
    }

    private IActionResult Fin(int id, string? erreur, string succes)
    {
        if (erreur == null) TempData["Succes"] = succes; else TempData["Erreur"] = erreur;
        return RedirectToPage(new { id });
    }

    public async Task<IActionResult> OnPostAjouterAsync(int id, List<int> bons) => Fin(id, await _tournees.AjouterBonsAsync(id, bons), "Bons ajoutés à la tournée.");
    public async Task<IActionResult> OnPostRetirerAsync(int id, int bon) => Fin(id, await _tournees.RetirerBonAsync(id, bon), "Bon retiré de la tournée.");
    public async Task<IActionResult> OnPostDeplacerAsync(int id, int bon, int sens) => Fin(id, await _tournees.DeplacerAsync(id, bon, sens), "Ordre de passage modifié.");
    public async Task<IActionResult> OnPostDemarrerAsync(int id) => Fin(id, await _tournees.DemarrerAsync(id), "Départ noté : bonne route.");
    public async Task<IActionResult> OnPostTerminerAsync(int id) => Fin(id, await _tournees.TerminerAsync(id), "Tournée terminée.");
    public async Task<IActionResult> OnPostAnnulerAsync(int id) => Fin(id, await _tournees.AnnulerAsync(id), "Tournée annulée : ses bons sont de nouveau à livrer.");

    public async Task<IActionResult> OnPostResultatAsync(int id, int bon, bool livree, string? receptionnaire, string? motif, decimal? montant, ModeReglement? mode,
        string? signature, string? photo, string? remarque, double? lat, double? lng, double? precision)
        => Fin(id, await _tournees.NoterLivraisonAsync(new SaisieLivraison(bon, livree, receptionnaire, motif, montant, mode,
            new SaisiePreuve(signature, photo, remarque, lat, lng, precision, User.Identity?.Name ?? ""))), livree ? "Livraison notée." : "Non-livraison notée.");

    public async Task<IActionResult> OnGetChargementAsync(int id)
    {
        if (!await ChargerAsync(id)) return NotFound();
        return File(TourneeService.ChargementPdf(Tournee, await SocieteAsync()), "application/pdf", $"Chargement-{Tournee.Numero}.pdf");
    }

    public async Task<IActionResult> OnGetFeuilleDeRouteAsync(int id)
    {
        if (!await ChargerAsync(id)) return NotFound();
        return File(TourneeService.FeuilleDeRoutePdf(Tournee, await SocieteAsync()), "application/pdf", $"Feuille-de-route-{Tournee.Numero}.pdf");
    }

    private async Task<string> SocieteAsync() => await _db.ParametresSociete.AsNoTracking().Select(p => p.RaisonSociale).FirstOrDefaultAsync() ?? "";
}
