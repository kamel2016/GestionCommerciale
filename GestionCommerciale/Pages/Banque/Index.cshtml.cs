using GestionCommerciale.Data;
using GestionCommerciale.Helpers;
using GestionCommerciale.Models;
using GestionCommerciale.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;

namespace GestionCommerciale.Pages.Banque;

/// <summary>S62 : rapprochement bancaire (administrateur).</summary>
public class IndexModel(ApplicationDbContext db, RapprochementService service, Securite.Journal journal) : PageModel
{
    public const int TailleMax = 5 * 1024 * 1024;
    public const int Affichees = 300;

    [BindProperty(SupportsGet = true)] public string Vue { get; set; } = "a-rapprocher";
    [BindProperty(SupportsGet = true)] public string? Compte { get; set; }

    public List<LigneBanque> Lignes { get; private set; } = [];
    public int Total { get; private set; }
    public Dictionary<int, List<Candidat>> Candidats { get; private set; } = [];
    public Dictionary<int, string> Pieces { get; private set; } = [];
    public IReadOnlyList<RapprochementService.PieceNonVue> NonVues { get; private set; } = [];
    public List<string> Comptes { get; private set; } = [];
    public (int Nb, decimal Somme) ARapprocher { get; private set; }
    public int NbRapprochees { get; private set; }
    public int NbSansPiece { get; private set; }

    public async Task OnGetAsync()
    {
        Comptes = await db.LignesBanque.Select(l => l.Compte).Distinct().OrderBy(c => c).ToListAsync();
        var q = db.LignesBanque.AsQueryable();
        if (!string.IsNullOrWhiteSpace(Compte)) q = q.Where(l => l.Compte == Compte);
        var stats = await q.GroupBy(l => l.Statut).Select(g => new { g.Key, Nb = g.Count(), Somme = g.Sum(x => x.Montant) }).ToListAsync();
        var ar = stats.FirstOrDefault(s => s.Key == StatutLigneBanque.ARapprocher);
        ARapprocher = (ar?.Nb ?? 0, ar?.Somme ?? 0);
        NbRapprochees = stats.FirstOrDefault(s => s.Key == StatutLigneBanque.Rapprochee)?.Nb ?? 0;
        NbSansPiece = stats.FirstOrDefault(s => s.Key == StatutLigneBanque.Ignoree)?.Nb ?? 0;

        q = Vue switch
        {
            "rapprochees" => q.Where(l => l.Statut == StatutLigneBanque.Rapprochee),
            "sans-piece" => q.Where(l => l.Statut == StatutLigneBanque.Ignoree),
            "toutes" => q,
            _ => q.Where(l => l.Statut == StatutLigneBanque.ARapprocher)
        };
        if (Vue is not ("rapprochees" or "sans-piece" or "toutes")) Vue = "a-rapprocher";
        Total = await q.CountAsync();
        Lignes = await q.OrderByDescending(l => l.Date).ThenBy(l => l.Id).Take(Affichees).ToListAsync();

        var aTraiter = Lignes.Where(l => l.Statut == StatutLigneBanque.ARapprocher).ToList();
        Candidats = await service.CandidatsAsync(aTraiter);

        var idsR = Lignes.Where(l => l.ReglementId != null).Select(l => l.ReglementId!.Value).ToList();
        var idsP = Lignes.Where(l => l.PaiementFournisseurId != null).Select(l => l.PaiementFournisseurId!.Value).ToList();
        var regs = await db.Reglements.AsNoTracking().Where(r => idsR.Contains(r.Id))
            .Select(r => new { r.Id, r.Mode, r.Reference, Client = r.Facture.Client != null ? r.Facture.Client.Nom : "", r.Facture.Numero }).ToListAsync();
        var paies = await db.PaiementsFournisseur.AsNoTracking().Where(p => idsP.Contains(p.Id))
            .Select(p => new { p.Id, p.Mode, p.Reference, p.FactureAchat.Fournisseur.Nom, p.FactureAchat.Numero }).ToListAsync();
        foreach (var l in Lignes)
        {
            if (l.ReglementId is int r && regs.FirstOrDefault(x => x.Id == r) is { } rg)
                Pieces[l.Id] = $"{rg.Mode.Libelle()}{(rg.Reference != null ? " " + rg.Reference : "")} de {rg.Client}, facture {rg.Numero}";
            else if (l.PaiementFournisseurId is int p && paies.FirstOrDefault(x => x.Id == p) is { } pf)
                Pieces[l.Id] = $"{pf.Mode.Libelle()}{(pf.Reference != null ? " " + pf.Reference : "")} à {pf.Nom}, facture {pf.Numero}";
            else if (l.NumeroRemise != null)
                Pieces[l.Id] = $"Remise {l.NumeroRemise}";
        }
        NonVues = await service.PiecesNonVuesAsync(DateTime.Today);
    }

    private IActionResult Retour() => RedirectToPage(new { Vue, Compte });
    private string? Utilisateur => User.Identity?.Name;

    public async Task<IActionResult> OnPostImporterAsync(IFormFile? fichier, string? compteImport)
    {
        if (fichier == null || fichier.Length == 0) { TempData["ErrorMessage"] = "Choisissez le fichier du relevé."; return Retour(); }
        if (fichier.Length > TailleMax) { TempData["ErrorMessage"] = "Fichier trop gros (5 Mo au plus)."; return Retour(); }
        if (string.IsNullOrWhiteSpace(compteImport)) { TempData["ErrorMessage"] = "Indiquez le compte bancaire (par exemple « BIAT courant »)."; return Retour(); }
        await using var flux = new MemoryStream();
        await fichier.CopyToAsync(flux);
        flux.Position = 0;
        var lu = RapprochementService.Lire(flux, fichier.FileName);
        if (lu.Erreur != null) { TempData["ErrorMessage"] = lu.Erreur; return Retour(); }
        var r = await service.ImporterAsync(compteImport, lu.Lignes, Utilisateur);
        await journal.NoterAsync("Relevé bancaire importé", $"{compteImport.Trim()} : {r.Ajoutees} opération(s) ajoutée(s), {r.Doublons} déjà connue(s), {r.RapprocheesAuto} rapprochée(s) automatiquement");
        TempData["SuccessMessage"] = $"{r.Ajoutees} opération{(r.Ajoutees > 1 ? "s" : "")} ajoutée{(r.Ajoutees > 1 ? "s" : "")}"
            + (r.Doublons > 0 ? $", {r.Doublons} déjà importée{(r.Doublons > 1 ? "s" : "")} (ignorée{(r.Doublons > 1 ? "s" : "")})" : "")
            + $". {r.RapprocheesAuto} rapprochée{(r.RapprocheesAuto > 1 ? "s" : "")} automatiquement."
            + (lu.LignesIgnorees > 0 ? $" {lu.LignesIgnorees} ligne{(lu.LignesIgnorees > 1 ? "s" : "")} sans date ni montant (soldes, totaux) non reprise{(lu.LignesIgnorees > 1 ? "s" : "")}." : "");
        Compte = compteImport.Trim(); Vue = "a-rapprocher";
        return Retour();
    }

    public async Task<IActionResult> OnPostAutoAsync()
    {
        var n = await service.RapprocherAutomatiquementAsync(Utilisateur);
        TempData["SuccessMessage"] = n == 0 ? "Aucune nouvelle correspondance certaine." : $"{n} ligne{(n > 1 ? "s" : "")} rapprochée{(n > 1 ? "s" : "")} automatiquement.";
        return Retour();
    }

    public async Task<IActionResult> OnPostRapprocherAsync(int id, string cle)
    {
        var e = await service.RapprocherAsync(id, cle, Utilisateur);
        if (e != null) TempData["ErrorMessage"] = e;
        else { TempData["SuccessMessage"] = "Ligne rapprochée."; await journal.NoterAsync("Rapprochement bancaire", $"Ligne {id} ↔ {cle}"); }
        return Retour();
    }

    public async Task<IActionResult> OnPostSansPieceAsync(int id, string? commentaire)
    {
        var e = await service.SansPieceAsync(id, commentaire, Utilisateur);
        if (e != null) TempData["ErrorMessage"] = e;
        else { TempData["SuccessMessage"] = "Ligne justifiée sans pièce."; await journal.NoterAsync("Rapprochement bancaire", $"Ligne {id} sans pièce : {commentaire}"); }
        return Retour();
    }

    public async Task<IActionResult> OnPostDefaireAsync(int id)
    {
        var e = await service.DefaireAsync(id);
        if (e != null) TempData["ErrorMessage"] = e;
        else { TempData["SuccessMessage"] = "Rapprochement annulé : la ligne est de nouveau à rapprocher."; await journal.NoterAsync("Rapprochement bancaire annulé", $"Ligne {id}"); }
        return Retour();
    }
}
