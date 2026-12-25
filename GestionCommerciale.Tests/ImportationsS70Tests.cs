using GestionCommerciale.Models;
using GestionCommerciale.Services;
using Microsoft.EntityFrameworkCore;
using static GestionCommerciale.Services.AchatService;

namespace GestionCommerciale.Tests;

/// <summary>S70 : coût de revient des importations (charges fixes et variables, clés de répartition, droits par NGP, clôture).</summary>
public sealed class ImportationsS70Tests : ArticleTestBase
{
    private readonly AchatService _achats;
    private readonly DossierImportService _dossiers;

    public ImportationsS70Tests()
    {
        _achats = new AchatService(Db, new StockService(Db), new NumerotationService(Db), new RetenueSourceService(Db));
        _dossiers = new DossierImportService(Db, new NumerotationService(Db));
    }

    /// <summary>Exemple calculé à la main : 3 articles en euros (cours 3,2), 4 charges, 2 codes NGP.</summary>
    private static DossierImport Exemple()
    {
        var d = new DossierImport { TauxChange = 3.2m };
        d.Lignes.Add(new LigneDossierImport { ArticleId = 1, Quantite = 10, PrixUnitaireDevise = 100m, PoidsKg = 500m, CodeNgp = "1111", TauxDroits = 20m });
        d.Lignes.Add(new LigneDossierImport { ArticleId = 2, Quantite = 5, PrixUnitaireDevise = 40m, PoidsKg = 1500m, CodeNgp = "1111", TauxDroits = 20m });
        d.Lignes.Add(new LigneDossierImport { ArticleId = 3, Quantite = 100, PrixUnitaireDevise = 1m, PoidsKg = 0m, CodeNgp = "2222", TauxDroits = 0m });
        d.Charges.Add(new ChargeDossierImport { Libelle = "Fret", Nature = NatureCharge.Fixe, Cle = CleRepartition.Valeur, Montant = 832m, EntreValeurDouane = true, Ordre = 0 });
        d.Charges.Add(new ChargeDossierImport { Libelle = "Transitaire", Nature = NatureCharge.Fixe, Cle = CleRepartition.Poids, Montant = 400m, Ordre = 1 });
        d.Charges.Add(new ChargeDossierImport { Libelle = "Assurance", Nature = NatureCharge.Variable, Cle = CleRepartition.Valeur, Montant = 0.5m, EntreValeurDouane = true, Ordre = 2 });
        d.Charges.Add(new ChargeDossierImport { Libelle = "Manutention", Nature = NatureCharge.Variable, Cle = CleRepartition.Poids, Montant = 0.1m, Ordre = 3 });
        return d;
    }

    [Fact]
    public void Le_cout_de_revient_suit_charges_fixes_variables_et_droits_par_NGP()
    {
        var d = Exemple();
        var r = CoutRevientImport.Calculer(d);
        Assert.True(r.Succes, r.Erreur);
        var (a, b, c) = (d.Lignes.ElementAt(0), d.Lignes.ElementAt(1), d.Lignes.ElementAt(2));

        // Valeurs en dinars.
        Assert.Equal(new[] { 3200m, 640m, 320m }, new[] { a.ValeurTnd, b.ValeurTnd, c.ValeurTnd });
        // Charges : fret 832 par valeur (640/128/64), transitaire 400 par poids (100/300/0),
        // assurance 0,5 % (16/3,2/1,6), manutention 0,1 DT/kg (50/150/0).
        Assert.Equal(new[] { 806m, 581.2m, 65.6m }, new[] { a.PartCharges, b.PartCharges, c.PartCharges });
        // Valeur en douane = valeur + fret + assurance.
        Assert.Equal(new[] { 3856m, 771.2m, 385.6m }, new[] { a.ValeurDouane, b.ValeurDouane, c.ValeurDouane });
        // Droits NGP 1111 à 20 % sur 4 627,2 = 925,44, répartis selon la valeur en douane ; NGP 2222 à 0 %.
        Assert.Equal(new[] { 771.2m, 154.24m, 0m }, new[] { a.Droits, b.Droits, c.Droits });
        Assert.Equal(new[] { 477.72m, 275.088m, 3.856m }, new[] { a.CoutRevientUnitaire, b.CoutRevientUnitaire, c.CoutRevientUnitaire });
        Assert.Equal(new[] { 1.4929m, 2.1491m, 1.205m }, new[] { a.Coefficient, b.Coefficient, c.Coefficient });

        Assert.Equal(4160m, r.TotalValeur);
        Assert.Equal(1452.8m, r.TotalCharges);
        Assert.Equal(925.44m, r.TotalDroits);
        Assert.Equal(6538.24m, r.TotalCoutRevient);
        Assert.Equal(1.5717m, r.Coefficient);
        Assert.Equal(832m, r.MontantParCharge[d.Charges.First()]);
    }

    [Fact]
    public void Une_repartition_tombe_toujours_juste_au_millime()
    {
        Assert.Equal(new[] { 3.334m, 3.333m, 3.333m }, CoutRevientImport.Repartir(10m, new[] { 1m, 1m, 1m }));
        Assert.Equal(new[] { 0m, 0m }, CoutRevientImport.Repartir(5m, new[] { 0m, 0m }));
        var parts = CoutRevientImport.Repartir(1234.567m, new[] { 7m, 13m, 0.5m, 100m });
        Assert.Equal(1234.567m, parts.Sum());
    }

    [Fact]
    public void Clés_volume_et_quantité_et_erreurs_expliquées()
    {
        var d = new DossierImport { TauxChange = 1m };
        d.Lignes.Add(new LigneDossierImport { Quantite = 1, PrixUnitaireDevise = 100m, VolumeM3 = 3m });
        d.Lignes.Add(new LigneDossierImport { Quantite = 3, PrixUnitaireDevise = 100m, VolumeM3 = 1m });
        d.Charges.Add(new ChargeDossierImport { Libelle = "Conteneur", Nature = NatureCharge.Fixe, Cle = CleRepartition.Volume, Montant = 100m });
        d.Charges.Add(new ChargeDossierImport { Libelle = "Étiquetage", Nature = NatureCharge.Variable, Cle = CleRepartition.Quantite, Montant = 2m, Ordre = 1 });
        Assert.True(CoutRevientImport.Calculer(d).Succes);
        Assert.Equal(new[] { 77m, 31m }, d.Lignes.Select(l => l.PartCharges));   // 75 + 2 ; 25 + 6

        d.Charges.Add(new ChargeDossierImport { Libelle = "Fret", Nature = NatureCharge.Fixe, Cle = CleRepartition.Poids, Montant = 50m, Ordre = 2 });
        var r = CoutRevientImport.Calculer(d);
        Assert.False(r.Succes);
        Assert.Contains("aucun article n'a de poids saisi", r.Erreur);

        Assert.False(CoutRevientImport.Calculer(new DossierImport()).Succes);
    }

    [Fact]
    public void Le_taux_propose_suit_la_provenance()
    {
        var ngp = new CodeNgp { Code = "8703", TauxDroits = 30m };
        ngp.Provenances.Add(new TauxNgpProvenance { Provenance = "Union européenne", TauxDroits = 0m });
        Assert.Equal(0m, CoutRevientImport.TauxPropose(ngp, " union EUROPÉENNE "));
        Assert.Equal(30m, CoutRevientImport.TauxPropose(ngp, "Chine"));
        Assert.Equal(30m, CoutRevientImport.TauxPropose(ngp, null));
        Assert.Equal(0m, CoutRevientImport.TauxPropose(null, "Chine"));
    }

    private async Task<(Fournisseur F, Article A, Article B)> DonneesAsync()
    {
        var f = new Fournisseur { Nom = "Fournisseur import", EstActif = true, DelaiPaiement = 30 };
        Db.Fournisseurs.Add(f);
        if (!await Db.ParametresSociete.AnyAsync())
            Db.ParametresSociete.Add(new ParametresSociete { RaisonSociale = "Test", MatriculeFiscale = "1234567/A/B/M/000", Adresse = "Tunis", TimbreFiscal = 1m });
        var a = new Article { Reference = "IMP-A", Libelle = "Marbre", TauxTVA = 19m, PrixAchatHT = 10m, EstActif = true };
        var b = new Article { Reference = "IMP-B", Libelle = "Carrelage", TauxTVA = 19m, PrixAchatHT = 5m, EstActif = true };
        Db.Articles.AddRange(a, b);
        await Db.SaveChangesAsync();
        return (f, a, b);
    }

    [Fact]
    public async Task Un_dossier_cloture_donne_son_cout_a_la_reception_de_la_commande()
    {
        var (f, a, b) = await DonneesAsync();
        var (commande, e1) = await _achats.CreerCommandeAsync(f.Id, null, null, new[] { new LigneCommandeSaisie(a.ID, 10, 10m), new LigneCommandeSaisie(b.ID, 20, 5m) });
        Assert.Null(e1);
        await _achats.ConfirmerCommandeAsync(commande!.Id);

        // Marbre 1 000 kg, carrelage 500 kg : fret de 300 réparti par poids (200 / 100) ; droits 10 % sur la valeur.
        var saisie = new DossierImport { Date = DateTime.Today, FournisseurId = f.Id, ModeChargement = "Conteneur 20 pieds" };
        saisie.Lignes.Add(new LigneDossierImport { ArticleId = a.ID, CommandeFournisseurId = commande.Id, Quantite = 10, PrixUnitaireDevise = 10m, PoidsKg = 1000m, CodeNgp = "6802", TauxDroits = 10m });
        saisie.Lignes.Add(new LigneDossierImport { ArticleId = b.ID, CommandeFournisseurId = commande.Id, Quantite = 20, PrixUnitaireDevise = 5m, PoidsKg = 500m, CodeNgp = "6907", TauxDroits = 10m });
        saisie.Charges.Add(new ChargeDossierImport { Libelle = "Fret", Nature = NatureCharge.Fixe, Cle = CleRepartition.Poids, Montant = 300m });
        var (ok, erreur, id) = await _dossiers.EnregistrerAsync(saisie);
        Assert.True(ok, erreur);
        Db.ChangeTracker.Clear();
        var dossier = await Db.DossiersImport.Include(d => d.Lignes).AsNoTracking().SingleAsync(d => d.Id == id);
        Assert.StartsWith("DI-", dossier.Numero);
        Assert.Equal(StatutDossierImport.Brouillon, dossier.Statut);
        var la = dossier.Lignes.Single(l => l.ArticleId == a.ID);
        Assert.Equal(31m, la.CoutRevientUnitaire);   // (100 + 200 + 10) / 10
        Assert.Equal(10.5m, dossier.Lignes.Single(l => l.ArticleId == b.ID).CoutRevientUnitaire);   // (100 + 100 + 10) / 20

        // Pas encore clôturé : la réception garde son propre calcul (prix + frais d'approche).
        Assert.Empty(await DossierImportService.CoutsPourCommandeAsync(Db, commande.Id));

        Assert.Equal((true, (string?)null), await _dossiers.CloturerAsync(id, majPrixAchat: true, "acheteur@test.tn"));
        Db.ChangeTracker.Clear();
        Assert.Equal(31m, (await Db.Articles.AsNoTracking().SingleAsync(x => x.ID == a.ID)).PrixAchatHT);
        Assert.False((await _dossiers.EnregistrerAsync(new DossierImport { Id = id, Date = DateTime.Today, Lignes = saisie.Lignes })).Succes);
        Assert.False((await _dossiers.SupprimerAsync(id)).Succes);

        var lc = await Db.LignesCommandeFournisseur.AsNoTracking().Where(l => l.CommandeFournisseurId == commande.Id).ToListAsync();
        var (bon, e2) = await _achats.CreerReceptionAsync(commande.Id, DateTime.Today, "BL-1", null, lc.Select(l => new LigneReceptionSaisie(l.Id, l.Quantite)).ToList(), "test");
        Assert.Null(e2);
        Assert.Equal((true, (string?)null), await _achats.ValiderReceptionAsync(bon!.Id, 50m));   // frais du bon ignorés : le dossier fait foi
        Db.ChangeTracker.Clear();
        var lignes = await Db.LignesBonReception.AsNoTracking().Where(l => l.BonReceptionId == bon.Id).ToListAsync();
        Assert.All(lignes, l => Assert.Equal(id, l.DossierImportId));
        Assert.Equal(31m, lignes.Single(l => l.ArticleId == a.ID).CoutRevientUnitaire);
        Assert.Equal(31m, (await Db.Articles.AsNoTracking().SingleAsync(x => x.ID == a.ID)).CMUP);   // stock vide avant : CMUP = coût du dossier

        var (rouvert, motif) = await _dossiers.RouvrirAsync(id);
        Assert.False(rouvert);
        Assert.Contains(bon.NumeroInterne, motif);
    }

    [Fact]
    public async Task Un_brouillon_se_modifie_se_rouvre_et_se_supprime()
    {
        var (f, a, _) = await DonneesAsync();
        var saisie = new DossierImport { Date = DateTime.Today, FournisseurId = f.Id };
        saisie.Lignes.Add(new LigneDossierImport { ArticleId = a.ID, Quantite = 2, PrixUnitaireDevise = 50m });
        var (ok, erreur, id) = await _dossiers.EnregistrerAsync(saisie);
        Assert.True(ok, erreur);

        Db.ChangeTracker.Clear();
        var modif = new DossierImport { Id = id, Date = DateTime.Today, DeviseId = null };
        modif.Lignes.Add(new LigneDossierImport { ArticleId = a.ID, Quantite = 4, PrixUnitaireDevise = 50m });
        modif.Charges.Add(new ChargeDossierImport { Libelle = "Transport", Nature = NatureCharge.Fixe, Cle = CleRepartition.Quantite, Montant = 20m });
        Assert.True((await _dossiers.EnregistrerAsync(modif)).Succes);
        Db.ChangeTracker.Clear();
        var d = await Db.DossiersImport.Include(x => x.Lignes).Include(x => x.Charges).AsNoTracking().SingleAsync(x => x.Id == id);
        Assert.Single(d.Lignes);
        Assert.Single(d.Charges);
        Assert.Equal(55m, d.Lignes.Single().CoutRevientUnitaire);

        Assert.True((await _dossiers.CloturerAsync(id, false, null)).Succes);
        Assert.Equal(10m, (await Db.Articles.AsNoTracking().SingleAsync(x => x.ID == a.ID)).PrixAchatHT);   // option non cochée
        Assert.True((await _dossiers.RouvrirAsync(id)).Succes);   // aucune réception ne l'a utilisé
        Assert.True((await _dossiers.SupprimerAsync(id)).Succes);
        Assert.False(await Db.DossiersImport.AnyAsync(x => x.Id == id));
        Assert.False(await Db.LignesDossierImport.AnyAsync(x => x.DossierImportId == id));

        var vide = await _dossiers.EnregistrerAsync(new DossierImport { Date = DateTime.Today });
        Assert.False(vide.Succes);
        var devise = new DossierImport { Date = DateTime.Today, DeviseId = 999 };
        devise.Lignes.Add(new LigneDossierImport { ArticleId = a.ID, Quantite = 1, PrixUnitaireDevise = 1m });
        Assert.Equal("Devise introuvable.", (await _dossiers.EnregistrerAsync(devise)).Erreur);
    }
}
