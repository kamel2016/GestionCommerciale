using GestionCommerciale.Data;
using GestionCommerciale.Securite;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;

namespace GestionCommerciale.Pages
{
    public record ResultatRecherche(string Titre, string? Detail, string Lien);
    public record GroupeRecherche(string Nom, string Icone, List<ResultatRecherche> Resultats, bool Tronque);
    /// <summary>Article pour la saisie rapide : c = code-barres de la pièce, cc = du carton (S44), p = pièces par carton.</summary>
    public record ArticleRapide(int id, string r, string l, string? c, string? cc = null, int? p = null);

    /// <summary>
    /// S32 : recherche globale (champ du menu ; raccourci « / »). Cherche seulement dans ce que le profil connecté peut ouvrir :
    /// ventes pour Admin et Vente, stock et achats pour Admin et Stock. Un seul résultat exact (numéro de document, code-barres,
    /// référence) ouvre directement la fiche. Sans distinction de majuscules ; les accents comptent.
    /// </summary>
    public class RechercheModel : PageModel
    {
        public const int ParGroupe = 8;
        private readonly ApplicationDbContext _db;
        public RechercheModel(ApplicationDbContext db) => _db = db;

        [BindProperty(SupportsGet = true)] public string? Q { get; set; }
        public List<GroupeRecherche> Groupes { get; } = new();
        public int Total => Groupes.Sum(g => g.Resultats.Count);

        private bool Ventes => User.IsInRole(Roles.Admin) || User.IsInRole(Roles.Vente);
        private bool Stock => User.IsInRole(Roles.Admin) || User.IsInRole(Roles.Stock);

        public async Task<IActionResult> OnGetAsync()
        {
            var q = (Q ?? "").Trim();
            if (q.Length < 2) return Page();
            var m = q.ToLower();
            var exacts = new List<string>();

            async Task Ajouter<T>(string nom, string icone, IQueryable<T> requete, Func<T, ResultatRecherche> vers, Func<T, bool> exact)
            {
                var liste = await requete.Take(ParGroupe + 1).ToListAsync();
                if (liste.Count == 0) return;
                exacts.AddRange(liste.Where(exact).Select(x => vers(x).Lien));
                Groupes.Add(new GroupeRecherche(nom, icone, liste.Take(ParGroupe).Select(vers).ToList(), liste.Count > ParGroupe));
            }
            bool Egal(string? v) => v != null && v.Equals(q, StringComparison.OrdinalIgnoreCase);

            if (Ventes)
            {
                await Ajouter("Clients", "fa-users", _db.Clients.AsNoTracking()
                        .Where(c => c.Nom.ToLower().Contains(m) || c.Code.ToLower().Contains(m) || (c.MatriculeFiscale != null && c.MatriculeFiscale.ToLower().Contains(m))
                                 || (c.Email != null && c.Email.ToLower().Contains(m)) || (c.Telephone != null && c.Telephone.Contains(q)))
                        .OrderBy(c => c.Nom).Select(c => new { c.Id, c.Nom, c.Code, c.Telephone, c.MatriculeFiscale }),
                    c => new ResultatRecherche(c.Nom, string.Join(" · ", new[] { c.Code, c.MatriculeFiscale, c.Telephone }.Where(x => !string.IsNullOrWhiteSpace(x))), $"/clients/details/{c.Id}"),
                    c => Egal(c.Code) || Egal(c.MatriculeFiscale));
                await Ajouter("Devis", "fa-file-signature", _db.Devis.AsNoTracking()
                        .Where(d => d.Statut != Enums.StatutDevis.Remplace && (d.Numero.ToLower().Contains(m) || (d.NomProspect != null && d.NomProspect.ToLower().Contains(m)) || (d.Client != null && d.Client.Nom.ToLower().Contains(m))))
                        .OrderByDescending(d => d.Id).Select(d => new { d.Id, d.Numero, Nom = d.Client != null ? d.Client.Nom : d.NomProspect, d.DateDevis }),
                    d => new ResultatRecherche(d.Numero, $"{d.Nom} · {d.DateDevis:dd/MM/yyyy}", $"/Devis/Details/{d.Id}"), d => Egal(d.Numero));
                await Ajouter("Commandes clients", "fa-file-lines", _db.CommandesClient.AsNoTracking()
                        .Where(c => c.NumeroCommande.ToLower().Contains(m) || (c.Client != null && c.Client.Nom.ToLower().Contains(m)))
                        .OrderByDescending(c => c.Id).Select(c => new { c.Id, c.NumeroCommande, Nom = c.Client != null ? c.Client.Nom : "" }),
                    c => new ResultatRecherche(c.NumeroCommande, c.Nom, $"/Commande_Client/Details?id={c.Id}"), c => Egal(c.NumeroCommande));
                await Ajouter("Bons de livraison", "fa-truck", _db.BonsLivraison.AsNoTracking()
                        .Where(b => b.Numero.ToLower().Contains(m))
                        .OrderByDescending(b => b.ID).Select(b => new { b.ID, b.Numero }),
                    b => new ResultatRecherche(b.Numero, null, $"/BonsLivraison/Details/{b.ID}"), b => Egal(b.Numero));
                await Ajouter("Factures", "fa-file-invoice", _db.Factures.AsNoTracking()
                        .Where(f => (f.Numero != null && f.Numero.ToLower().Contains(m)) || (f.Client != null && f.Client.Nom.ToLower().Contains(m)))
                        .OrderByDescending(f => f.Id).Select(f => new { f.Id, f.Numero, Nom = f.Client != null ? f.Client.Nom : "", f.Date, f.TotalTtc }),
                    f => new ResultatRecherche(f.Numero ?? $"Brouillon n° {f.Id}", $"{f.Nom} · {f.Date:dd/MM/yyyy} · {Helpers.FormatMontants.Dinars(f.TotalTtc)} DT", $"/Factures/Details/{f.Id}"), f => Egal(f.Numero));
                await Ajouter("Avoirs", "fa-file-circle-minus", _db.Avoirs.AsNoTracking()
                        .Where(a => a.Numero != null && a.Numero.ToLower().Contains(m))
                        .OrderByDescending(a => a.Id).Select(a => new { a.Id, a.Numero }),
                    a => new ResultatRecherche(a.Numero!, null, $"/Avoirs/Details/{a.Id}"), a => Egal(a.Numero));
            }
            if (Stock)
            {
                await Ajouter("Articles", "fa-box", _db.Articles.AsNoTracking()
                        .Where(a => a.Reference.ToLower().Contains(m) || a.Libelle.ToLower().Contains(m) || (a.CodeBarre != null && a.CodeBarre.Contains(q)) || (a.CodeBarreCarton != null && a.CodeBarreCarton.Contains(q)))
                        .OrderBy(a => a.Reference).Select(a => new { a.ID, a.Reference, a.Libelle, a.Quantite, a.CodeBarre, a.CodeBarreCarton }),
                    a => new ResultatRecherche($"{a.Reference} – {a.Libelle}", $"Stock : {a.Quantite}", $"/Articles/Details/{a.ID}"), a => Egal(a.Reference) || Egal(a.CodeBarre) || Egal(a.CodeBarreCarton));
                await Ajouter("Fournisseurs", "fa-industry", _db.Fournisseurs.AsNoTracking()
                        .Where(f => f.Nom.ToLower().Contains(m) || (f.MatriculeFiscale != null && f.MatriculeFiscale.ToLower().Contains(m)) || (f.Email != null && f.Email.ToLower().Contains(m)))
                        .OrderBy(f => f.Nom).Select(f => new { f.Id, f.Nom, f.MatriculeFiscale }),
                    f => new ResultatRecherche(f.Nom, f.MatriculeFiscale, $"/Fournisseurs/Details/{f.Id}"), f => Egal(f.MatriculeFiscale));
                await Ajouter("Commandes fournisseur", "fa-file-pen", _db.CommandesFournisseur.AsNoTracking()
                        .Where(c => c.NumeroCommande.ToLower().Contains(m))
                        .OrderByDescending(c => c.Id).Select(c => new { c.Id, c.NumeroCommande }),
                    c => new ResultatRecherche(c.NumeroCommande, null, $"/Commande_Fournisseur/Details/{c.Id}"), c => Egal(c.NumeroCommande));
                await Ajouter("Bons de réception", "fa-dolly", _db.BonsReception.AsNoTracking()
                        .Where(b => b.NumeroInterne.ToLower().Contains(m))
                        .OrderByDescending(b => b.Id).Select(b => new { b.Id, b.NumeroInterne }),
                    b => new ResultatRecherche(b.NumeroInterne, null, $"/GoodsReceipt/Details/{b.Id}"), b => Egal(b.NumeroInterne));
            }

            // Un numéro, un code-barres ou une référence trouvé tel quel, et lui seul : on ouvre directement la fiche.
            var uniques = exacts.Distinct().ToList();
            if (uniques.Count == 1) return LocalRedirect(uniques[0]);
            return Page();
        }

        /// <summary>Liste légère des articles actifs pour la saisie rapide des lignes (référence, désignation, code-barres).</summary>
        public async Task<IActionResult> OnGetArticlesAsync()
            => new JsonResult(await _db.Articles.AsNoTracking().Where(a => a.EstActif).OrderBy(a => a.Reference)
                .Select(a => new ArticleRapide(a.ID, a.Reference, a.Libelle, a.CodeBarre, a.CodeBarreCarton, a.PiecesParCarton)).ToListAsync());
    }
}
