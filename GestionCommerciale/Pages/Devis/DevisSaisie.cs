using System.ComponentModel.DataAnnotations;
using GestionCommerciale.Data;
using GestionCommerciale.Models;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;

namespace GestionCommerciale.Pages.Devis
{
    /// <summary>Ce que le formulaire de devis envoie. La désignation et le taux de TVA viennent de l'article, jamais du navigateur.</summary>
    public class DevisSaisie
    {
        public bool EstProspect { get; set; }

        [Display(Name = "Client")]
        public int? ClientId { get; set; }

        [StringLength(150), Display(Name = "Nom du prospect")]
        public string? NomProspect { get; set; }
        [StringLength(30), Display(Name = "Téléphone")]
        public string? TelephoneProspect { get; set; }
        [StringLength(150), EmailAddress(ErrorMessage = "Adresse e-mail invalide."), Display(Name = "E-mail")]
        public string? EmailProspect { get; set; }
        [StringLength(300), Display(Name = "Adresse")]
        public string? AdresseProspect { get; set; }
        [StringLength(30), Display(Name = "Matricule fiscal")]
        public string? MatriculeFiscalProspect { get; set; }

        [DataType(DataType.Date), Display(Name = "Date du devis")]
        public DateTime DateDevis { get; set; } = DateTime.Today;
        [DataType(DataType.Date), Display(Name = "Valable jusqu'au")]
        public DateTime DateValidite { get; set; } = DateTime.Today.AddDays(30);

        [StringLength(1000), Display(Name = "Conditions (imprimées sur le devis)")]
        public string? Conditions { get; set; }
        [StringLength(1000), Display(Name = "Notes internes")]
        public string? Notes { get; set; }

        public List<LigneSaisie> Lignes { get; set; } = new();

        public class LigneSaisie
        {
            public int ArticleId { get; set; }
            public int Quantite { get; set; } = 1;
            public decimal PrixUnitaireHT { get; set; }
            public decimal TauxRemise { get; set; }
        }

        public static DevisSaisie Depuis(Models.Devis d) => new()
        {
            EstProspect = d.ClientId == null,
            ClientId = d.ClientId,
            NomProspect = d.NomProspect, TelephoneProspect = d.TelephoneProspect, EmailProspect = d.EmailProspect,
            AdresseProspect = d.AdresseProspect, MatriculeFiscalProspect = d.MatriculeFiscalProspect,
            DateDevis = d.DateDevis, DateValidite = d.DateValidite, Conditions = d.Conditions, Notes = d.Notes,
            Lignes = d.Lignes.OrderBy(l => l.Ordre).Select(l => new LigneSaisie
            { ArticleId = l.ArticleId, Quantite = l.Quantite, PrixUnitaireHT = l.PrixUnitaireHT, TauxRemise = l.TauxRemise }).ToList()
        };

        /// <summary>Contrôle la saisie et construit le devis (null si une erreur a été ajoutée à <paramref name="erreurs"/>).</summary>
        public async Task<Models.Devis?> ConstruireAsync(ApplicationDbContext db, ModelStateDictionary erreurs, bool estAdmin = true)
        {
            Lignes = Lignes.Where(l => l.ArticleId > 0).ToList();
            if (EstProspect)
            {
                ClientId = null;
                if (string.IsNullOrWhiteSpace(NomProspect))
                    erreurs.AddModelError("Saisie.NomProspect", "Saisissez le nom du prospect.");
            }
            else if (ClientId == null)
                erreurs.AddModelError("Saisie.ClientId", "Choisissez un client, ou cochez « Prospect ».");
            else if (!await db.Clients.AnyAsync(c => c.Id == ClientId && c.EstActif))
                erreurs.AddModelError("Saisie.ClientId", "Ce client est introuvable ou désactivé.");

            if (DateValidite.Date < DateDevis.Date)
                erreurs.AddModelError("Saisie.DateValidite", "La date de validité doit être postérieure à la date du devis.");
            if (Lignes.Count == 0)
                erreurs.AddModelError(string.Empty, "Ajoutez au moins un article.");
            if (Lignes.Any(l => l.Quantite <= 0))
                erreurs.AddModelError(string.Empty, "Chaque ligne doit avoir une quantité supérieure à 0.");
            if (Lignes.Any(l => l.PrixUnitaireHT < 0))
                erreurs.AddModelError(string.Empty, "Un prix unitaire ne peut pas être négatif.");
            if (Lignes.Any(l => l.TauxRemise < 0 || l.TauxRemise > 100))
                erreurs.AddModelError(string.Empty, "Une remise doit être comprise entre 0 et 100 %.");
            else if (!estAdmin)
            {
                // S34 : un vendeur ne dépasse pas la remise maximale, sauf pour appliquer la remise accordée au client.
                var p = await db.ParametresSociete.AsNoTracking().FirstOrDefaultAsync() ?? new Models.ParametresSociete();
                var remiseClient = ClientId == null || !p.RemiseClientAutomatique ? 0m
                    : await db.Clients.Where(c => c.Id == ClientId).Select(c => c.RemiseDefaut).FirstOrDefaultAsync();
                var trop = Lignes.Where(l => l.TauxRemise > remiseClient).Select(l => Services.TarifService.ControlerRemise(l.TauxRemise, false, p)).FirstOrDefault(m => m != null);
                if (trop != null) erreurs.AddModelError(string.Empty, trop);
            }
            if (Lignes.GroupBy(l => l.ArticleId).Any(g => g.Count() > 1))
                erreurs.AddModelError(string.Empty, Services.DevisService.MessageArticleEnDouble);

            var ids = Lignes.Select(l => l.ArticleId).Distinct().ToList();
            var articles = await db.Articles.AsNoTracking().Where(a => ids.Contains(a.ID) && a.EstActif).ToDictionaryAsync(a => a.ID);
            if (ids.Any(id => !articles.ContainsKey(id)))
                erreurs.AddModelError(string.Empty, "Un article choisi est introuvable ou désactivé.");

            if (!erreurs.IsValid) return null;

            return new Models.Devis
            {
                ClientId = ClientId,
                NomProspect = NomProspect?.Trim(), TelephoneProspect = TelephoneProspect?.Trim(), EmailProspect = EmailProspect?.Trim(),
                AdresseProspect = AdresseProspect?.Trim(), MatriculeFiscalProspect = MatriculeFiscalProspect?.Trim(),
                DateDevis = DateDevis.Date, DateValidite = DateValidite.Date,
                Conditions = string.IsNullOrWhiteSpace(Conditions) ? null : Conditions.Trim(),
                Notes = string.IsNullOrWhiteSpace(Notes) ? null : Notes.Trim(),
                Lignes = Lignes.Select(l => new LigneDevis
                {
                    ArticleId = l.ArticleId,
                    Designation = articles[l.ArticleId].Libelle,
                    Quantite = l.Quantite,
                    PrixUnitaireHT = l.PrixUnitaireHT,
                    TauxRemise = l.TauxRemise,
                    TauxTVA = articles[l.ArticleId].TauxTVA
                }).ToList()
            };
        }
    }

    /// <summary>Listes du formulaire (clients actifs, articles actifs avec prix et TVA).</summary>
    public class DevisListes
    {
        public SelectList Clients { get; init; } = default!;
        public List<ArticleOption> Articles { get; init; } = new();

        public record ArticleOption(int Id, string Reference, string Libelle, decimal Prix, decimal TauxTVA, int Stock);

        public static async Task<DevisListes> ChargerAsync(ApplicationDbContext db, int? clientSelectionne)
        {
            var clients = await db.Clients.AsNoTracking().Where(c => c.EstActif).OrderBy(c => c.Nom).Select(c => new { c.Id, c.Nom }).ToListAsync();
            var articles = await db.Articles.AsNoTracking().Where(a => a.EstActif).OrderBy(a => a.Libelle)
                .Select(a => new ArticleOption(a.ID, a.Reference, a.Libelle, a.PrixVenteHT, a.TauxTVA, a.Quantite)).ToListAsync();
            return new DevisListes { Clients = new SelectList(clients, "Id", "Nom", clientSelectionne), Articles = articles };
        }
    }
}
