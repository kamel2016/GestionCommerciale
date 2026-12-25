using Microsoft.EntityFrameworkCore;
using GestionCommerciale.Models;
using System;

namespace GestionCommerciale.Data
{
    public class ApplicationDbContext : Microsoft.AspNetCore.Identity.EntityFrameworkCore.IdentityDbContext<Microsoft.AspNetCore.Identity.IdentityUser>,
        Microsoft.AspNetCore.DataProtection.EntityFrameworkCore.IDataProtectionKeyContext
    {
        /// <summary>S19 : clés qui protègent les cookies de connexion et les formulaires, gardées en base pour survivre à un redéploiement.</summary>
        public DbSet<Microsoft.AspNetCore.DataProtection.EntityFrameworkCore.DataProtectionKey> DataProtectionKeys { get; set; } = null!;

        public ApplicationDbContext(DbContextOptions<ApplicationDbContext> options)
            : base(options)
        {
        }

        public DbSet<BonReception> BonsReception { get; set; }
        public DbSet<LigneBonReception> LignesBonReception { get; set; }
        public DbSet<Article> Articles { get; set; }
        public DbSet<Category> Categories { get; set; }
        public DbSet<Client> Clients { get; set; }
        public DbSet<Fournisseur> Fournisseurs { get; set; }
        public DbSet<CommandeClient> CommandesClient { get; set; }
        public DbSet<LigneCommandeClient> LignesCommandeClient { get; set; }
        public DbSet<CommandeFournisseur> CommandesFournisseur { get; set; }
        public DbSet<ParametresSociete> ParametresSociete { get; set; }
        public DbSet<ArticleFournisseur> ArticleFournisseurs => Set<ArticleFournisseur>();
        public DbSet<MouvementStock> MouvementsStock => Set<MouvementStock>();
        public DbSet<LigneCommandeFournisseur> LignesCommandeFournisseur { get; set; }
        public DbSet<BonLivraison> BonsLivraison { get; set; }
        public DbSet<PreuveLivraison> PreuvesLivraison => Set<PreuveLivraison>();   // S45
        public DbSet<RetourClient> RetoursClients => Set<RetourClient>();           // S46
        public DbSet<LigneRetourClient> LignesRetourClient => Set<LigneRetourClient>();
        public DbSet<LigneBonLivraison> LignesBonLivraison { get; set; }

        public DbSet<Devis> Devis { get; set; }
         public DbSet<LigneDevis> LigneDevis { get; set; }
       public DbSet<Facture> Factures { get; set; }
        public DbSet<LigneFacture> LignesFacture { get; set; }
        public DbSet<FactureBonLivraison> FacturesBonsLivraison { get; set; }
        public DbSet<Avoir> Avoirs { get; set; }
        public DbSet<LigneAvoir> LignesAvoir { get; set; }
        public DbSet<SequenceDocument> SequencesDocument { get; set; }
        public DbSet<TauxTva> TauxTva { get; set; }
        public DbSet<Reglement> Reglements { get; set; }
        public DbSet<FactureAchat> FacturesAchat { get; set; }               // S36
        public DbSet<DossierImport> DossiersImport { get; set; }             // S70
        public DbSet<LigneDossierImport> LignesDossierImport { get; set; }
        public DbSet<ChargeDossierImport> ChargesDossierImport { get; set; }
        public DbSet<CodeNgp> CodesNgp { get; set; }
        public DbSet<TauxNgpProvenance> TauxNgpProvenances { get; set; }
        public DbSet<Depot> Depots { get; set; }                             // S37
        public DbSet<StockDepot> StocksDepot { get; set; }                   // S37
        public DbSet<TransfertStock> TransfertsStock { get; set; }           // S37
        public DbSet<Livreur> Livreurs { get; set; }                         // S38
        public DbSet<Tournee> Tournees { get; set; }                         // S38
        public DbSet<Commercial> Commerciaux { get; set; }                   // S39
        public DbSet<LigneBanque> LignesBanque { get; set; }                  // S62
        public DbSet<Visite> Visites { get; set; }                            // S63
        public DbSet<PaiementFournisseur> PaiementsFournisseur { get; set; } // S36
        public DbSet<JournalAction> Journal => Set<JournalAction>();
        public DbSet<GrilleTarifaire> GrillesTarifaires => Set<GrilleTarifaire>();
        public DbSet<PrixGrille> PrixGrilles => Set<PrixGrille>();
        public DbSet<PrixDegressif> PrixDegressifs => Set<PrixDegressif>();
        public DbSet<RemiseQuantite> RemisesQuantite => Set<RemiseQuantite>();     // S47
        public DbSet<Promotion> Promotions => Set<Promotion>();                     // S52
        public DbSet<PalierRistourne> PaliersRistourne => Set<PalierRistourne>();   // S53
        public DbSet<RistourneAccordee> RistournesAccordees => Set<RistourneAccordee>();
        public DbSet<ObjectifCommercial> ObjectifsCommerciaux => Set<ObjectifCommercial>();   // S54
        public DbSet<AbonnementAlerte> AbonnementsAlerte => Set<AbonnementAlerte>();         // S55

        // ============================================
        // LOT 1 — DEVISES ET TAUX DE CHANGE
        // ============================================
        public DbSet<Devise> Devises => Set<Devise>();
        public DbSet<TauxChange> TauxChanges => Set<TauxChange>();

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            base.OnModelCreating(modelBuilder);
            modelBuilder.ApplyConfigurationsFromAssembly(typeof(ApplicationDbContext).Assembly);

            modelBuilder.Entity<SequenceDocument>(e =>
            {
                e.ToTable("SequencesDocument");
                e.Property(x => x.TypeDocument).HasMaxLength(10).IsRequired();
                e.HasIndex(x => new { x.TypeDocument, x.Exercice }).IsUnique();
            });

            modelBuilder.Entity<Devis>(e =>
            {
                // Même numéro autorisé pour plusieurs versions, mais pas deux fois la même version
                e.HasIndex(x => new { x.Numero, x.Version }).IsUnique();

                e.HasOne(x => x.Client).WithMany()
                    .HasForeignKey(x => x.ClientId)
                    .OnDelete(DeleteBehavior.Restrict);

                e.HasOne(x => x.DevisParent).WithMany()
                    .HasForeignKey(x => x.DevisParentId)
                    .OnDelete(DeleteBehavior.Restrict);

                e.HasOne(x => x.CommandeClient).WithMany()
                    .HasForeignKey(x => x.CommandeClientId)
                    .OnDelete(DeleteBehavior.Restrict);

                e.HasMany(x => x.Lignes).WithOne(l => l.Devis)
                    .HasForeignKey(l => l.DevisId)
                    .OnDelete(DeleteBehavior.Cascade);
            });

            modelBuilder.Entity<LigneDevis>()
                .HasOne(l => l.Article).WithMany()
                .HasForeignKey(l => l.ArticleId)
                .OnDelete(DeleteBehavior.Restrict);

            // ── Category ─────────────────────────────────────
            modelBuilder.Entity<Category>(entity =>
            {
                entity.HasIndex(c => c.Code).IsUnique();

                // Hiérarchie : interdit la suppression en cascade d'une catégorie parente
                entity.HasOne(c => c.ParentCategory)
                      .WithMany(c => c.SubCategories)
                      .HasForeignKey(c => c.ParentCategoryId)
                      .OnDelete(DeleteBehavior.Restrict);
            });

            // ── S45 : preuve de livraison (une par bon) ──
            modelBuilder.Entity<PreuveLivraison>(entity =>
            {
                entity.HasIndex(e => e.BonLivraisonId).IsUnique();
                entity.HasOne(e => e.BonLivraison).WithMany().HasForeignKey(e => e.BonLivraisonId).OnDelete(DeleteBehavior.Cascade);
            });

            // ── S46 : retours clients ──
            modelBuilder.Entity<RetourClient>(entity =>
            {
                entity.HasIndex(e => e.Numero).IsUnique().HasFilter("\"Numero\" IS NOT NULL");
                entity.HasOne(e => e.Facture).WithMany().HasForeignKey(e => e.FactureId).OnDelete(DeleteBehavior.Restrict);
                entity.HasOne(e => e.Client).WithMany().HasForeignKey(e => e.ClientId).OnDelete(DeleteBehavior.Restrict);
                entity.HasOne(e => e.Avoir).WithMany().HasForeignKey(e => e.AvoirId).OnDelete(DeleteBehavior.Restrict);
            });
            modelBuilder.Entity<LigneRetourClient>(entity =>
            {
                entity.Property(e => e.ValeurHt).HasPrecision(18, 3);
                entity.HasOne(e => e.RetourClient).WithMany(r => r.Lignes).HasForeignKey(e => e.RetourClientId).OnDelete(DeleteBehavior.Cascade);
                entity.HasOne(e => e.LigneFacture).WithMany().HasForeignKey(e => e.LigneFactureId).OnDelete(DeleteBehavior.Restrict);
                entity.HasOne(e => e.Article).WithMany().HasForeignKey(e => e.ArticleId).OnDelete(DeleteBehavior.Restrict);
            });

            // ── Article ──────────────────────────────────────
            modelBuilder.Entity<Article>(entity =>
            {
                entity.HasKey(e => e.ID);
                entity.Property(e => e.Reference).IsRequired().HasMaxLength(50);
                entity.Property(e => e.Libelle).IsRequired().HasMaxLength(200);
                entity.Property(e => e.CodeBarre).HasMaxLength(50);
                // S44 : code du carton, unique lui aussi (le contrôle « pas déjà pris par la pièce d'un autre article » est fait par ArticleService).
                entity.HasIndex(e => e.CodeBarreCarton).IsUnique().HasFilter("\"CodeBarreCarton\" IS NOT NULL");
                entity.Property(e => e.PrixAchatHT).HasPrecision(18, 3);
                entity.Property(e => e.PrixVenteHT).HasPrecision(18, 3);
                entity.Property(e => e.PrixVenteTTC).HasPrecision(18, 3);
                entity.Property(e => e.TauxTVA).HasPrecision(5, 2);
                entity.Property(e => e.Poids).HasPrecision(10, 3);

                // Lot 1 — CMUP, prix d'achat en devise étrangère
                entity.Property(e => e.CMUP).HasPrecision(18, 3);
                entity.Property(e => e.PrixAchatDevise).HasPrecision(18, 3);

                entity.HasIndex(e => e.Reference).IsUnique();

                entity.HasOne(e => e.Category)
                      .WithMany(c => c.Articles)
                      .HasForeignKey(e => e.CategoryId)
                      .OnDelete(DeleteBehavior.SetNull);

                entity.HasOne(e => e.Fournisseur)
                      .WithMany(f => f.Articles)
                      .HasForeignKey(e => e.FournisseurId)
                      .OnDelete(DeleteBehavior.SetNull);

                // Lot 1 — devise d'achat (optionnelle, SetNull pour ne pas perdre l'historique)
                entity.HasOne(e => e.DeviseAchat)
                      .WithMany()
                      .HasForeignKey(e => e.DeviseAchatId)
                      .OnDelete(DeleteBehavior.SetNull);
            });

            modelBuilder.Entity<Facture>().HasIndex(f => f.Numero).IsUnique();

            // S10 : montants de facture au millime (decimal(18,3), comme tout le reste du modèle) ; un BL = une seule facture NON annulée
            // (index unique filtré ; 2 = StatutFacture.Annulee).
            modelBuilder.Entity<Facture>(entity =>
            {
                entity.Property(f => f.TotalHt).HasPrecision(18, 3);
                entity.Property(f => f.TotalTva).HasPrecision(18, 3);
                entity.Property(f => f.TotalTtc).HasPrecision(18, 3);
                entity.Property(f => f.TimbreFiscal).HasPrecision(18, 3);
                entity.Property(f => f.MontantFodec).HasPrecision(18, 3);
                entity.Property(f => f.NetAPayer).HasPrecision(18, 3);
                entity.Property(f => f.MontantRetenueSource).HasPrecision(18, 3);
                entity.HasIndex(f => f.BonLivraisonId).IsUnique().HasFilter("\"BonLivraisonId\" IS NOT NULL AND \"Statut\" <> 2");
            });
            // S10d : un BL a au plus UN lien actif (donc une seule facture non annulée), quelle que soit la façon de le facturer.
            modelBuilder.Entity<FactureBonLivraison>(entity =>
            {
                entity.HasOne(l => l.Facture).WithMany(f => f.BonsLivraison).HasForeignKey(l => l.FactureId).OnDelete(DeleteBehavior.Restrict);
                entity.HasOne(l => l.BonLivraison).WithMany().HasForeignKey(l => l.BonLivraisonId).OnDelete(DeleteBehavior.Restrict);
                entity.HasIndex(l => l.BonLivraisonId).IsUnique().HasFilter("\"Actif\" = true");
                entity.HasIndex(l => l.FactureId);
            });
            modelBuilder.Entity<LigneFacture>(entity =>
            {
                entity.Property(l => l.PrixUnitaireHt).HasPrecision(18, 3);
                entity.Property(l => l.TotalHt).HasPrecision(18, 3);
            });

            modelBuilder.Entity<SequenceDocument>().HasIndex(s => new { s.TypeDocument, s.Exercice }).IsUnique();

            modelBuilder.Entity<TauxTva>().HasData(
                new TauxTva { ID = 1, Libelle = "Exonéré (0 %)", Taux = 0, Actif = true },
                new TauxTva { ID = 2, Libelle = "TVA 7 %", Taux = 7, Actif = true },
                new TauxTva { ID = 3, Libelle = "TVA 13 %", Taux = 13, Actif = true },
                new TauxTva { ID = 4, Libelle = "TVA 19 %", Taux = 19, Actif = true }
            );

            // ── ArticleFournisseur ───────────────────────────
            modelBuilder.Entity<ArticleFournisseur>(entity =>
            {
                entity.HasIndex(af => new { af.ArticleId, af.FournisseurId }).IsUnique();

                entity.HasOne(af => af.Fournisseur)
                      .WithMany()
                      .HasForeignKey(af => af.FournisseurId)
                      .OnDelete(DeleteBehavior.Restrict);
            });

            modelBuilder.Entity<BonLivraison>()
                .HasIndex(b => b.Numero)
                .IsUnique();

            modelBuilder.Entity<LigneBonLivraison>()
                .Property(l => l.PrixUnitaire)
                .HasPrecision(18, 3);

            modelBuilder.Entity<BonLivraison>()
                .HasMany(b => b.Lignes)
                .WithOne(l => l.BonLivraison)
                .HasForeignKey(l => l.BonLivraisonId)
                .OnDelete(DeleteBehavior.Cascade);

            // S20 : une ligne de réception renvoie à la ligne de commande fournisseur reçue (jamais de suppression en cascade).
            modelBuilder.Entity<LigneBonReception>()
                .HasOne(l => l.LigneCommandeFournisseur)
                .WithMany()
                .HasForeignKey(l => l.LigneCommandeFournisseurId)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<LigneBonLivraison>()
                .HasOne(l => l.LigneCommandeClient)
                .WithMany()
                .HasForeignKey(l => l.LigneCommandeClientId)
                .OnDelete(DeleteBehavior.Restrict);

            // ── Client ───────────────────────────────────────
            modelBuilder.Entity<Client>(entity =>
            {
                entity.HasKey(e => e.Id);
                entity.Property(e => e.Nom).IsRequired().HasMaxLength(100);
                entity.Property(e => e.PlafondCredit).HasPrecision(18, 3);
                entity.Property(e => e.RemiseDefaut).HasPrecision(5, 2);
                // S34 : une grille utilisée par des clients ne peut pas être supprimée (on la désactive).
                entity.HasOne(e => e.GrilleTarifaire).WithMany(g => g.Clients).HasForeignKey(e => e.GrilleTarifaireId).OnDelete(DeleteBehavior.Restrict);
            });

            // ── S37 : dépôts ─────────────────────────────────
            modelBuilder.Entity<Depot>(e =>
            {
                e.ToTable("Depots");
                e.HasIndex(d => d.Code).IsUnique();
                e.HasData(new Depot { Id = 1, Code = "PRINC", Nom = "Dépôt principal", EstPrincipal = true, EstActif = true });
            });
            modelBuilder.Entity<StockDepot>(e =>
            {
                e.ToTable("StocksDepot");
                e.HasIndex(s => new { s.ArticleId, s.DepotId }).IsUnique();
                e.HasOne(s => s.Article).WithMany().HasForeignKey(s => s.ArticleId).OnDelete(DeleteBehavior.Cascade);
                e.HasOne(s => s.Depot).WithMany().HasForeignKey(s => s.DepotId).OnDelete(DeleteBehavior.Restrict);
            });
            modelBuilder.Entity<TransfertStock>(e =>
            {
                e.ToTable("TransfertsStock");
                e.HasIndex(t => t.Numero).IsUnique();
                e.HasOne(t => t.DepotSource).WithMany().HasForeignKey(t => t.DepotSourceId).OnDelete(DeleteBehavior.Restrict);
                e.HasOne(t => t.DepotDestination).WithMany().HasForeignKey(t => t.DepotDestinationId).OnDelete(DeleteBehavior.Restrict);
                e.HasMany(t => t.Lignes).WithOne().HasForeignKey(l => l.TransfertStockId).OnDelete(DeleteBehavior.Cascade);
            });
            modelBuilder.Entity<LigneTransfert>(e =>
            {
                e.ToTable("LignesTransfert");
                e.HasOne(l => l.Article).WithMany().HasForeignKey(l => l.ArticleId).OnDelete(DeleteBehavior.Restrict);
            });
            modelBuilder.Entity<MouvementStock>().HasOne<Depot>().WithMany().HasForeignKey(m => m.DepotId).OnDelete(DeleteBehavior.Restrict);

            // ── S38 : livraisons ─────────────────────────────
            modelBuilder.Entity<Livreur>().ToTable("Livreurs");
            modelBuilder.Entity<Tournee>(e =>
            {
                e.ToTable("Tournees");
                e.HasIndex(t => t.Numero).IsUnique();
                e.HasIndex(t => new { t.Date, t.Statut });
                e.HasOne(t => t.Livreur).WithMany().HasForeignKey(t => t.LivreurId).OnDelete(DeleteBehavior.Restrict);
                e.HasMany(t => t.Bons).WithOne(b => b.Tournee).HasForeignKey(b => b.TourneeId).OnDelete(DeleteBehavior.Restrict);
            });
            modelBuilder.Entity<BonLivraison>().Property(b => b.MontantEncaisse).HasPrecision(18, 3);

            // ── S39 : pilotage ───────────────────────────────
            modelBuilder.Entity<Commercial>(e =>
            {
                e.ToTable("Commerciaux");
                e.Property(c => c.TauxCommission).HasPrecision(5, 2);
            });
            modelBuilder.Entity<Client>().HasOne(c => c.Commercial).WithMany().HasForeignKey(c => c.CommercialId).OnDelete(DeleteBehavior.Restrict);
            modelBuilder.Entity<Facture>().HasOne(f => f.Commercial).WithMany().HasForeignKey(f => f.CommercialId).OnDelete(DeleteBehavior.Restrict);
            modelBuilder.Entity<Facture>().HasIndex(f => new { f.CommercialId, f.Date });
            modelBuilder.Entity<LigneFacture>().Property(l => l.CoutUnitaire).HasPrecision(18, 3);

            // ── S40 : terrain et portail ─────────────────────
            modelBuilder.Entity<Client>().HasIndex(c => c.UtilisateurPortailId).IsUnique();
            modelBuilder.Entity<CommandeClient>().HasIndex(c => new { c.Origine, c.Statut });
            modelBuilder.Entity<CommandeClient>().HasIndex(c => c.CleHorsLigne).IsUnique().HasFilter("\"CleHorsLigne\" IS NOT NULL");   // S49

            // ── S36 : achats ─────────────────────────────────
            modelBuilder.Entity<FactureAchat>(e =>
            {
                e.ToTable("FacturesAchat");
                e.HasIndex(f => f.Numero).IsUnique();
                e.HasIndex(f => new { f.FournisseurId, f.ReferenceFournisseur });
                e.HasIndex(f => new { f.Statut, f.DateEcheance });
                e.HasOne(f => f.Fournisseur).WithMany().HasForeignKey(f => f.FournisseurId).OnDelete(DeleteBehavior.Restrict);
            });
            modelBuilder.Entity<PaiementFournisseur>(e =>
            {
                e.ToTable("PaiementsFournisseur");
                e.HasOne(p => p.FactureAchat).WithMany(f => f.Paiements).HasForeignKey(p => p.FactureAchatId).OnDelete(DeleteBehavior.Restrict);
            });
            modelBuilder.Entity<BonReception>().HasOne(b => b.FactureAchat).WithMany(f => f.BonsReception)
                .HasForeignKey(b => b.FactureAchatId).OnDelete(DeleteBehavior.Restrict);

            // ── S70 : dossiers d'importation ─────────────────
            modelBuilder.Entity<DossierImport>(e =>
            {
                e.HasIndex(d => d.Numero).IsUnique();
                e.HasIndex(d => new { d.Statut, d.Date });
                e.HasOne(d => d.Fournisseur).WithMany().HasForeignKey(d => d.FournisseurId).OnDelete(DeleteBehavior.Restrict);
                e.HasOne(d => d.Devise).WithMany().HasForeignKey(d => d.DeviseId).OnDelete(DeleteBehavior.Restrict);
            });
            modelBuilder.Entity<LigneDossierImport>(e =>
            {
                e.HasOne(l => l.DossierImport).WithMany(d => d.Lignes).HasForeignKey(l => l.DossierImportId).OnDelete(DeleteBehavior.Cascade);
                e.HasOne(l => l.Article).WithMany().HasForeignKey(l => l.ArticleId).OnDelete(DeleteBehavior.Restrict);
                e.HasOne(l => l.CommandeFournisseur).WithMany().HasForeignKey(l => l.CommandeFournisseurId).OnDelete(DeleteBehavior.Restrict);
                e.HasIndex(l => new { l.CommandeFournisseurId, l.ArticleId });
            });
            modelBuilder.Entity<ChargeDossierImport>().HasOne(c => c.DossierImport).WithMany(d => d.Charges)
                .HasForeignKey(c => c.DossierImportId).OnDelete(DeleteBehavior.Cascade);
            modelBuilder.Entity<CodeNgp>().HasIndex(n => n.Code).IsUnique();
            modelBuilder.Entity<TauxNgpProvenance>(e =>
            {
                e.HasOne(t => t.CodeNgp).WithMany(n => n.Provenances).HasForeignKey(t => t.CodeNgpId).OnDelete(DeleteBehavior.Cascade);
                e.HasIndex(t => new { t.CodeNgpId, t.Provenance }).IsUnique();
            });
            modelBuilder.Entity<LigneBonReception>().HasIndex(l => l.DossierImportId);

            // ── S35 : portefeuille des effets ────────────────
            modelBuilder.Entity<Reglement>().HasIndex(r => new { r.Etat, r.DateEcheance });
            modelBuilder.Entity<Reglement>().HasIndex(r => r.NumeroRemise);

            // ── S34 : tarifs ─────────────────────────────────
            modelBuilder.Entity<GrilleTarifaire>(e =>
            {
                e.ToTable("GrillesTarifaires");
                e.HasIndex(g => g.Nom).IsUnique();
            });
            modelBuilder.Entity<PrixGrille>(e =>
            {
                e.ToTable("PrixGrilles");
                e.HasIndex(p => new { p.GrilleTarifaireId, p.ArticleId }).IsUnique();
                e.HasOne(p => p.GrilleTarifaire).WithMany(g => g.Prix).HasForeignKey(p => p.GrilleTarifaireId).OnDelete(DeleteBehavior.Cascade);
                e.HasOne(p => p.Article).WithMany().HasForeignKey(p => p.ArticleId).OnDelete(DeleteBehavior.Cascade);
            });
            modelBuilder.Entity<PrixDegressif>(e =>
            {
                e.ToTable("PrixDegressifs");
                e.HasIndex(p => new { p.ArticleId, p.QuantiteMin }).IsUnique();
                e.HasOne(p => p.Article).WithMany().HasForeignKey(p => p.ArticleId).OnDelete(DeleteBehavior.Cascade);
            });
            modelBuilder.Entity<RemiseQuantite>(e =>
            {
                e.ToTable("RemisesQuantite");
                e.HasIndex(r => new { r.CategoryId, r.Seuil, r.EnCartons }).IsUnique();
                e.HasOne(r => r.Category).WithMany().HasForeignKey(r => r.CategoryId).OnDelete(DeleteBehavior.Cascade);
            });
            modelBuilder.Entity<PalierRistourne>(e => e.HasIndex(p => p.Seuil).IsUnique());
            modelBuilder.Entity<ObjectifCommercial>(e =>
            {
                e.HasIndex(o => new { o.CommercialId, o.Annee, o.Mois }).IsUnique();
                e.HasOne(o => o.Commercial).WithMany().HasForeignKey(o => o.CommercialId).OnDelete(DeleteBehavior.Cascade);
            });
            modelBuilder.Entity<RistourneAccordee>(e =>
            {
                e.HasIndex(r => new { r.ClientId, r.Annee }).IsUnique();
                e.HasOne(r => r.Client).WithMany().HasForeignKey(r => r.ClientId).OnDelete(DeleteBehavior.Restrict);
            });
            modelBuilder.Entity<Promotion>(e =>
            {
                e.HasIndex(r => new { r.DateDebut, r.DateFin });
                e.HasOne(r => r.Article).WithMany().HasForeignKey(r => r.ArticleId).OnDelete(DeleteBehavior.Cascade);
                e.HasOne(r => r.Category).WithMany().HasForeignKey(r => r.CategoryId).OnDelete(DeleteBehavior.Cascade);
            });

            // ===== Client =====
            modelBuilder.Entity<Client>()
                .HasIndex(c => c.Code)
                .IsUnique();

            // ===== Commande client =====
            modelBuilder.Entity<CommandeClient>()
                .HasIndex(c => c.NumeroCommande)
                .IsUnique();

            // ===== Numéros uniques (plan a, lot 2) : sans index, un doublon n'est jamais refusé par la base =====
            modelBuilder.Entity<CommandeFournisseur>()
                .HasIndex(c => c.NumeroCommande)
                .IsUnique();

            modelBuilder.Entity<BonReception>()
                .HasIndex(b => b.NumeroInterne)
                .IsUnique();

            modelBuilder.Entity<CommandeClient>()
                .HasOne(c => c.Client)
                .WithMany(c => c.CommandesClient)
                .HasForeignKey(c => c.ClientId)
                .OnDelete(DeleteBehavior.Restrict);

            // ── Fournisseur ──────────────────────────────────
            modelBuilder.Entity<Fournisseur>(entity =>
            {
                entity.HasKey(e => e.Id);
                entity.Property(e => e.Nom).IsRequired().HasMaxLength(100);
                entity.Property(e => e.RemiseAccordee).HasPrecision(5, 2);
            });

            // ── CommandeClient ───────────────────────────────
            modelBuilder.Entity<CommandeClient>(entity =>
            {
                entity.Property(c => c.MontantHT).HasPrecision(18, 3);
                entity.Property(c => c.MontantTVA).HasPrecision(18, 3);
                entity.Property(c => c.MontantTTC).HasPrecision(18, 3);
            });

            // ── LigneCommandeClient ──────────────────────────
            modelBuilder.Entity<LigneCommandeClient>(entity =>
            {
                entity.HasKey(e => e.Id);
                entity.HasIndex(e => new { e.CommandeClientId, e.ArticleId }).IsUnique();
                entity.Property(e => e.PrixUnitaire).HasPrecision(18, 3);
                entity.Property(e => e.MontantLigne).HasPrecision(18, 3);

                entity.HasOne(e => e.CommandeClient)
                      .WithMany(c => c.LignesCommande)
                      .HasForeignKey(e => e.CommandeClientId)
                      .OnDelete(DeleteBehavior.Cascade);

                entity.HasOne(e => e.Article)
                      .WithMany()
                      .HasForeignKey(e => e.ArticleId)
                      .OnDelete(DeleteBehavior.Restrict);
            });

            // ── BonReception ─────────────────────────────────
            modelBuilder.Entity<BonReception>(entity =>
            {
                entity.HasOne(b => b.CommandeFournisseur)
                      .WithMany(c => c.BonsReception)
                      .HasForeignKey(b => b.CommandeFournisseurId)
                      .OnDelete(DeleteBehavior.Restrict);
            });

            // ── ParametresSociete ────────────────────────────
            modelBuilder.Entity<ParametresSociete>(entity =>
            {
                entity.HasKey(e => e.ID);
                entity.Property(e => e.TauxTVADefaut).HasPrecision(5, 2);
                entity.Property(e => e.TimbreFiscal).HasPrecision(18, 3);
            });

            // ============================================
            // LOT 1 — Devise
            // ============================================
            modelBuilder.Entity<Devise>(entity =>
            {
                entity.HasIndex(d => d.Code).IsUnique();
                entity.Property(d => d.Libelle).IsRequired().HasMaxLength(100);
                entity.Property(d => d.Symbole).HasMaxLength(5);

                // S'assure qu'au plus une devise est marquée principale.
                // (Filtré par EstDevisePrincipale = true.)
                entity.HasIndex(d => d.EstDevisePrincipale)
                      .IsUnique()
                      .HasFilter("\"EstDevisePrincipale\" = true");

                // Seed des 3 devises métier. TND est la devise principale.
                entity.HasData(
                    new Devise
                    {
                        Id = 1,
                        Code = "TND",
                        Libelle = "Dinar tunisien",
                        Symbole = "د.ت",
                        EstDevisePrincipale = true,
                        Actif = true,
                        DateCreation = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Unspecified)
                    },
                    new Devise
                    {
                        Id = 2,
                        Code = "EUR",
                        Libelle = "Euro",
                        Symbole = "€",
                        EstDevisePrincipale = false,
                        Actif = true,
                        DateCreation = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Unspecified)
                    },
                    new Devise
                    {
                        Id = 3,
                        Code = "USD",
                        Libelle = "Dollar américain",
                        Symbole = "$",
                        EstDevisePrincipale = false,
                        Actif = true,
                        DateCreation = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Unspecified)
                    }
                );
            });

            // ============================================
            // S13 — Avoirs : jamais de suppression en cascade (trace comptable)
            // ============================================
            modelBuilder.Entity<Avoir>(entity =>
            {
                entity.HasOne(a => a.Facture).WithMany(f => f.Avoirs).HasForeignKey(a => a.FactureId).OnDelete(DeleteBehavior.Restrict);
                entity.HasOne(a => a.Client).WithMany().HasForeignKey(a => a.ClientId).OnDelete(DeleteBehavior.Restrict);
                // Un numéro d'avoir est unique (les brouillons n'en ont pas).
                entity.HasIndex(a => a.Numero).IsUnique().HasFilter("\"Numero\" IS NOT NULL").HasDatabaseName("IX_Avoirs_Numero");
                entity.HasIndex(a => a.FactureId);
            });
            modelBuilder.Entity<LigneAvoir>(entity =>
            {
                entity.HasOne(l => l.Avoir).WithMany(a => a.Lignes).HasForeignKey(l => l.AvoirId).OnDelete(DeleteBehavior.Restrict);
                entity.HasOne(l => l.LigneFacture).WithMany().HasForeignKey(l => l.LigneFactureId).OnDelete(DeleteBehavior.Restrict);
                entity.HasOne(l => l.Article).WithMany().HasForeignKey(l => l.ArticleId).OnDelete(DeleteBehavior.Restrict);
                entity.HasIndex(l => l.LigneFactureId);
            });

            modelBuilder.Entity<Reglement>()
                .HasOne(r => r.Facture)
                .WithMany(f => f.Reglements)
                .HasForeignKey(r => r.FactureId)
                .OnDelete(DeleteBehavior.Restrict);

            // ============================================
            // LOT 1 — TauxChange
            // ============================================
            modelBuilder.Entity<TauxChange>(entity =>
            {
                entity.Property(t => t.Taux).HasPrecision(18, 6);
                entity.Property(t => t.Source).HasMaxLength(50);

                // Un seul taux par devise et par date.
                entity.HasIndex(t => new { t.DeviseId, t.Date }).IsUnique();

                entity.HasOne(t => t.Devise)
                      .WithMany(d => d.TauxChanges)
                      .HasForeignKey(t => t.DeviseId)
                      .OnDelete(DeleteBehavior.Cascade);
            });

            // ============================================
            // LOT 1 — MouvementStock : le champ Type est désormais un enum.
            // ============================================
            modelBuilder.Entity<MouvementStock>(entity =>
            {
                entity.Property(m => m.Type).HasConversion<int>();
                entity.Property(m => m.SourceType).HasMaxLength(50);
                entity.Property(m => m.CoutUnitaire).HasPrecision(18, 3);
                entity.HasIndex(m => new { m.ArticleId, m.Date });
            });

            // S63 : visites des commerciaux
            modelBuilder.Entity<Visite>(entity =>
            {
                entity.Property(v => v.Statut).HasConversion<int>();
                entity.Property(v => v.Resultat).HasConversion<int?>();
                entity.HasIndex(v => new { v.CommercialId, v.DatePrevue });
                entity.HasIndex(v => new { v.ClientId, v.Statut, v.DateVisite });
                entity.HasOne(v => v.Commercial).WithMany().HasForeignKey(v => v.CommercialId).OnDelete(DeleteBehavior.Restrict);
                entity.HasOne(v => v.Client).WithMany().HasForeignKey(v => v.ClientId).OnDelete(DeleteBehavior.Restrict);
            });

            // S62 : relevé bancaire importé ; l'empreinte empêche les doublons, chaque pièce n'est rapprochée qu'une fois.
            modelBuilder.Entity<LigneBanque>(entity =>
            {
                entity.Property(l => l.Statut).HasConversion<int>();
                entity.HasIndex(l => l.Empreinte).IsUnique();
                entity.HasIndex(l => new { l.Statut, l.Date });
                entity.HasIndex(l => l.ReglementId).IsUnique().HasFilter("\"ReglementId\" IS NOT NULL");
                entity.HasIndex(l => l.PaiementFournisseurId).IsUnique().HasFilter("\"PaiementFournisseurId\" IS NOT NULL");
                entity.HasIndex(l => l.NumeroRemise).IsUnique().HasFilter("\"NumeroRemise\" IS NOT NULL");
                entity.HasOne(l => l.Reglement).WithMany().HasForeignKey(l => l.ReglementId).OnDelete(DeleteBehavior.Restrict);
                entity.HasOne(l => l.PaiementFournisseur).WithMany().HasForeignKey(l => l.PaiementFournisseurId).OnDelete(DeleteBehavior.Restrict);
            });

            // ============================================
            // Décimaux sans précision explicite : SQL Server leur appliquait decimal(18,2) par défaut.
            // On fige ce comportement pour que PostgreSQL ne crée pas de « numeric » illimité, sauf deux champs passés à 3 décimales
            // (décision de l'utilisateur du 2026-12-21 : un montant et une quantité, comme leurs équivalents ailleurs).
            // ============================================
            modelBuilder.Entity<BonReception>().Property(b => b.TauxRetenueSource).HasPrecision(18, 2);
            modelBuilder.Entity<BonReception>().Property(b => b.MontantRetenueSource).HasPrecision(18, 3);
            modelBuilder.Entity<Facture>().Property(f => f.RemiseGlobalePourcent).HasPrecision(18, 2);
            modelBuilder.Entity<Fournisseur>().Property(f => f.TauxRetenueSource).HasPrecision(18, 2);
            modelBuilder.Entity<LigneFacture>().Property(l => l.Quantite).HasPrecision(18, 3);
            modelBuilder.Entity<LigneFacture>().Property(l => l.RemisePourcent).HasPrecision(18, 2);
            modelBuilder.Entity<LigneFacture>().Property(l => l.TauxTva).HasPrecision(18, 2);
            modelBuilder.Entity<ParametresSociete>().Property(p => p.TauxFodec).HasPrecision(18, 2);
            modelBuilder.Entity<ParametresSociete>().Property(p => p.TauxRetenueSource).HasPrecision(18, 2);
            modelBuilder.Entity<TauxTva>().Property(t => t.Taux).HasPrecision(18, 2);

            // ============================================
            // PostgreSQL (docs/ETUDE-POSTGRESQL.md, § 2.3 et 2.5). Rien ici ne s'applique aux tests SQLite.
            // ============================================
            if (Database.IsNpgsql())
            {
                // Texte insensible aux majuscules (comme SQL Server) : voir ConfigureConventions.
                modelBuilder.HasPostgresExtension("citext");
                // Tri français (docs/ETUDE-POSTGRESQL.md, § 2.8, test T10) : collation ICU créée par la migration elle-même, appliquée
                // à toutes les colonnes de texte (convention plus bas). Le tri ne dépend donc pas de la locale choisie à la création de la
                // base (souvent « C » chez les hébergeurs et dans Docker, où « École » se rangerait après « Zoé »).
                modelBuilder.HasCollation(NomCollationFrancaise, locale: "fr-TN", provider: "icu", deterministic: true);

                // Une heure de réception, pas une durée (Npgsql choisirait « interval »).
                modelBuilder.Entity<BonReception>().Property(b => b.HeureReception).HasColumnType("time");

                // Les données initiales imposent leurs identifiants (TauxTva 1 à 4, Devise 1 à 3) sans faire avancer le compteur
                // de PostgreSQL : les identifiants générés partent donc de 100, pour qu'un ajout ultérieur n'entre jamais en collision.
                modelBuilder.Entity<TauxTva>().Property(t => t.ID).HasIdentityOptions(startValue: 100);
                modelBuilder.Entity<Devise>().Property(d => d.Id).HasIdentityOptions(startValue: 100);
                modelBuilder.Entity<Depot>().Property(d => d.Id).HasIdentityOptions(startValue: 100);   // S37 : dépôt principal = 1
            }
            else
            {
                // Tests SQLite : SQLite ne génère pas de jeton de version. Valeur 0 à l'insertion, jamais modifiée : exactement le
                // comportement de l'ancien byte[] (toujours NULL sous SQLite). La concurrence est prouvée sur PostgreSQL (xmin).
                modelBuilder.Entity<Article>().Property(e => e.RowVersion).HasDefaultValue(0u);
                modelBuilder.Entity<Facture>().Property(e => e.RowVersion).HasDefaultValue(0u);
                modelBuilder.Entity<FactureAchat>().Property(e => e.RowVersion).HasDefaultValue(0u);
                modelBuilder.Entity<Avoir>().Property(e => e.RowVersion).HasDefaultValue(0u);
                modelBuilder.Entity<SequenceDocument>().Property(e => e.RowVersion).HasDefaultValue(0u);
                modelBuilder.Entity<MouvementStock>().Property(e => e.RowVersion).HasDefaultValue(0u);
                modelBuilder.Entity<StockDepot>().Property(e => e.RowVersion).HasDefaultValue(0u);
            }
        }

        /// <summary>
        /// S37 : deux sessions qui créent en même temps la ligne de stock d'un article dans un dépôt se heurtent à l'index unique
        /// (article, dépôt). C'est un conflit de concurrence comme un autre : il est rendu comme tel, pour que les pages affichent
        /// leur message habituel (« le stock a changé, recommencez ») au lieu d'une erreur technique.
        /// </summary>
        public override async Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
        {
            try
            {
                return await base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
            }
            catch (DbUpdateException ex) when (ex is not DbUpdateConcurrencyException
                && Helpers.ErreursSql.EstDoublon(ex, "IX_StocksDepot_ArticleId_DepotId", "StocksDepot.ArticleId"))
            {
                throw new DbUpdateConcurrencyException("Le stock de ce dépôt a été modifié en même temps par un autre utilisateur.", ex);
            }
        }

        /// <summary>
        /// PostgreSQL (docs/ETUDE-POSTGRESQL.md, § 2.5 et 2.6) :
        /// - tout le texte en « citext » : comparaisons, recherches (LIKE) et index uniques ignorent les majuscules, comme SQL Server ;
        ///   la longueur maximale reste contrôlée par l'application ([StringLength]) ;
        /// - les dates en « timestamp without time zone » : les DateTime.Now du code s'enregistrent tels quels, comme avec datetime2.
        /// Rien ici ne s'applique aux tests SQLite.
        /// </summary>
        /// <summary>Collation française (ICU, fr-TN) de toutes les colonnes de texte sous PostgreSQL.</summary>
        public const string NomCollationFrancaise = "francais";

        protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
        {
            base.ConfigureConventions(configurationBuilder);
            if (!Database.IsNpgsql()) return;

            configurationBuilder.Properties<string>().HaveColumnType("citext");
            configurationBuilder.Properties<string>().UseCollation(NomCollationFrancaise);
            configurationBuilder.Properties<DateTime>().HaveColumnType("timestamp without time zone");
            configurationBuilder.Properties<DateTime?>().HaveColumnType("timestamp without time zone");
        }
    }
}
