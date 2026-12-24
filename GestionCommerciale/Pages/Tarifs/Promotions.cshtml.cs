using GestionCommerciale.Data;
using GestionCommerciale.Models;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;

namespace GestionCommerciale.Pages.Tarifs
{
    /// <summary>S52 : promotions datées (article, catégorie ou tous les articles ; remise en % ou prix fixe).</summary>
    public class PromotionsModel : PageModel
    {
        private readonly ApplicationDbContext _db;
        private readonly Securite.Journal _journal;
        public PromotionsModel(ApplicationDbContext db, Securite.Journal journal) { _db = db; _journal = journal; }

        public sealed record LignePromotion(int Id, string Nom, DateTime Debut, DateTime Fin, string Cible, string Avantage, string Etat, bool PeutArreter);

        public List<LignePromotion> EnCours { get; private set; } = new();
        public List<LignePromotion> Passees { get; private set; } = new();
        public List<SelectListItem> Articles { get; private set; } = new();
        public List<SelectListItem> Categories { get; private set; } = new();
        public bool Actives { get; private set; }

        [BindProperty] public string? Nom { get; set; }
        [BindProperty] public DateTime? DateDebut { get; set; }
        [BindProperty] public DateTime? DateFin { get; set; }
        /// <summary>« tous », « article » ou « categorie ».</summary>
        [BindProperty] public string Cible { get; set; } = "article";
        [BindProperty] public int? ArticleId { get; set; }
        [BindProperty] public int? CategoryId { get; set; }
        /// <summary>« remise » ou « prix ».</summary>
        [BindProperty] public string Type { get; set; } = "remise";
        [BindProperty] public decimal? Valeur { get; set; }

        public async Task OnGetAsync()
        {
            DateDebut = DateTime.Today;
            DateFin = DateTime.Today.AddDays(13);
            await ChargerAsync();
        }

        public async Task<IActionResult> OnPostAsync()
        {
            var nom = Nom?.Trim();
            if (string.IsNullOrEmpty(nom)) ModelState.AddModelError(nameof(Nom), "Donnez un nom à la promotion.");
            else if (nom.Length > 100) ModelState.AddModelError(nameof(Nom), "100 caractères au plus.");
            if (DateDebut == null) ModelState.AddModelError(nameof(DateDebut), "Date de début obligatoire.");
            if (DateFin == null) ModelState.AddModelError(nameof(DateFin), "Date de fin obligatoire.");
            if (DateDebut != null && DateFin != null && DateFin.Value.Date < DateDebut.Value.Date)
                ModelState.AddModelError(nameof(DateFin), "La date de fin est avant la date de début.");
            if (DateFin != null && DateFin.Value.Date < DateTime.Today) ModelState.AddModelError(nameof(DateFin), "La date de fin est déjà passée.");

            Article? article = null;
            if (Cible == "article")
            {
                article = ArticleId == null ? null : await _db.Articles.AsNoTracking().FirstOrDefaultAsync(a => a.ID == ArticleId);
                if (article == null) ModelState.AddModelError(nameof(ArticleId), "Choisissez l'article.");
            }
            else if (Cible == "categorie")
            {
                if (CategoryId == null || !await _db.Categories.AnyAsync(c => c.Id == CategoryId)) ModelState.AddModelError(nameof(CategoryId), "Choisissez la catégorie.");
            }
            else Cible = "tous";

            if (Type == "prix")
            {
                if (Cible != "article") ModelState.AddModelError(nameof(Type), "Un prix fixe ne s'applique qu'à un article ; pour une catégorie, utilisez une remise en %.");
                else if (Valeur is not > 0) ModelState.AddModelError(nameof(Valeur), "Saisissez le prix promotionnel HT.");
                else if (article != null && Valeur >= article.PrixVenteHT) ModelState.AddModelError(nameof(Valeur), $"Le prix promotionnel doit être plus bas que le prix de vente ({Helpers.FormatMontants.Dinars(article.PrixVenteHT)} DT).");
            }
            else if (Valeur is not (> 0 and < 100)) ModelState.AddModelError(nameof(Valeur), "La remise doit être comprise entre 0 et 100 % (exclus).");

            if (!ModelState.IsValid) { await ChargerAsync(); return Page(); }

            var promo = new Promotion
            {
                Nom = nom!, DateDebut = DateDebut!.Value.Date, DateFin = DateFin!.Value.Date,
                ArticleId = Cible == "article" ? ArticleId : null, CategoryId = Cible == "categorie" ? CategoryId : null,
                RemisePourcent = Type == "prix" ? null : Math.Round(Valeur!.Value, 2),
                PrixHT = Type == "prix" ? Math.Round(Valeur!.Value, 3) : null
            };
            _db.Promotions.Add(promo);
            await _db.SaveChangesAsync();
            await _journal.NoterAsync("Tarifs", $"Promotion « {promo.Nom} » créée, du {promo.DateDebut:dd/MM/yyyy} au {promo.DateFin:dd/MM/yyyy}");
            TempData["Succes"] = $"Promotion « {promo.Nom} » enregistrée.";
            return RedirectToPage();
        }

        public async Task<IActionResult> OnPostArreterAsync(int id)
        {
            var p = await _db.Promotions.FirstOrDefaultAsync(x => x.Id == id);
            if (p != null && !p.EstArretee && p.DateFin.Date >= DateTime.Today)
            {
                p.EstArretee = true;
                await _db.SaveChangesAsync();
                await _journal.NoterAsync("Tarifs", $"Promotion « {p.Nom} » arrêtée");
                TempData["Succes"] = $"Promotion « {p.Nom} » arrêtée : les prix normaux s'appliquent de nouveau.";
            }
            return RedirectToPage();
        }

        private async Task ChargerAsync()
        {
            var jour = DateTime.Today;
            var fr = new System.Globalization.CultureInfo("fr-FR");
            Actives = (await _db.ParametresSociete.AsNoTracking().FirstOrDefaultAsync())?.PromotionsActives ?? true;
            var promos = await _db.Promotions.AsNoTracking().Include(x => x.Article).Include(x => x.Category)
                .OrderByDescending(x => x.DateFin).Take(300).ToListAsync();
            LignePromotion Ligne(Promotion x) => new(x.Id, x.Nom, x.DateDebut, x.DateFin,
                x.Article != null ? $"{x.Article.Reference} – {x.Article.Libelle}" : x.Category != null ? $"Catégorie {x.Category.Name}" : "Tous les articles",
                x.PrixHT is decimal ph ? $"{Helpers.FormatMontants.Dinars(ph)} DT HT" : $"−{x.RemisePourcent?.ToString("0.##", fr)} %",
                x.EstArretee ? "Arrêtée" : x.DateFin.Date < jour ? "Terminée" : x.DateDebut.Date > jour ? "À venir" : "En cours",
                !x.EstArretee && x.DateFin.Date >= jour);
            EnCours = promos.Where(x => !x.EstArretee && x.DateFin.Date >= jour).OrderBy(x => x.DateDebut).Select(Ligne).ToList();
            Passees = promos.Where(x => x.EstArretee || x.DateFin.Date < jour).Take(50).Select(Ligne).ToList();
            Categories = await _db.Categories.AsNoTracking().Where(c => c.IsActive).OrderBy(c => c.Name)
                .Select(c => new SelectListItem { Value = c.Id.ToString(), Text = c.Name }).ToListAsync();
            Articles = await _db.Articles.AsNoTracking().Where(a => a.EstActif).OrderBy(a => a.Reference)
                .Select(a => new SelectListItem { Value = a.ID.ToString(), Text = a.Reference + " – " + a.Libelle }).ToListAsync();
        }
    }
}
