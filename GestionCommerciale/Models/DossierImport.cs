using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace GestionCommerciale.Models
{
    // =====================================================================================================================
    // S70 : coût de revient des marchandises importées (dossier d'importation).
    // Une opération d'importation (un conteneur, des palettes, des cartons…) regroupe des articles et les charges payées pour
    // les faire arriver. Les charges sont réparties sur les articles selon une clé au choix (valeur, poids, volume, quantité),
    // les droits et taxes sont calculés par code NGP. On obtient le coût de revient HT de chaque article et son coefficient.
    // =====================================================================================================================

    /// <summary>Critère de répartition d'une charge entre les articles du dossier.</summary>
    public enum CleRepartition
    {
        [Display(Name = "Valeur")] Valeur = 0,
        [Display(Name = "Poids")] Poids = 1,
        [Display(Name = "Volume")] Volume = 2,
        [Display(Name = "Quantité")] Quantite = 3
    }

    /// <summary>Fixe : un montant pour toute l'opération, réparti. Variable : un taux appliqué à chaque article
    /// (% de la valeur, ou montant par kg, par m³ ou par unité selon la clé).</summary>
    public enum NatureCharge
    {
        [Display(Name = "Fixe")] Fixe = 0,
        [Display(Name = "Variable")] Variable = 1
    }

    public enum StatutDossierImport
    {
        [Display(Name = "Brouillon")] Brouillon = 0,
        [Display(Name = "Clôturé")] Cloture = 1
    }

    /// <summary>Code de la nomenclature douanière (NGP) et son taux de droits et taxes non récupérables.</summary>
    public class CodeNgp
    {
        public int Id { get; set; }

        [Required(ErrorMessage = "Le code NGP est obligatoire")]
        [StringLength(20)]
        [Display(Name = "Code NGP")]
        public string Code { get; set; } = string.Empty;

        [StringLength(200)]
        [Display(Name = "Désignation")]
        public string? Libelle { get; set; }

        /// <summary>Taux appliqué quand aucune provenance particulière ne correspond (en %).</summary>
        [Column(TypeName = "decimal(18,3)")]
        [Range(0, 1000)]
        [Display(Name = "Droits et taxes (%)")]
        public decimal TauxDroits { get; set; }

        [Display(Name = "Actif")]
        public bool Actif { get; set; } = true;

        public virtual ICollection<TauxNgpProvenance> Provenances { get; set; } = new List<TauxNgpProvenance>();
    }

    /// <summary>Taux d'un code NGP pour une provenance donnée (ex. « Union européenne » : 0 %).</summary>
    public class TauxNgpProvenance
    {
        public int Id { get; set; }
        public int CodeNgpId { get; set; }
        public virtual CodeNgp? CodeNgp { get; set; }

        [Required, StringLength(100)]
        [Display(Name = "Provenance")]
        public string Provenance { get; set; } = string.Empty;

        [Column(TypeName = "decimal(18,3)")]
        [Range(0, 1000)]
        [Display(Name = "Droits et taxes (%)")]
        public decimal TauxDroits { get; set; }
    }

    public class DossierImport
    {
        public int Id { get; set; }

        [Required, StringLength(50)]
        [Display(Name = "Numéro")]
        public string Numero { get; set; } = string.Empty;

        [Display(Name = "Date")]
        [DataType(DataType.Date)]
        public DateTime Date { get; set; } = DateTime.Today;

        [Display(Name = "Fournisseur")]
        public int? FournisseurId { get; set; }
        public virtual Fournisseur? Fournisseur { get; set; }

        [StringLength(100)]
        [Display(Name = "Provenance")]
        public string? Provenance { get; set; }

        [StringLength(50)]
        [Display(Name = "Mode de chargement")]
        public string? ModeChargement { get; set; }

        [StringLength(50)]
        [Display(Name = "N° de déclaration en douane")]
        public string? ReferenceDouane { get; set; }

        /// <summary>Devise des prix d'achat (null : dinar).</summary>
        [Display(Name = "Devise")]
        public int? DeviseId { get; set; }
        public virtual Devise? Devise { get; set; }

        /// <summary>Cours retenu pour l'opération : 1 unité de la devise = TauxChange dinars.</summary>
        [Column(TypeName = "decimal(18,6)")]
        [Display(Name = "Cours de la devise")]
        public decimal TauxChange { get; set; } = 1m;

        [StringLength(1000)]
        [Display(Name = "Commentaire")]
        public string? Commentaire { get; set; }

        public StatutDossierImport Statut { get; set; } = StatutDossierImport.Brouillon;
        public DateTime? DateCloture { get; set; }
        [StringLength(256)] public string? CloturePar { get; set; }

        public DateTime DateCreation { get; set; } = DateTime.Now;
        public DateTime? DateModification { get; set; }

        public virtual ICollection<LigneDossierImport> Lignes { get; set; } = new List<LigneDossierImport>();
        public virtual ICollection<ChargeDossierImport> Charges { get; set; } = new List<ChargeDossierImport>();
    }

    public class LigneDossierImport
    {
        public int Id { get; set; }
        public int DossierImportId { get; set; }
        public virtual DossierImport? DossierImport { get; set; }

        public int ArticleId { get; set; }
        public virtual Article? Article { get; set; }

        /// <summary>Commande fournisseur d'où vient la ligne : à la réception de cette commande, le coût du dossier clôturé est repris.</summary>
        public int? CommandeFournisseurId { get; set; }
        public virtual CommandeFournisseur? CommandeFournisseur { get; set; }

        public int Quantite { get; set; }

        /// <summary>Prix unitaire d'achat HT dans la devise du dossier.</summary>
        [Column(TypeName = "decimal(18,3)")] public decimal PrixUnitaireDevise { get; set; }

        /// <summary>Poids total de la ligne (kg) et volume total (m³), pour les clés « poids » et « volume ».</summary>
        [Column(TypeName = "decimal(18,3)")] public decimal PoidsKg { get; set; }
        [Column(TypeName = "decimal(18,3)")] public decimal VolumeM3 { get; set; }

        [StringLength(20)] public string? CodeNgp { get; set; }

        /// <summary>Taux de droits et taxes de la ligne (%), proposé d'après le code NGP et la provenance, modifiable.</summary>
        [Column(TypeName = "decimal(18,3)")] public decimal TauxDroits { get; set; }

        // ----- Résultats, recalculés à chaque enregistrement, figés à la clôture -----
        [Column(TypeName = "decimal(18,3)")] public decimal ValeurTnd { get; set; }
        [Column(TypeName = "decimal(18,3)")] public decimal PartCharges { get; set; }
        [Column(TypeName = "decimal(18,3)")] public decimal ValeurDouane { get; set; }
        [Column(TypeName = "decimal(18,3)")] public decimal Droits { get; set; }
        [Column(TypeName = "decimal(18,3)")] public decimal CoutRevientTotal { get; set; }
        [Column(TypeName = "decimal(18,3)")] public decimal CoutRevientUnitaire { get; set; }
        [Column(TypeName = "decimal(18,4)")] public decimal Coefficient { get; set; }
    }

    public class ChargeDossierImport
    {
        public int Id { get; set; }
        public int DossierImportId { get; set; }
        public virtual DossierImport? DossierImport { get; set; }

        [Required, StringLength(100)]
        [Display(Name = "Charge")]
        public string Libelle { get; set; } = string.Empty;

        public NatureCharge Nature { get; set; }
        public CleRepartition Cle { get; set; }

        /// <summary>Fixe : montant HT total en dinars. Variable : % de la valeur (clé valeur) ou dinars par kg, par m³, par unité.</summary>
        [Column(TypeName = "decimal(18,3)")] public decimal Montant { get; set; }

        /// <summary>La charge entre dans la valeur en douane, base des droits (ex. fret et assurance jusqu'à la frontière).</summary>
        public bool EntreValeurDouane { get; set; }

        public int Ordre { get; set; }
    }
}
