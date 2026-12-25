# ROADMAP – GestionCommerciale

Rapport d'audit en lecture seule du 2026-11-15 (branche `claude-audit`), suivi du découpage en sessions de travail.
Effort : **S** = quelques heures, **M** = environ une session, **G** = plusieurs sessions.
Règle CLAUDE.md : une session = un module, une branche dédiée, un commit par étape, `dotnet build` puis `dotnet test` avant de rendre la main, jamais de `dotnet ef database update` sans montrer le script et obtenir l'accord.

## Décisions de l'utilisateur (2026-11-15)
1. **Stock client** : le stock baisse uniquement à la validation du BL. La commande client ne touche plus au stock.
2. **Pages/Supplier/** : à supprimer au profit de `Pages/Fournisseurs/`. La suppression se fait en S5, avec confirmation explicite à ce moment-là.
3. **Devis** : le module est commité tel quel et conservé.

Point encore ouvert : l'avis du comptable (FODEC, timbre fiscal, retenue à la source, numérotation, exercice) est nécessaire avant S10.

## Procédures (règles de travail sur les bases de données)
- **Jamais de `dotnet ef database update --connection ...` vers une base dont l'existence et le contenu n'ont pas été vérifiés avant** (règle du 2026-11-21). Si la base cible n'existe pas, `dotnet ef` la CRÉE vide et y applique toutes les migrations : on croit travailler sur une copie, on travaille sur une base vide. Incident du 2026-11-21 : une restauration avait échoué, la « copie » était une base vide ; la dev n'a pas été touchée. Vérifier d'abord (`SELECT COUNT(*)` sur une table connue, nombre de migrations).
- **Appliquer une migration** : sauvegarde `COPY_ONLY` vérifiée (`RESTORE VERIFYONLY`), requêtes de contrôle de la migration, application sur une COPIE restaurée (vérifier migrations, données, index), tests SQL Server (`GC_TESTS_SQLSERVER=1`, base LocalDB jetable supprimée ensuite), seulement ensuite la base cible, puis test du retour arrière (`Down`) sur la copie, jamais sur la cible.
- **Avant tout déploiement sur une base de production** : l'auditer pour des bons de livraison à client divergent, c'est-à-dire un BL dont le client n'est pas celui de sa commande (ou sans commande, ou sans client). Requête : `SELECT b.ID, b.Numero, b.ClientId AS ClientBL, c.ClientId AS ClientCommande FROM BonsLivraison b LEFT JOIN CommandesClient c ON c.Id = b.CommandeClientId WHERE b.ClientId IS NULL OR c.Id IS NULL OR b.ClientId <> c.ClientId`. Toute ligne doit être traitée (BL annulé et recréé depuis la commande) avant de facturer : la facturation les refuse désormais. Base de dev au 2026-11-21 : 1 BL, 0 écart.
- **Avant tout déploiement sur une base existante : rejouer la reprise des compteurs de numérotation** (`docs/reprise_compteurs_sequences_postgresql.sql`, testée sur PostgreSQL réel ; l'ancienne version SQL Server est archivée dans `docs/archives/tests-sqlserver/`). Pour chaque type de document numéroté par la table `SequencesDocument` (BL, FAC, DEV, CC au format `CC-AAAA-NNNNN`) et chaque exercice, elle fixe `DernierNumero` = max(valeur actuelle, plus grand numéro déjà émis) : elle ne diminue jamais un compteur, elle est idempotente, elle ne touche à aucun document, elle ignore les numéros de format inconnu. Procédure : sauvegarde vérifiée (`docs/exploitation/sauvegarde.md`), exécution (`psql -d <base> -f docs/reprise_compteurs_sequences_postgresql.sql`), relecture de la sortie (lignes créées ou relevées). **Pourquoi** (incident du 2026-11-21) : le BL-2026-00001 a été numéroté le 2026-11-05 par l'ancienne méthode (recherche du dernier numéro par préfixe), avant la création de la table de séquences (migration du 2026-11-08) ; aucun compteur `BL` n'a donc jamais été initialisé, et la création d'un BL produisait de nouveau `BL-2026-00001` : doublon. La base de dev n'a pas encore été corrigée (en attente de confirmation, après sauvegarde fraîche).

## Rapport d'audit

### État global
- Le build échoue (1 erreur) : `Pages/Clients/Create.cshtml:46`, `@using GestionCommerciale.Enums` manquant.
- `Client.Code` (et son index unique) et `Client.ModeFacturation` ne figurent dans aucune migration ni dans le snapshot.
- `InitialCreate` a été modifiée à la main. La migration `AjoutDevis` n'est pas commitée. 22 fichiers sont modifiés ou non suivis.
- Aucune authentification, aucun rôle, aucun journal d'actions.

### Par module
| Module | Réel (enregistre en base) | Factice ou incomplet | Bugs et règles manquantes |
|---|---|---|---|
| Clients | Create, Index (activer, supprimer) | Edit (5 clients en dur, faux succès), ClientDetails, Delete, Details | Pas d'unicité email/matricule, pas de format matricule tunisien, code postal à 5 chiffres, plafond de crédit et délai jamais contrôlés, code client non protégé contre la concurrence |
| Articles | Create, Edit, suppression via Index | Details (historique de stock inventé), Delete | Signe inversé des entrées de stock (`Articles/Edit.cshtml.cs:223`), CodeBarre non contrôlé, filtres faux, affichage en € |
| Fournisseurs | Create, Edit, Index | Details, Delete (copies de pages Client), dossier doublon `Supplier/` | Include de collections entières dans Index, `supplier-form.js` inexistant, matricule non validé |
| Commandes client | Create, Edit, suppression via Index | Page Delete | Double sortie de stock avec le BL, `TauxTVA` et `MontantLigne` jamais renseignés, remise globale jamais calculée, Edit calcule avec `PrixAchatHT` (`Edit.cshtml.cs:213`), Edit perd `QuantiteLivree`, plafond et délai ignorés, numéro sans verrou |
| Commandes fournisseur | Create, Edit, Delete | – | TVA codée à 20 %, montants forgeables, aucun statut « livrée », pas de reliquat |
| Bons de réception | Create (brouillon) | Details (données en dur) | Aucune validation donc aucune entrée de stock, prix pris sur l'article, injection de `RetenueSourceService` concret (`GoodsReceipt/Create.cshtml.cs:21`) qui peut faire planter la page |
| Bons de livraison | Create, Valider, Annuler (transactions, sorties de stock) | Pas d'édition ni de suppression de brouillon | Statut de la commande jamais mis à jour, prix forgeable, annulation avec le mauvais type de mouvement, pas de concurrence |
| Factures | Création depuis un BL, validation, annulation, règlements, PDF | Pas de facture directe, pas de facture mensuelle, pas d'avoirs, pas d'échéancier | Retenue à la source déduite plusieurs fois, numérotation fragile, pas de « 1 BL = 1 facture », FODEC et timbre systématiques, facture modifiable après validation |
| Stock | Mouvements via BL et Edit article | `StockService` jamais enregistré ni utilisé | Signes incohérents, aucune entrée à la réception, pas de protection de concurrence |

### Points transverses
- **Migrations** : migration manquante, précisions decimal (18,2) contre 3 décimales utilisées, double configuration de `TauxTVA`, index manquants (dont `Facture.BonLivraisonId`), cascade Règlement vers Facture dangereuse, pas de `Migrate()` au démarrage.
- **Validation** : peu de bornes, aucune règle tunisienne, entités complètes reçues du navigateur, quantités et prix non contrôlés côté serveur.
- **Erreurs** : pas de gestion globale, messages d'exception affichés tels quels, concurrence jamais gérée, presque aucun log.
- **Performance** : listes sans pagination (BL, commandes fournisseur), `Include` inutiles, `AsNoTracking` rare.
- **Sécurité** : aucune authentification ni rôle, paramètres fiscaux et PDF accessibles à tous, seed factice à chaque démarrage, Dockerfile inexploitable.
- **Nettoyage** : doublons (`Supplier/`, `Categorie`/`Category`), ViewModels et scripts orphelins, code commenté, encodage mixte, symbole € au lieu de DT (fait dans les vues et scripts : commit `cfed4f0`).
- **PDF** : en-tête en dur, paramètres société non lus, mentions légales incomplètes, PDF non figé.

### Tableau priorisé
**Bloquant**
| Module | Problème | Fichier | Effort |
|---|---|---|---|
| Build | Erreur de compilation | `Pages/Clients/Create.cshtml:46` | S |
| Migrations | `Client.Code`, `ModeFacturation`, index unique absents ; `InitialCreate` modifiée | `Migrations/`, `Models/Client.cs` | M |
| Clients | Edit, Delete, Details factices | `Pages/Clients/*` | M |
| Stock et commandes | Double sortie de stock (corrigée en S7, commit `88e62fb`) | `Commande_Client/Create:145`, `BonLivraisonService:55` | M |
| Stock | Signe inversé des entrées | `Articles/Edit.cshtml.cs:223` | S |
| Réception | Aucune validation de BR, pas d'entrée de stock, Details factice | `Pages/GoodsReceipt/*` | G |
| Réception | Service de retenue non injectable | `GoodsReceipt/Create:21` | S |
| Commandes client | Edit avec `PrixAchatHT`, TVA historique non copiée | `Commande_Client/Edit:213`, `Create:137` | M |
| Factures | Retenue à la source déduite plusieurs fois | `ReglementService:35,87-91`, `Facture.cs:46` | M |
| Factures | Numérotation fragile, pas de « 1 BL = 1 facture » | `FactureService`, `SequenceService` | M |
| Sécurité | Aucune authentification ni rôle | `Program.cs` | G |
| Fiscalité | FODEC, timbre, retenue, numérotation non validés | `FactureService` | M plus avis du comptable |

**Important**
| Module | Problème | Fichier | Effort |
|---|---|---|---|
| Fournisseurs | Doublon `Supplier/`, Details et Delete factices | `Pages/Supplier`, `Pages/Fournisseurs` | M |
| Articles | Details et Delete factices, filtres faux | `Pages/Articles/*` | M |
| Commandes | Statut jamais mis à jour, transitions libres | `BonLivraisonService:71`, `Commande_Client/Edit` | M |
| Commandes client | Plafond de crédit, délai de paiement, remise globale | `Commande_Client`, `Client.cs` | M |
| Commandes fournisseur | TVA en dur, montants forgeables, pas de reliquat | `Commande_Fournisseur/Create:64` | M |
| Factures | Facture directe, mensuelle, brouillon modifiable | `FactureService`, `Pages/Factures` | G |
| Factures | Immuabilité après validation, règlement sur brouillon | `FactureService`, `ReglementService` | S |
| Migrations | Précisions decimal, index, cascades | `ApplicationDbContext` | M |
| PDF | Paramètres société, mentions légales, TVA par taux | `FacturePdfService` | M |
| Stock | Convention de signe unique, `StockService` partout | `StockService`, BL, Articles | M |
| Erreurs et logs | Gestion globale, concurrence, transactions | `Services/`, `Pages/` | M |
| Validation | Règles tunisiennes, anti sur-binding, quantités | `Models/`, `Pages/` | M |

**Souhaitable**
| Module | Problème | Fichier | Effort |
|---|---|---|---|
| Règlements | Échéancier, relances, multi-factures, trop-perçu | `ReglementService` | G |
| Avoirs | Inexistants | – | G |
| Audit | Journal des actions sensibles | – | M |
| Import Excel | Articles, clients, fournisseurs | – | G |
| Reporting | Balance âgée, ventes, stock, TVA, retenues | – | G |
| Performance | Pagination BL et commandes fournisseur, projections | Pages Index | S à M |
| Nettoyage | Doublons, code mort, encodage (€ vers DT fait : `cfed4f0`) | divers | M |
| Exploitation | Dockerfile, secrets, configuration par environnement | `Dockerfile` | M |

---

## Sessions de travail

### S1 – Remise en état (réalisée ; découpage de l'historique abandonné)
- **Objectif** : un build vert et un dépôt propre.

**Réalisé** (preuve entre parenthèses, vérifiée le 2026-11-17)
- **Erreur de build corrigée** : `@using GestionCommerciale.Enums` est en ligne 3 de `Pages/Clients/Create.cshtml` (commit `5ed700a` « Build corrigé »).
- **Projet de tests créé avec un premier test** : `GestionCommerciale.Tests` et `ClientCodeTests.cs` (commit `3819ba1`). La solution compte au 2026-11-19 **375 tests réussis et 18 ignorés** (tests SQL Server, lancés seulement avec `GC_TESTS_SQLSERVER=1`), 0 échec (`dotnet test`) ; 89 au 2026-11-17.
- **SQL fautif retiré de `InitialCreate`** (5 lignes, avec votre accord) : commit `639c304`, fichier `Migrations/20261010173403_InitialCreate.cs`.
- **État de travail commité** : oui, mais en **un seul commit** (`5ed700a`, 22 fichiers, +3013 / −52).
- **`dotnet build` et `dotnet test` passent** : 0 erreur de compilation, 89 tests réussis (exécutés le 2026-11-17).
- **L'application démarre** : démarrage local vérifié le 2026-11-17, pages clients répondant 200. Aucune trace dans le dépôt.

**Reste à faire** : rien.

**Abandonné**
- **Découper l'état commité en étapes lisibles** (Devis, ModeFacturation, numérotation) : **abandonné (décision : historique conservé)**, décision du 2026-11-17. Tout reste dans le commit `5ed700a`, qui mélange les lots ; l'historique n'est pas réécrit.

- **Effort** : S à M.

### S2 – Migration Client et précisions decimal (partielle)
- **Objectif** : aligner la base sur le modèle.

**Réalisé** (preuve entre parenthèses, vérifiée le 2026-11-17)
- **Migration du code client et du mode de facturation** : `Migrations/20261115223951_AjoutCodeClientEtModeFacturation.cs` (+ `.Designer.cs` et snapshot), commit `639c304`. Elle ajoute `Clients.Code` (nvarchar(20)) et l'index unique `IX_Clients_Code`, remplit les codes **avant** l'index, et ajoute `Clients.ModeFacturation`.
- **Contenu supplémentaire de la même migration** : `LignesCommandeClient.TauxTVA`, la remise globale de `CommandesClient` (`TauxRemiseGlobale`, `MontantHTBrut`, `MontantRemiseGlobale`), `NumeroCommande` en nvarchar(20) avec index unique, `ClientId` non nul, `Commentaire` nullable.
- **Relation `CommandeClient`–`Client` corrigée** (`.WithMany(c => c.CommandesClient)` dans `Data/ApplicationDbContext.cs`), ce qui évite la colonne parasite `ClientId1` : commit `639c304`.
- **Script SQL montré avant application** : oui, le 2026-11-15, en session. Il n'est pas conservé dans le dépôt.
- **Garde-fou** : sauvegarde de la base de dev déclarée faite par vous avant application ; aucun `dotnet ef database update` sans votre accord explicite.
- **Appliquée à la base de dev** : le 2026-11-15 (`dotnet ef database update` terminé sans erreur, inscription dans `__EFMigrationsHistory`). L'application lit ensuite `Clients.Code` en base : la liste affiche `CLI-00001`.
- **Modèle et migrations alignés** : `dotnet ef migrations has-pending-model-changes` répond « No changes have been made to the model since the last migration » (2026-11-17).

**Reste à faire**
- **Précisions decimal : non faites, migration à part, à planifier** (aucune session n'est encore fixée). Dans le snapshot, ces colonnes sont toujours en `decimal(18,2)`, c'est-à-dire sans précision explicite :
  - `Facture` : `TotalHt`, `TotalTva`, `TotalTtc`, `TimbreFiscal`, `MontantFodec`, `NetAPayer`, `MontantRetenueSource` ;
  - `LigneFacture` : `PrixUnitaireHt`, `RemisePourcent`, `TauxTva` ;
  - `ParametresSociete` : `TauxFodec`, `TauxRetenueSource` ;
  - `BonReception` : `TauxRetenueSource` et `MontantRetenueSource`.
  Cette liste est à confirmer, propriété par propriété, avant d'écrire la migration. Les arrondis du code sont à 3 décimales alors que ces colonnes n'en gardent que 2.
- **État réel au 2026-11-19 [vérifié par requête en lecture seule sur la base de dev]** : les 9 colonnes d'en-tête (`MontantHT`, `MontantTVA`, `MontantTTC` de `CommandesClient`, `CommandesFournisseur`, `BonsReception`) sont en `decimal(18,3)`. Elles n'ont pas été modifiées à la main : la base de dev a été recréée depuis la chaîne de migrations (décision du 2026-11-19, voir `docs/DECISION-PRECISIONS.md`, section 7, document non suivi), qui les définit déjà en `(18,3)` ; **aucune migration n'est donc à écrire pour ces 9 colonnes**. Les autres colonnes de la liste ci-dessus restent en `decimal(18,2)` [vérifié : par exemple `Factures.TotalHt`, `LignesFacture.PrixUnitaireHt`, `ParametresSociete.TauxFodec`, `BonsReception.MontantRetenueSource`] : la migration correspondante reste à écrire, après relecture comptable de la précision cible.
- **Double configuration de `TauxTVA` : déplacée vers S4** (décision du 2026-11-17), car elle concerne les Articles. Faite en S4 (commit `01faca4`, aucune migration nécessaire).
- **Test à la main : « créer un client et vérifier son code `CLI-00001` »** : non prouvé dans l'historique. La génération du code est couverte par le test `ClientServiceTests.Les_codes_sont_generes_dans_l_ordre` (sous SQLite). Le client existant de la base de dev porte `CLI-00001` parce que la migration l'a rempli. La création d'un nouveau client sur la base de dev est à confirmer par vous.

- **Effort** : M.

### S3 – Clients (terminée le 2026-11-17, branche `s3-clients`, non fusionnée)
- **Objectif** : un CRUD client qui enregistre vraiment.
- **Résultat** : `dotnet build` 0 erreur (45 avertissements, aucun nouveau) ; `dotnet test` **89 tests réussis**, sous SQLite en mémoire. Branche à 11 commits de code après `claude-audit` (la mise à jour de cette feuille de route vient en plus), rien de poussé.
- **Décisions prises pendant la session** : matricule fiscal validé de façon souple (chiffres, lettres, `/`, 20 caractères maximum, sans contrôle de la clé) ; code postal à 4 chiffres ; unicité de l'email et du matricule contrôlée par l'application seulement, sans index en base ; nettoyage des champs par un `Trim()` complet avant validation ; mode de facturation verrouillé dès que le client a un document (commande, devis, bon de livraison ou facture) ; Edit redirige vers la liste avec le message vert ; suppression physique seulement sans aucun document.

**Réalisé, étape par étape**

| Étape | Contenu | Commit |
|---|---|---|
| 1 | Projet de tests `GestionCommerciale.Tests` (xUnit + SQLite en mémoire) | `3819ba1` |
| 2 | `ClientValidation` : matricule, code postal, remise, plafond, délai | `b284959` |
| 2 bis | Regex stricts (`[0-9]`, `\z`), tests chiffres arabes et retour à la ligne | `80938ec` |
| 3 | Création via `ClientService` : validation, unicité, code `CLI-00001` en un seul endroit, 3 essais maximum, seulement sur l'index `IX_Clients_Code` | `d2ba1c4` |
| 4 | Modification réelle (`EditModel`, `ModifierAsync`), code et date de création intouchables, verrou du mode de facturation | `9f1adc6` |
| 5 | Fiche client réelle (`ClientDetails`, `ObtenirFicheAsync`, 5 dernières commandes) | `076eb7b` |
| 5 bis | Edit redirige vers la liste avec « Client CLI-… modifié avec succès. » + tests de la page | `b6bf026` |
| 6 | Suppression sûre : page de confirmation, contrôle refait dans le service, filet de la clé étrangère | `0d4b76e` |
| 7 | Liste : liens Détails et Modifier, code affiché | `3ffd73a` |
| 8 | Suppression des pages et ViewModels factices (`Details.*`, 6 ViewModels, exclusions du `.csproj`) | `591dac5` |
| 8 bis | Suppression de `PaginationViewModel` (inutilisé) | `16c97f4` |
| 9 | Compte rendu final (aucun fichier modifié) | – |

La migration `AjoutCodeClientEtModeFacturation` (`639c304`, commitée avant S3) est appliquée à la base de dev.

**Ce qui reste du module Clients**
1. **Formulaire de création incomplet** : il n'a ni mobile, ni ville, ni code postal, ni retenue à la source, ni plafond de crédit, ni délai de paiement, ni remise. Ces champs ne se saisissent que dans l'Edit.
2. **Plafond de crédit et délai de paiement non appliqués** : enregistrés, validés et affichés, mais aucune règle ne les applique aux commandes. Prévu en **S7**.
3. **Encours et solde client** : absents, faute de règle de calcul validée.
4. **Liste non migrée vers le service** : l'activation et la désactivation (`ToggleStatus`) écrivent toujours directement dans la base. `Index.cshtml.cs` est resté en Windows-1252 et son champ `_logger` n'est plus utilisé.
5. **Symbole € dans les autres modules** (Articles, commandes, réceptions, fournisseurs) : remplacé par DT dans les vues et scripts (commit `cfed4f0`, 2026-11-19). Reste `Pages/Fournisseurs/Details.cshtml:35` (« Adresse € », texte fautif sans rapport avec un montant), à traiter en S5.

**Risques connus**
- Tout est testé sous SQLite. Les détections propres à SQL Server n'ont jamais été exécutées : doublon de code (erreurs 2601 et 2627 sur `IX_Clients_Code`) et refus de suppression par clé étrangère (erreur 547).
- Clients existants dont le code postal n'a pas 4 chiffres : refusés à la modification tant qu'ils ne sont pas corrigés (requête de contrôle : `SELECT Id, CodePostal FROM Clients WHERE CodePostal IS NOT NULL AND LEN(CodePostal) <> 4`).
- Matricule fiscal très souple : à resserrer avec l'avis du comptable.
- Le verrou du mode de facturation couvre 4 types de documents : un nouveau type de document devra être ajouté à `ADesDocumentsAsync`.
- Encodages mixtes dans le projet (UTF-8 avec BOM, sans BOM, Windows-1252) et avertissements de fins de ligne LF/CRLF de Git.

- **Effort réalisé** : M à G.
- **Test à la main** : créer un client sans email puis avec le même email en changeant la casse (refus) ; saisir le matricule `12-34` (refus) ; modifier un client, vérifier le bandeau vert et recharger ; essayer le code postal `75001` (refus) ; sur un client qui a un document, vérifier le mode de facturation grisé avec cadenas ; supprimer un client d'essai (message vert) et essayer d'en supprimer un qui a une commande (refus sur la page) ; ouvrir la fiche d'un client avec et sans commande.

### S4 – Articles
- **Objectif** : fiches article fiables et premier correctif de stock.
- **Fait** (preuves vérifiées le 2026-11-19 par `git log`, `dotnet test` et `dotnet ef migrations`) : signe des mouvements de stock corrigé (`8f69627`) ; suppression sûre d'un article et page Delete réelle (`1250db4`) ; création et modification réelles, unicité de la référence et du code-barres contrôlée par l'application (`112bcc4`, `980c33a`) ; index unique filtré sur `CodeBarre` (`f179c7a`) ; fiche Détails réelle (`103e7dc`) et suppression de son code mort (`2436c13`) ; liste des articles : catégories réelles, filtres rupture, stock bas et stock élevé distincts, tri stable, nombre de fournisseurs réel (`d167ef4`) ; double configuration de `TauxTVA` supprimée, `decimal(5,2)` conservé, aucune migration (`01faca4` ; `dotnet ef migrations has-pending-model-changes` : aucun changement) ; symbole € remplacé par DT dans 13 vues et 3 scripts (`cfed4f0`).
- **Reste à faire (S4)** :
  1. **Test manuel dans un navigateur**, jamais fait : Articles (liste, filtres, pagination, Create, Edit, Détails) et Détails d'un bon de réception (le script `goods-receipt-details.js` relit les montants affichés avec le suffixe « DT » : vérifier que le total ne s'affiche pas « NaN »).
  2. **Stock réservé, en commande et disponible** : affichés « N/A » sur la fiche article, décision métier en attente (définitions candidates : `docs/DECISION-PRECISIONS.md`, section 8, document non suivi).
  3. **Erreurs de la fenêtre « Nouveau mouvement de stock »** : affichées en haut de la page Edit et non dans la fenêtre (voir « Limite connue » ci-dessous).
  4. **`catch (DbUpdateConcurrencyException)` de `Articles/Edit.OnPostAddStockMovementAsync`** : aucun test (voir S6).
  5. **Tests de suppression avec clés étrangères désactivées** : le repli sur la violation de clé étrangère de SQL Server n'est pas testé (voir « Limite de test (étape 5) »).
- **Effort** : M.
- **Test à la main** : ajouter une entrée de stock manuelle, la quantité augmente ; un retour fournisseur ou un ajustement négatif la diminue ; la fiche affiche le vrai historique.
- **Limite connue (étape 2, mouvements manuels)** : les erreurs de saisie de la fenêtre « Nouveau mouvement de stock » (motif manquant, stock insuffisant, quantité nulle…) ne sont pas affichées dans la fenêtre elle-même : elles passent par le message d'erreur en haut de la page Edit, après rechargement. À améliorer plus tard (affichage dans la fenêtre).
- **Suppression sûre d'un article (étape 5)** : un article n'est supprimable que s'il n'apparaît dans aucune des 8 tables qui le référencent (`MouvementsStock`, `LignesBonLivraison`, `LignesFacture`, `LignesBonReception`, `LignesCommandeFournisseur`, `LignesCommandeClient`, `LigneDevis`, `ArticleFournisseurs`) **et** si son stock est à 0 (message : « Stock non nul (N unités) : ajustez le stock à 0 ou désactivez l'article »). Le contrôle est dans `ArticleService.SupprimerAsync`, refait à la suppression ; Index, Edit et la page Delete passent par lui.
- **Limite de test (étape 5)** : les tests de suppression tournent sur SQLite avec les clés étrangères désactivées (`Foreign Keys=False`) pour créer une ligne qui référence l'article sans fabriquer tout le document parent. Le contrôle applicatif est donc validé, mais le repli sur une violation de clé étrangère de SQL Server (ligne créée entre le contrôle et la suppression) n'est pas testé.
- **Dette (étape 5)** : `ArticleService` réutilise `ClientService.EstViolationCleEtrangere` ; à déplacer dans un helper commun (par ex. `Helpers/`) lors d'une session qui touche aussi le module Clients.
- **Création et modification réelles via `ArticleService` (étape 3)** : `CreerAsync` et `ModifierAsync` portent les règles N1 à N8 (nettoyage des textes, unicité de la référence et du code-barres insensible à la casse, TVA 0 à 100 avec 2 décimales, stocks, catégorie facultative mais existante, valeurs imposées à la création, courses doublon/catégorie sans exception). Les pages Create et Edit passent par le service ; Create reçoit les prix d'achat HT, de vente HT et TTC (décision D) ; le TTC est libre, jamais calculé ni vérifié (décision C, règle FODEC non validée).
- **Limites de l'étape 3** : (1) tests sur SQLite ; la détection SQL Server d'un doublon simultané (erreurs 2601/2627 avec le nom d'index) et d'une clé étrangère (547) n'est pas exercée ; seules les requêtes d'unicité et de catégorie ont été vérifiées sur la base SQL Server de dev (refus uniquement, aucune écriture). (2) Rien n'a été vérifié dans un navigateur (affichage des erreurs par champ, champs de prix de Create). (3) Corrigé après l'étape 3 : le libellé « Catégorie » du formulaire de création n'a plus la classe `required` (commit `dd7dfe9`), et la fiche Edit affiche maintenant les erreurs du code-barres, de la marque, du modèle, de la couleur et de la taille (emplacements `asp-validation-for` rétablis) ; rendu toujours non vérifié dans un navigateur. (4) [Levé] L'index unique filtré sur le code-barres a été créé (étape 4, `f179c7a`) et appliqué à la base de dev (voir « Migration `UniciteCodeBarre` » ci-dessous).
- **BLOQUANT avant toute base neuve ou tout déploiement : la chaîne de migrations ne reconstruisait pas la base (constaté à l'étape 4)** : 2 migrations appliquées sur la base de dev (`20261109184448_AjoutParametres`, `20261111082521_AjoutDevis1`) n'avaient jamais été commitées et étaient absentes du dépôt (`Migrate()` sur base vide échouait à `AjoutParametres1`). Retrouvées dans la corbeille Windows et réintégrées sans modification (commit `3ddb9d5`) : `Migrate()` sur base vide réussit désormais avec les 19 migrations. **Écart levé le 2026-11-19 (base de dev)** : la base de dev a été recréée depuis la chaîne de migrations ; les 9 colonnes de montants (`BonsReception`, `CommandesClient`, `CommandesFournisseur` : `MontantHT`, `MontantTVA`, `MontantTTC`) y sont en `decimal(18,3)` [vérifié par requête, 9 sur 9], comme dans la chaîne et le snapshot (voir S2). **La production n'a pas été examinée** : sa chaîne et son schéma sont inconnus et doivent être vérifiés avant toute application.
- **Prérequis écrits de l'étape 4 (index unique filtré sur `CodeBarre`)** : (1) rejouer sur CHAQUE base cible, avant l'application, les 4 requêtes de contrôle (doublons après nettoyage, chaînes vides ou blanches, espaces au début ou à la fin, tabulation / saut de ligne / retour chariot / espace insécable) ; (2) une sauvegarde de la base cible est un prérequis, vérifiée avant toute application ; (3) la production n'a pas été examinée ; (4) la migration ne s'applique sur aucune base sans accord explicite après affichage du script.
- **RÈGLE : toute écriture de code-barres passe par `ArticleService`** (`CreerAsync` / `ModifierAsync`). L'index unique filtré (`WHERE [CodeBarre] IS NOT NULL`) accepte plusieurs NULL mais **refuse deux chaînes vides** (constaté sur SQL Server, test S6f) : seul le service convertit une valeur vide ou blanche en NULL et traduit un doublon en erreur sur le champ. Aucune écriture directe dans `Articles.CodeBarre` (SQL, autre service, script). **L'import Excel (S15) doit s'y conformer** (voir S15).
- **Migration `UniciteCodeBarre` générée (étape 4) et APPLIQUÉE à la base de dev** : `20261118231853_UniciteCodeBarre` remplace l'index non unique `IX_Articles_CodeBarre` par un index unique filtré (`WHERE [CodeBarre] IS NOT NULL`) ; elle ne touche à aucune précision decimal (vérifié : le script ne contient ni `decimal` ni `ALTER COLUMN`). `Down` rétablit l'index non unique. **État constaté le 2026-11-19 sur la base de dev (requêtes en lecture seule)** : `dbo.__EFMigrationsHistory` contient 20 lignes et la dernière est `20261118231853_UniciteCodeBarre` ; `IX_Articles_CodeBarre` a `is_unique = 1` et le filtre `([CodeBarre] IS NOT NULL)` ; `dotnet ef migrations list` n'affiche aucune migration en attente. Appliquée sur la base de dev recréée, après sauvegarde `COPY_ONLY` et rejeu des 4 requêtes de contrôle (vides) : voir `docs/DECISION-PRECISIONS.md`, section 7.2 (document non suivi). Sur toute autre base cible, les prérequis ci-dessus restent à rejouer (sauvegarde, 4 requêtes de contrôle, accord explicite) ; la production n'existe pas à ce jour. La détection d'un doublon de code-barres simultané (2601 sur `IX_Articles_CodeBarre`) est écrite et testée sur SQLite et sur SQL Server 13.0.4001 (base jetable).
- **Tests sur un vrai SQL Server (étape 4)** : base jetable LocalDB créée par `Migrate()` et supprimée à la fin (garde-fous : LocalDB obligatoire, nom de base `GestionCommerciale_Test_*`), exécutés seulement avec `GC_TESTS_SQLSERVER=1` (sinon « ignorés »). Numéros réels relevés sur SQL Server 13.0.4001 : doublon de référence = **2601** (message contenant `IX_Articles_Reference`, aussi pour une casse différente) ; violation de clé primaire = **2627** (`PK_Articles`, non confondue avec un doublon de référence) ; clé étrangère = **547** (`FK_Articles_Categories_CategoryId`). Valable pour cette version seulement.

### S5 – Fournisseurs
- **Objectif** : un seul module fournisseur.
- **À faire** : supprimer `Pages/Supplier/` (décision 2, confirmation explicite au moment de la session) en reportant la requête allégée de son Index ; Details et Delete réels ; unicité du nom, de l'email et du matricule ; liste unique de gouvernorats ; script JS manquant ; pagination bornée. [vérifié : `Pages/Supplier/` existe encore à côté de `Pages/Fournisseurs/` ; le reste est déduit de l'audit du 2026-11-15, non revérifié dans le code]
- **Effort** : M.
- **Test à la main** : créer, modifier, supprimer un fournisseur ; refuser la suppression d'un fournisseur ayant des articles.

### S6 – Stock (historique des mouvements)
- **Objectif** : une seule règle pour tous les mouvements.
- **Fait (branche `s6-stock`, version « socle » réduite, vérifié le 2026-11-19 par `git log`, `dotnet test` et un test sur SQL Server LocalDB)** :
  1. **Convention unique** (`f7a8fef`) : quantité d'un mouvement **toujours positive**, sens porté par le type (`TypeMouvementStockExtensions.Sens()`, défini une seule fois). Types ajoutés : `AjustementPositif`, `AjustementNegatif`, `EntreeAnnulationLivraison`. L'enum est stocké en entier : **aucune migration** (`has-pending-model-changes` : aucun changement). L'ancien `AjustementInventaire` (valeur 2) est conservé pour lire d'anciennes lignes mais refusé pour tout nouveau mouvement.
  2. **Point d'entrée unique** (`f7a8fef`) : `StockService.AppliquerMouvement` crée tous les mouvements ; il refuse toute quantité <= 0, tout type sans sens et tout stock négatif, et renseigne `QuantiteAvant`, `QuantiteApres`, `Reference`, `SourceType`, `SourceId`. `MouvementStock.QuantiteSignee` (calculée, non enregistrée) sert aux trois écrans qui lisaient le signe : fiche article (`Articles/Details`), historique de `Articles/Edit` et `Stock/Mouvements`.
  3. **Annulation d'un BL** (`9c7f4a9`) : mouvements inverses de type `EntreeAnnulationLivraison` (le mouvement d'origine n'est jamais supprimé), idempotente (statut et garde-fou sur l'existence d'un mouvement d'annulation), refusée s'il existe une facture non annulée liée au BL. `BonLivraisonService` passe maintenant par `StockService`.
  4. **Concurrence** (`9c7f4a9`) : on garde le jeton `Article.RowVersion` existant (colonne `timestamp` confirmée sur la base de dev) ; `BonsLivraison/Details.cshtml.cs` attrape `DbUpdateConcurrencyException` (message clair, rien d'enregistré). Prouvé sur un vrai SQL Server : deux validations simultanées, la seconde échoue, stock 10 - 8 = 2, jamais négatif (`SqlServerStockConcurrenceTests`, avec `GC_TESTS_SQLSERVER=1`).
- **Reste à faire (S6)** :
  1. **Statut `Facture` du BL jamais posé** [vérifié] : `FactureService` ne passe jamais le BL au statut `Facture` (il ne fait que renseigner `Facture.BonLivraisonId`), donc le test `bl.Statut == Facture` de `BonLivraisonService.AnnulerAsync` ne se déclenche jamais ; le refus repose sur la facture liée non annulée. À traiter en **S10** (facturation).
  2. **Commandes client** [vérifié] : ~~`Commande_Client/Create.cshtml.cs:145` et `Edit.cshtml.cs:174` et `:224` modifiaient `Article.Quantite` sans aucun mouvement (double sortie avec le BL)~~ : **corrigé en S7** (commit `88e62fb`, voir S7).
  3. **Entrée de stock à la réception fournisseur** [déduit de l'audit : aucune page de validation de BR dans `Pages/GoodsReceipt/`] : S8.
  4. **Page d'historique réelle par article** [déduit, non revérifié].
  5. **`CoutUnitaire` non renseigné** [vérifié] : `Article.CMUP` n'est calculé nulle part, il n'y a donc pas de source fiable.
  6. **Données existantes** [vérifié sur la base de dev] : un seul mouvement (`SortieLivraison`, +10, `QuantiteAvant` = 0), conforme à la convention ; non modifié. Sur toute autre base, contrôler avant déploiement qu'aucune quantité de `MouvementsStock` n'est négative ou nulle.
  7. **Tests** : sous SQLite, qui ne reproduit pas le rowversion, la course de la page est simulée ; le `catch` de `Articles/Edit.OnPostAddStockMovementAsync` n'a toujours aucun test dédié (le mécanisme rowversion, lui, est prouvé par le test SQL Server) ; les écrans (formulaire de mouvement, historique) ne sont vérifiés que par lecture du texte des vues, pas dans un navigateur ; test SQL Server fait sur une seule version de LocalDB.
  8. **Dette** [vérifié] : `Services/Interface/IBonLivraisonService.cs` ne correspond plus au service (la classe `BonLivraisonService` ne l'implémente pas et ses signatures diffèrent).
- **Contrat de `StockService` (historique)** : enregistré dans `Program.cs` depuis S4 étape 2. Les mentions de S4 étape 2 (quantité signée, `NotSupportedException` pour `AjustementInventaire`) sont remplacées par la convention de S6 ci-dessus : quantité positive, sens par le type, saisie manuelle `EnregistrerMouvementManuelAsync` avec motif obligatoire pour les deux ajustements. `BonLivraisonService` utilise maintenant `StockService` (plus de modification directe de `Article.Quantite`, plus d'annulation en `EntreeReception`, `QuantiteAvant` renseignée).
- **Limite de test (S4 étape 2, reprise)** : voir le point 7 de « Reste à faire (S6) ».
- **Effort** : M.
- **Test à la main** : valider puis annuler un BL, le stock revient et l'historique montre deux mouvements cohérents.

### S7 – Commandes client
- **Objectif** : commandes justes, sans toucher au stock (décision 1).
- **Fait (version « stock » réduite, branche `s6-stock`, vérifié le 2026-11-19 par `dotnet test` : 438 réussis, 20 ignorés SQL Server, 0 échec)** : commit `88e62fb`.
  1. **La commande ne touche plus au stock** [vérifié] : plus aucune écriture sur `Article.Quantite` hors `StockService` (recherche sur tout le code). Supprimées : `Create.cshtml.cs:145`, `Edit.cshtml.cs:174` et `:224`. Créer, modifier, supprimer ou passer une commande au statut Annulée laisse le stock inchangé (tests). **Le risque de double sortie (commande puis BL) est levé.**
  2. **Règle A (survente), en lecture seule** [vérifié] : Create et Edit refusent une ligne dont la quantité dépasse le **stock physique actuel**, sans aucune réservation (le message le dit). Dans Edit, la vérification ne s'applique que si les lignes changent. Les libellés « Stock disponible » et les alertes JavaScript des pages de commande disent « Stock physique actuel ».
  3. **Commande déjà liée à un BL** [vérifié] : Edit refuse de modifier ses lignes (message clair, lien `LigneBonLivraison` -> ligne de commande et `QuantiteLivree` conservés) ; l'en-tête reste modifiable, et si les lignes ne changent pas, elles et les montants ne sont pas touchés. Contrôle sur l'existence de n'importe quel BL lié, quel que soit son statut.
  4. **Parcours testé** : commande -> BL validé -> annulation du BL donne le stock 10 -> 10 -> 6 -> 10, avec les mouvements `SortieLivraison` puis `EntreeAnnulationLivraison` (SQLite uniquement).
- **Décision métier ouverte (règle C)** : « stock disponible = stock - réservé » (réservé = lignes de commande confirmées non livrées). Non implémentée : elle dépend des statuts à compter et de la fiabilité de `QuantiteLivree` (voir `docs/DECISION-PRECISIONS.md`, section 8, document non suivi). Tant qu'elle n'est pas décidée, deux commandes peuvent chacune demander tout le stock ; le BL reste la protection finale (`ValiderAsync` refuse un stock insuffisant, le `RowVersion` protège la concurrence).
- **BLOQUANT avant pilote (non corrigé, consigné le 2026-11-19)** [vérifié dans le code] :
  1. **Edit : suppression et recréation des lignes** quand elles changent : `QuantiteLivree` et le lien `LigneBonLivraison.LigneCommandeClientId` seraient perdus. Ce risque est évité seulement pour les commandes qui ont un BL (modification des lignes refusée, point 3 ci-dessus) ; la correction de fond (mettre à jour les lignes existantes au lieu de les recréer) reste à faire.
  2. ~~Edit : calcul du HT avec `PrixAchatHT`~~ : **corrigé en S7bis** (commit `f17d71f`, voir ci-dessous).
  3. ~~Create : `TauxTVA` et `MontantLigne` jamais renseignés~~ : **corrigé en S7bis** (commit `f17d71f`).
- **S7bis : montants de commande (HT / TVA / TTC) corrects et centralisés** (branche `s7bis-montants`, vérifié le 2026-11-19 par `dotnet test` : 482 réussis, 21 ignorés dont les tests SQL Server, 0 échec) :
  1. **Fait** [vérifié] (`f17d71f`) : Create et Edit copient `PrixVenteHT` (`PrixUnitaire`) et `TauxTVA` de l'article sur chaque ligne, puis appellent `commande.RecalculerTotaux()` (`Helpers/CalculTotaux`, qui existait mais n'était appelé nulle part et n'avait aucun test). Règle : `MontantLigne` = `Quantité x PrixUnitaire` arrondi au millime ; TVA **par taux** sur la somme nette des lignes de ce taux, arrondie au millime ; remise globale en % répartie au prorata, le dernier taux reçoit le reste ; **AwayFromZero** partout ; pas de timbre sur une commande. Aucune migration (colonnes déjà en `decimal(18,3)`). Le prix posté par le navigateur est ignoré. **Prix et TVA figés** : modifier l'article ensuite ne change pas une commande ; dans l'Edit, un article déjà présent garde son prix et son taux d'origine, seul un article nouveau prend le prix actuel. L'Edit n'utilise plus `PrixAchatHT`.
  2. **Tests** [vérifié] : `CalculTotauxTests` (32 cas calculés à la main, dont des cas où `ToEven` et `AwayFromZero` divergent), `CommandeMontantsTests` (stockage relu = `CalculTotaux`, aucune valeur à 0, prix figé), `CommandeBlFactureTests` (parcours commande -> BL -> facture à chiffres fixes).
  3. **Affichage JavaScript** (Create et Edit) aligné [vérifié par lecture du texte, **non exécuté** : pas de moteur JavaScript disponible] : calcul en millimes entiers, TVA par taux, 3 décimales. Exact jusqu'à environ 900 millions de DT par taux ; le serveur recalcule tout. Placeholders « 0,000 DT ».
  4. **Points ouverts, décisions métier** : (a) **arrondi : HT par ligne au millime et TVA par taux sur la base nette, à confirmer avec le comptable** (règle fiscale, non validée) ; (b) **remise** : % global uniquement, il n'existe aucun champ de saisie de la remise dans les pages de commande [déduit], pas de remise par ligne (le modèle de ligne de commande n'en a pas : migration) ; (c) **quantités entières** : la **vente au kilo ou au mètre** (quantités décimales) est une décision métier ouverte, elle exigerait une migration sur les lignes de commande et de BL (`LigneFacture.Quantite` est déjà décimale, incohérence).
  5. **BLOQUANT avant pilote (non corrigés, prouvés ou lus le 2026-11-19), à traiter en S9 et S10** :
     - **Résolus en S10** (commits `14e8337` et `0cea48b`) : facture au prix et à la TVA actuels de l'article ; arrondi `ToEven` en facture ; colonnes `Facture` en `decimal(18,2)` (corrigé dans le code et par la migration `S10Facturation`, appliquée à la base de dev le 2026-11-21) ; prix du BL forgeable. Voir S10.
     - **Devis vers commande** : `DevisService.TransformerEnCommandeAsync` ne copie pas `TauxTVA` (reste à 0 sur les lignes) et perd la remise par ligne du devis (prix net reporté) [vérifié par lecture du code, non testé].
     - **Formatage `"C"` dépendant de la culture** du serveur dans `Commande_Client/Details` et `Index` (le symbole monétaire affiché n'est pas garanti « DT ») [vérifié par lecture].
     - Le total de ligne de `Commande_Client/Details` est recalculé à l'affichage (`Quantite x PrixUnitaire`) au lieu de lire `MontantLigne` [vérifié par lecture] ; équivalent tant que les lignes sont créées par Create et Edit.
- **Données de test de la base de dev à purger (non corrigées)** [vérifié par requêtes en lecture seule le 2026-11-19] : 3 commandes (`CC-202610-0002`, `CC-202610-0003`, `CC-202611-0001`, ids 2, 3, 4), 4 lignes, sans aucun mouvement de stock associé. Ces commandes ont **probablement** fait sortir du stock sans mouvement (jusqu'à 24 unités au total ; [déduit] du code ancien, non prouvable par les données, qui n'ont pas de stock initial) ; la commande 3 a en plus un BL validé (sortie de 10 unités déjà comptée une fois). La commande d'identifiant 1 (`CC-202610-0001`) **n'existe plus** : sa suppression n'avait jamais restitué le stock. La commande 2 est au statut **Livrée** sans BL ni quantité livrée (statut posé à la main). Les stocks des articles concernés (2, 3, 4) ne sont donc pas fiables : purger ou recalculer ces données de test avant tout pilote. **Montants (S7bis, requêtes en lecture seule le 2026-11-19)** : les 4 lignes de commande ont `TauxTVA` = 0 et `MontantLigne` = 0 (100 %) ; comme **tous les prix de tous les articles valent 0** dans cette base, aucun total de commande n'est faux (0 = 0) et il n'y a aucune donnée monétaire réelle ; la facture 1 (Validée) a un HT de 0 et un TTC de 1,00 (le seul timbre). Ces commandes et cette facture sont des données de test à purger, non corrigées.
- **Reste à faire (S7 complet)** [déduit de l'audit, non revérifié dans le code, sauf mention] : champ de saisie de la remise globale (le calcul la gère déjà) ; transitions de statut contrôlées (l'Edit accepte n'importe quel statut [vérifié]) ; plafond de crédit et délai de paiement pour les clients en compte ; numérotation sûre (sans verrou) ; vraie page Delete (`Commande_Client/Delete`, factice) ; suppression d'une commande liée à un BL (non gérée explicitement, retombe sur l'erreur générique) ; test manuel dans un navigateur des pages Create et Edit (non fait).
- **Effort** : M.
- **Test à la main** : créer une commande, le stock ne bouge pas ; demander plus que le stock physique actuel est refusé avec un message clair ; modifier les lignes d'une commande qui a un BL est refusé ; modifier une commande partiellement livrée sans perdre la livraison (non couvert) ; dépasser le plafond de crédit est signalé (non implémenté).

### S8 – Commandes fournisseur et bons de réception
- **Objectif** : la marchandise reçue entre en stock.
- **À faire** : TVA par ligne issue de l'article ; prix recalculés côté serveur ; reliquat par ligne ; validation et annulation du BR avec entrée de stock ; statut de la commande mis à jour ; Details réel ; corriger l'injection de `IRetenueSourceService` ; numérotation sûre. [vérifié : `GoodsReceipt/Create.cshtml.cs:21` injecte `RetenueSourceService` concret alors que seule l'interface est enregistrée (`Program.cs:28`), et `Pages/GoodsReceipt/` n'a aucune page de validation de BR ; le reste est déduit de l'audit, non revérifié dans le code]
- **Effort** : G.
- **Test à la main** : créer puis valider un BR, la quantité de l'article augmente ; recevoir plus que le reliquat est refusé.

### S9 – Bons de livraison
- **Objectif** : BL complets et cohérents avec la commande.
- **Déjà traité en S10b (2026-11-21)** : création du BL côté serveur (client de la commande, statuts autorisés, cumul), sélection des commandes éligibles et bouton de la fiche commande alignés sur la règle du serveur. Reste de S9 ci-dessous.
- **À faire** : statut de la commande après livraison (partielle ou totale) ; édition et suppression d'un brouillon ; prix et TVA figés sur la ligne du BL ; contrôle du client et de la commande au POST ; gestion d'erreurs et de concurrence sur Valider et Annuler. [vérifié : la mise à jour du statut de la commande est en commentaire, `BonLivraisonService.cs:76-78` ; le reste est déduit de l'audit, non revérifié dans le code]
- **Effort** : M.
- **Test à la main** : deux livraisons partielles d'une commande, puis annulation de l'une.

### S10 – Facturation (après avis du comptable)
- **Objectif** : factures conformes.
- **À noter (S6)** [vérifié] : `FactureService` ne passe jamais le BL au statut `StatutBonLivraison.Facture` ; il renseigne seulement `Facture.BonLivraisonId`. Ce statut n'est toujours pas posé en S10 : la règle « BL déjà facturé » (facturation et annulation du BL) repose sur l'existence d'une facture non annulée liée au BL, protégée par un index unique filtré.
- **Prérequis** : réponses du comptable sur FODEC, timbre, retenue à la source, numérotation et exercice. Aucune règle fiscale supposée.
- **Fait (branche `s10-facturation`, vérifié le 2026-11-21 par `dotnet test` : 514 réussis, 24 ignorés dont les tests SQL Server, 0 échec ; tests SQL Server exécutés avec `GC_TESTS_SQLSERVER=1` sur une base LocalDB jetable supprimée ensuite)** : commits `14e8337` (CalculTotaux étendu) et `0cea48b` (facturation, migration), plus le test de parcours complet (commit suivant).
  1. **Lignes de facture depuis le BL** [vérifié par test] : article et quantité du BL ; **prix, TVA** de la **ligne de commande liée** (figés), jamais de l'article du jour ; remise globale de la commande reprise. Le prix de la ligne de BL est désormais dérivé côté serveur de la ligne de commande liée (le prix posté par le navigateur est ignoré) et chaque ligne de BL doit être liée à une ligne de commande.
  2. **Un seul mode d'arrondi** [vérifié] : `CalculTotaux` (millime, `AwayFromZero`) pour la commande et la facture ; fin de l'arrondi `ToEven` en facture. Extension par surcharge : les résultats de commande sont identiques avant et après (test sur 14 jeux).
  3. **FODEC, TVA, timbre** [vérifié par test] : ordre remise globale, puis FODEC sur le HT net des **seules lignes marquées** (`Article.Fodec` copié sur la ligne de facture) ; aucun article n'étant marqué dans la base de dev, le FODEC vaut 0 (fin du 1 % appliqué à tout) ; TVA par taux ; la base de TVA inclut ou non le FODEC selon le paramètre société `BaseTvaInclutFodec`, **défaut : exclu (comportement antérieur)** ; timbre de `ParametresSociete`, **un par facture** (donc un par BL facturé).
  4. **Contrôles** [vérifié] : BL validé obligatoire (brouillon et annulé refusés), non déjà facturé, non vide, toutes lignes liées ; **une facture non annulée par BL** (index unique filtré `IX_Factures_BonLivraisonId`, course prouvée sur SQL Server : erreur 2601, traduite en message clair) ; une facture annulée ne bloque pas une nouvelle facture du même BL. La page de création ne propose que les BL validés.
  5. **Règle de calcul versionnée** [vérifié par test et sur SQL Server] : `Facture.RegleCalcul` (1 = factures d'avant S10, 2 = nouvelles) ; une facture de règle 1, ou validée, n'est **jamais recalculée**, même si les paramètres société changent ; la migration marque les factures existantes en règle 1 et conserve leurs montants à l'identique.
  6. **Migration `20261120231803_S10Facturation` APPLIQUÉE à la base de dev le 2026-11-21** [vérifié : 21 migrations, `RegleCalcul` = 1 sur la facture existante, montants identiques, index unique filtré présent, 9 colonnes en `decimal(18,3)`], après sauvegarde `COPY_ONLY` vérifiée, application sur une copie restaurée, 24 tests SQL Server verts, et test du retour arrière (`Down`) sur la copie. Contenu : `Facture` (`TotalHt`, `TotalTva`, `TotalTtc`, `TimbreFiscal`, `MontantFodec`, `NetAPayer`, `MontantRetenueSource`) et `LigneFacture` (`PrixUnitaireHt`, `TotalHt`) de `decimal(18,2)` à `decimal(18,3)` (élargissement : aucune troncature des valeurs existantes ; les factures validées déjà arrondies à 2 décimales restent telles quelles) ; colonnes `Facture.RegleCalcul` (défaut 1, corrigé à la main), `LigneFacture.SoumiseFodec`, `ParametresSociete.BaseTvaInclutFodec` ; index unique filtré. **Avant application sur une base** : sauvegarde, accord explicite, et requête de doublons `SELECT BonLivraisonId, COUNT(*) FROM Factures WHERE BonLivraisonId IS NOT NULL AND Statut <> 2 GROUP BY BonLivraisonId HAVING COUNT(*) > 1` (doit être vide, sinon l'index échoue). Migration testée sur une base jetable, y compris sa méthode `Down` et son application sur une facture existante.
  7. **Test de parcours complet** commande, BL validé, facture validée, annulation du BL refusée (facturé), facture non recalculée si les paramètres changent : mêmes totaux de bout en bout (HT 22,005 ; TVA 4,191 ; TTC 26,196 en commande, 27,196 en facture avec le timbre). Aucun avoir n'existe encore (S13).
- **En attente de validation du comptable (rien supposé, tout paramétré ou isolé)** : quels articles sont soumis au FODEC et à quel taux ; la base de TVA inclut-elle le FODEC (`BaseTvaInclutFodec`) ; le timbre fiscal (une fois par facture, y compris pour des BL partiels successifs) ; arrondi par ligne puis par taux ; retenue à la source ; numérotation et exercice.
- **BLOQUANT avant pilote (S12)** [vérifié par lecture de `FacturePdfService`] : le PDF n'affiche **ni le FODEC ni la remise en montant** (seulement le taux de la remise globale), donc le TTC imprimé ne se déduit pas des lignes affichées.
- **Fusion des branches** [vérifié par `git branch` et `git log`] : `main` est resté à la V1 (`80100cc`) ; `s3-clients`, `s4-articles`, `s6-stock`, `s7bis-montants` et `s10-facturation` sont chaînées **sans fusion**. Prévoir une fusion séquentielle, dans cet ordre, avec la suite de tests complète (et les tests SQL Server) après chaque fusion.
- **Reste à faire (S10)** [déduit de l'audit, non revérifié dans le code, sauf mention] : facture directe pour le client passager (traitée le 2026-12-15, S10d, voir plus bas) ; facture mensuelle depuis plusieurs BL ; modification du brouillon (traitée le 2026-12-16, S10d, voir plus bas) ; échéance selon `Client.DelaiPaiement` (traitée le 2026-12-16 pour toutes les factures, voir plus bas) ; une seule numérotation : traité pour les factures le 2026-12-15 (lot 1 du plan a), voir plus bas) ; retenue à la source (S11) : dette connue documentée par un test (`ResteAPayer` déduit deux fois la retenue) ;  `ParametresSociete.FodecDefaut` n'a plus aucun effet (libellé de la page de paramètres adapté) ; aucun article n'est marqué FODEC (à renseigner selon le comptable) ; devis vers commande : `TauxTVA` à 0 et remise perdue (voir S7bis) ; facture annulée et avoir : S13.
- **Effort** : G.
- **S10b : le BL dépend de sa commande (branche `s10b-bl-client`, vérifié le 2026-11-21 par `dotnet test` : 538 réussis, 27 ignorés dont les tests SQL Server, 0 échec ; 3 tests SQL Server de S10b exécutés avec `GC_TESTS_SQLSERVER=1` sur base LocalDB jetable supprimée ensuite)** :
  1. **Client du BL** [vérifié par test] : toujours celui de la commande, lu côté serveur ; le champ du formulaire a disparu et la page ne lie plus de client posté ; un client forgé passé au service est refusé ; `FactureService` refuse un BL dont le client est absent ou diffère de celui de sa commande, avec un message nommant le BL, le client trouvé, le client attendu et la marche à suivre.
  2. **Statuts de commande autorisant un BL** : Confirmée, En préparation, Expédiée (décision du 2026-11-21) ; refus pour En attente, Livrée, Annulée, sans consommer de numéro. À la validation d'un brouillon : refus si la commande est devenue Annulée ou Livrée, sans sortie de stock.
  3. **Contrôle de quantité** [vérifié par test] : une seule source, les lignes de BL non annulés (brouillons inclus), jamais `QuantiteLivree` ; quantité demandée + cumul <= quantité commandée ; une ligne de commande une seule fois par BL ; messages « ligne, quantité demandée, reste disponible ». À la validation : les lignes de CE BL contre le cumul des AUTRES BL non annulés (un BL ne se compte pas lui-même). Le formulaire affiche le même reste.
  4. **Concurrence** [vérifié sur SQL Server réel] : une transaction seule ne ferme pas la course (READ COMMITTED). Verrou `UPDLOCK, HOLDLOCK` sur la commande, posé dans la transaction avant toute lecture du cumul, à la création, à la validation et à l'annulation d'un BL (ordre unique : commande, puis lignes, puis articles). SQL Server seulement ; chemin SQLite explicite et documenté dans le code (aucun verrou, la course n'y est pas testable). Preuves : deux créations simultanées avec entrelacement déterministe (B reste bloquée pendant que A tient le verrou, puis est refusée, total 10 et jamais 20) ; création et validation en parallèle sur trois tours, sans interblocage ni dépassement. **Vérifié rouge sans le verrou** (expérience temporaire, code restauré) : B terminait pendant la fenêtre, les deux BL étaient créés (20 > 10).
  5. **Aucune migration dans ce lot.**
- **[2026-11-21] Numérotation des BL : compteur en retard sur les BL existants** [vérifié par test, SQLite et SQL Server réel] : bug constaté en test navigateur (doublon sur `IX_BonsLivraison_Numero`, valeur `BL-2026-00001`). Le défaut existait avant S10b (compteur jamais initialisé, aucun contrôle d'unicité, aucune gestion de l'erreur) mais se corrigeait de lui-même après un premier échec, car le numéro était pris hors transaction ; en plaçant le numéro dans la transaction (pour ne pas perdre de numéro), S10b l'avait rendu permanent. Corrigé dans `BonLivraisonService.CreerBrouillonAsync` : (B) les numéros déjà pris sont sautés (limite de 50 essais, puis message clair ; le compteur avance dans la transaction, il est donc validé avec le BL et annulé si la création échoue) ; (C) un doublon de numéro détecté à l'enregistrement (course) donne un message dans le résumé de validation de la page, au lieu d'une erreur 500. Aucune modification du schéma ni de `NumerotationService`. Preuves sur SQL Server réel : compteur absent et `BL-<année>-00001` existant, la création donne `…00002` et le compteur est enregistré à 2, la suivante `…00003` ; deux créations simultanées sur deux commandes donnent deux numéros distincts. **Le plan a) (service de numérotation unique, transactionnel, formats, exercice) reste APRÈS S10b**, non commencé. Reprise des compteurs avant déploiement : voir « Procédures ».
- **[2026-12-15] Plan a), lot 1 : numérotation des factures par le service unique (branche `s10c-numerotation`, faite et commitée par l'utilisateur)** [vérifié par `dotnet test` : 596 réussis, 35 ignorés dont les tests SQL Server, 0 échec ; avec `GC_TESTS_SQLSERVER=1` : 631 sur 631 réussis, base jetable supprimée ensuite] : `FactureService` utilise `INumerotationService` (le `MERGE` verrouillé) à la place de `ISequenceService`. Règles appliquées (décisions du 2026-12-06, voir `docs/REGLES-FISCALES.md`) : numéro attribué à la **validation seulement**, dans la transaction (annulé avec elle) ; **date de la facture = date de validation**, l'exercice en découle ; l'échéance garde le délai choisi à la création (date de validation + même délai) ; la série repart à 1 chaque année. Un conflit de concurrence à la validation (même facture validée deux fois) donne un refus clair au lieu d'une exception. Preuves SQL Server : deux validations simultanées de deux factures donnent deux numéros distincts et consécutifs ; deux validations simultanées de la MÊME facture (5 tours) : une seule gagne et le compteur n'avance que d'un (pas de trou) ; chaque exercice a sa série. Horloge injectable (`TimeProvider`, `TimeProvider.System` par défaut). `SequenceService` et `ISequenceService` ne sont plus utilisés par `FactureService` mais **restent en place** (suppression à décider avec l'utilisateur). **Lot 2 : voir l'entrée suivante.** Hors lot : avoirs (S13, même série `FAC`, timbre sur avoir paramétrable, jamais extourné), facture directe et mensuelle.
- **[2026-12-15] Plan a), lot 2 : numérotation des commandes client, commandes fournisseur et bons de réception par le service unique (branche `s10c-numerotation`)** [vérifié par `dotnet test` : 609 réussis, 47 ignorés dont les tests SQL Server, 0 échec ; avec `GC_TESTS_SQLSERVER=1` : 656 sur 656 réussis, bases jetables supprimées ensuite] :
  1. **Formats** (décision du 2026-12-15) : `CC-AAAA-NNNNN`, `CF-AAAA-NNNNN`, `BR-AAAA-NNNNN` ; numéro attribué **à l'enregistrement** (pas d'aperçu), dans la transaction, donc rendu si l'enregistrement échoue. Les champs de numéro des formulaires sont en lecture seule (« Attribué à l'enregistrement »). Les anciens numéros (`CC-AAAAMM-NNNN`, `CF2026000001`) restent tels quels.
  2. **Schéma** : `CommandesFournisseur.NumeroCommande` de `nvarchar(max)` à `nvarchar(30)`, index uniques `IX_CommandesFournisseur_NumeroCommande` et `IX_BonsReception_NumeroInterne`. Migration `20261215215820_Lot2NumerotationDocuments` avec trois contrôles préalables (longueur, doublons CF, doublons BR) qui arrêtent tout avant modification. Prouvée sur base jetable (base propre, numéro trop long refusé, doublons refusés).
  3. **Écart corrigé en passant** [vérifié] : la page `GoodsReceipt/Create` renvoyait une erreur 500 à l'ouverture (elle demandait la classe concrète `RetenueSourceService`, seule l'interface est enregistrée). Corrigé en même temps que son constructeur.
  4. **Interblocage SQL Server (erreur 1205)** : observé 2 fois sur une trentaine d'essais quand 8 créations de commandes tombent en même temps sur des compteurs encore inexistants ; **cause NON trouvée** (le journal de LocalDB n'a pas gardé le graphe ; 540 demandes directes sur le service n'en ont produit aucun). Conséquence limitée : la transaction de la victime est annulée, rien n'est enregistré, le numéro est rendu. Les trois pages de création traduisent maintenant l'erreur 1205 en message clair (`Helpers/ErreursSql`), prouvé par un vrai interblocage provoqué (commande client et commande fournisseur ; le bon de réception reçoit le même traitement sans test propre). **Le même défaut pour les validations de BL reste à traiter** (voir l'entrée du 2026-11-21 sur les articles).
  5. **`SequenceService` et `ISequenceService`** : plus aucun usage dans les factures ni les commandes ; **restent en place**, suppression à décider avec l'utilisateur.
- **[2026-12-15] S10d : facture directe pour le client passager (branche `s10d-facture-directe`, à partir de `s10c-numerotation` ; partie « facture directe » commitée par l'utilisateur)** [vérifié par `dotnet test` : 629 réussis, 47 ignorés dont les tests SQL Server, 0 échec ; avec `GC_TESTS_SQLSERVER=1` : 678 sur 678 réussis, base jetable supprimée ensuite ; page ouverte en lecture seule : HTTP 200] :
  1. **Création** (`FactureService.CreerDirecteAsync`, page `Factures/CreateDirecte`, bouton « Facture directe » dans la liste) : client passager ACTIF seulement (un client en compte est refusé : il passe par les BL) ; lignes = article et quantité ENTIÈRE > 0 ; prix de vente HT, TVA et marquage FODEC de l'article copiés puis figés (règle de calcul 2, `CalculTotaux`, un timbre) ; un même article saisi deux fois donne une ligne ; échéance = jour de création (paiement comptant). Aucune remise. Pas de migration.
  2. **Sortie de stock à la VALIDATION de la facture** (décision de l'utilisateur, 2026-12-15) : nouveau type de mouvement `SortieFacture` (sens -1, valeur 9 : colonne entière, aucune migration), quantité positive, référence = numéro de facture, `SourceType` « Facture ». Seulement pour une facture de règle 2 SANS bon de livraison ; une facture issue d'un BL ne touche jamais au stock (le BL l'a déjà fait). Tout le stock est contrôlé avant la moindre écriture : un stock insuffisant refuse la validation sans numéro, sans mouvement, sans sortie. Annuler un brouillon ne touche pas au stock.
  3. **Concurrence** [vérifié sur SQL Server réel, 5 tours] : deux validations simultanées qui demandent tout le stock d'un même article : une seule gagne, le stock reste à 0 (jamais négatif), un seul mouvement, la perdante est refusée par le jeton de version de l'article, rend son numéro et reste brouillon.
  4. **Non traité, à décider** : remise par défaut du client (`RemiseDefaut`) non appliquée ; prix modifiable à la saisie non prévu (prix de l'article) ; retour de stock si une facture directe validée est corrigée : passera par l'avoir (S13), qui devra restituer le stock ; modification d'un brouillon : suite de S10.
- **[2026-12-15] S10d, suite : facture MENSUELLE d'un client en compte (même branche, commitée par l'utilisateur ; migration `S10dFactureMensuelle` APPLIQUÉE à la base de dev le 2026-12-15)** [vérifié par `dotnet test` : 643 réussis, 52 ignorés dont SQL Server, 0 échec ; avec `GC_TESTS_SQLSERVER=1` : 695 sur 695 réussis, bases jetables supprimées ensuite ; page ouverte en lecture seule : HTTP 200] :
  1. **Décisions de l'utilisateur (2026-12-15)** : remise = celle de CHAQUE commande ; période = un mois civil choisi (client + mois, BL cochables) ; échéance = date de validation + délai de paiement du client (0 = comptant) ; plafond de crédit : PAS dans ce lot.
  2. **Fonctionnement** (`FactureService.BonsAFacturerAsync` et `CreerMensuelleAsync`, page `Factures/CreateMensuelle`) : client en compte actif ; BL validés, non facturés, du client ; mêmes contrôles que pour un seul BL (code commun `ControlerBonFacturable`) ; prix et TVA figés de la ligne de commande ; un seul timbre ; remise : si toutes les commandes ont la même remise, c'est la remise globale de la facture (calcul identique à un BL seul), sinon chaque ligne porte la remise de sa commande (remise globale de facture à 0). Un BL saisi deux fois n'est facturé qu'une fois. La validation ne fait JAMAIS sortir de stock (les BL l'ont fait).
  3. **Garde « un BL = une seule facture non annulée »** : nouvelle table `FacturesBonsLivraison` (facture, BL, `Actif`) et index unique filtré sur les liens actifs, commun à la facture d'un seul BL, à la mensuelle et à la reprise des anciennes factures ; annuler une facture désactive ses liens (le BL redevient facturable ; l'historique reste). L'annulation d'un BL est refusée tant qu'un lien actif existe. **Prouvé sur SQL Server réel** : 6 tours de deux créations simultanées pour le même BL (mensuelle contre mensuelle, classique contre mensuelle) : une seule gagne, l'autre reçoit un message clair, un seul lien actif.
  4. **Migration `S10dFactureMensuelle`** : crée la table et deux index, puis reprend les liens des factures existantes d'un seul BL (actifs sauf factures annulées) ; ne modifie ni ne supprime aucune donnée. Prouvée sur base jetable (reprise des liens, index unique, retour arrière). **APPLIQUÉE à la base de dev le 2026-12-15** [vérifié : 23 migrations, table et deux index présents, lien actif repris pour l'unique facture existante, aucune donnée touchée], après sauvegarde `COPY_ONLY` vérifiée (`C:\Users\gachg\sauvegardes\GestionCommerciale\2026-12-15_avant_s10d\`), pré-contrôles (aucun doublon de BL facturé) et essai sur une copie restaurée (supprimée ensuite). Sur toute autre base : mêmes précautions (sauvegarde, accord explicite, requête de doublons `SELECT BonLivraisonId, COUNT(*) FROM Factures WHERE BonLivraisonId IS NOT NULL AND Statut <> 2 GROUP BY BonLivraisonId HAVING COUNT(*) > 1`, qui doit être vide).
  5. **Reste (S10)** : (échéance d'un seul BL : traitée le 2026-12-16, voir plus bas) ; la facture mensuelle ne garde pas la trace du BL d'origine ligne par ligne (la fiche liste les BL) ; le PDF doit montrer la remise par ligne (S12).
- **[2026-12-16] S10d, suite : modification d'un BROUILLON de facture (même branche, NON commitée, aucune migration)** [vérifié par `dotnet test` : 661 réussis, 52 ignorés dont SQL Server, 0 échec ; avec `GC_TESTS_SQLSERVER=1` : 714 sur 714 réussis, bases jetables supprimées ensuite ; fiche et page lues sur la base de dev : HTTP 200 et redirection] :
  1. **Décisions de l'utilisateur (2026-12-16)** : facture DIRECTE : lignes modifiables (articles, quantités) ; facture issue de BL : seulement l'échéance ; échéance modifiable sur tout brouillon.
  2. **Fonctionnement** (`FactureService.ModifierDirecteAsync` et `ModifierEcheanceAsync`, page `Factures/Edit`, bouton « Modifier » sur la fiche d'un brouillon) : une ligne déjà présente ne change que de quantité (prix, TVA, FODEC figés à la création) ; un article ajouté prend le prix, la TVA et le FODEC du jour ; un article absent est retiré ; un article saisi deux fois donne une ligne ; quantités entières > 0 ; totaux recalculés ; le stock ne bouge pas (il sort à la validation, avec les quantités modifiées). Les lignes d'une facture issue de bons de livraison ne se modifient pas : l'annulation du brouillon libère les bons. Validée ou annulée : refus clair.
  3. **Échéance** [déduit, à confirmer] : jamais avant aujourd'hui ; en la changeant, la date du brouillon passe à aujourd'hui pour que le délai soit compté depuis aujourd'hui ; à la validation le même délai repart de la date de validation (règle du lot 1 conservée).
  4. **Concurrence** [vérifié sur SQL Server réel, 10 tours] : une modification et une validation simultanées ne laissent jamais une facture validée avec d'autres lignes que le stock sorti. La facture est toujours réécrite (contrôle de version) : si la validation passe en premier, la modification est refusée ; si la modification passe en premier, la validation est refusée avec un message clair (« rechargez la page »), et rien n'est sorti.
- **[2026-12-16] S10d, suite : échéance de la facture d'un seul BL selon le délai de paiement du client (même branche, NON commitée, aucune migration)** [vérifié par `dotnet test` : 664 réussis, 53 ignorés dont SQL Server, 0 échec] : `CreerDepuisBonLivraisonAsync` met l'échéance à jour de création + `Client.DelaiPaiement` (0 = comptant), au lieu de 30 jours fixes ; toutes les factures (directe : comptant, mensuelle, un seul BL) suivent donc la même règle. Ne change AUCUNE facture existante. **Attention** : un client dont le délai n'a jamais été renseigné (valeur par défaut 0) est désormais traité comme comptant ; dans la base de dev, l'unique client a un délai de 30 jours. À vérifier sur toute autre base (`SELECT DelaiPaiement, COUNT(*) FROM Clients GROUP BY DelaiPaiement`).
- **Statut de commande piloté par les BL : NON traité ici** (S9) : la validation d'un BL ne met toujours pas à jour le statut de la commande, qui reste modifiable à la main ; le contrôle de quantité est la vraie protection, le statut n'est qu'un filtre. La commande Livrée d'identifiant 2 de la base de dev (sans BL) n'a pas été touchée.
- **Plan a) numérotation (branche séparée, après S10b, NON commencé)** : approuvé dans le principe. Doublons existants dans la base de dev, mesurés le 2026-11-21 : bons de réception (`NumeroInterne`) 0 ligne dans la table, 0 doublon ; commandes fournisseur (`NumeroCommande`) 1 commande (`CF2026000001`), 0 doublon. **`CommandesFournisseur.NumeroCommande` est en `nvarchar(max)`** : SQL Server refuse un index dessus ; il devra passer à `nvarchar(30)` (valeur la plus longue actuelle : 12 caractères) avec un contrôle de longueur préalable sur toute base cible, avant de créer l'index unique. Le comportement actuel de l'exercice (année de la date de la facture) ne change pas tant que le comptable n'a pas répondu.
- **Reste à faire (S10b)** : (1) interblocage possible entre validations de BL de commandes différentes partageant des articles : voir l'entrée datée du 2026-11-21 ci-dessous ; (2) la création d'un BL sans commande est maintenant refusée, et un BL ancien sans commande ou sans lignes liées est refusé à la facturation [vérifié par test] : à auditer sur toute base de production (voir Procédures) ; (3) test manuel dans un navigateur de la page de création de BL (page de sélection, client en lecture seule, reste à livrer, refus d'une commande En attente) : en cours, par l'utilisateur ; (4) affichage des messages dans les pages BL : traité le 2026-11-22 (voir le correctif de navigation ci-dessous).
- **[2026-11-21] Risque connu, non traité : interblocage (deadlock SQL Server, erreur 1205) entre validations de BL de commandes différentes qui partagent des articles** [déduit du code, NON reproduit par un test ; antérieur à S10b].
  - **Scénario exact** : la commande C1 a un BL X dont les lignes sont les articles A puis B ; la commande C2 a un BL Y dont les lignes sont B puis A. Deux utilisateurs valident X et Y au même moment. Chaque validation prend d'abord le verrou de SA commande (C1 et C2 sont différentes : aucune attente). Puis `StockService` modifie les articles dans l'ordre des lignes du BL et `SaveChanges` émet les `UPDATE` de `Articles` dans cet ordre [déduit : ordre de suivi des entités par EF] : la transaction de X verrouille A puis demande B, celle de Y verrouille B puis demande A. Chacune attend l'autre : SQL Server choisit une victime (erreur 1205), l'exception remonte ; `BonsLivraison/Details` n'attrape que `DbUpdateConcurrencyException` : erreur 500 pour la victime.
  - **L'erreur 1205 donne un 500 pour la victime ; la traduction en message clair est à faire, indépendamment de la correction d'ordre de verrouillage.**
  - **Conséquence** : aucune donnée perdue ni incohérente (la transaction de la victime est annulée, rien n'est enregistré) ; l'utilisateur doit recommencer. Deux BL d'une même commande ne sont pas concernés : le verrou de commande les sérialise. Le risque est le même à l'annulation d'un BL (mêmes articles), et il existait déjà avant S10b.
  - **Correction envisagée** : étendre l'ordre de verrouillage unique en « commande, puis articles par `ArticleId` croissant, puis le reste » : avant de modifier le moindre stock, la validation et l'annulation prennent `UPDLOCK, HOLDLOCK` sur chaque article concerné, un par un, dans l'ordre croissant de `ArticleId`, puis appliquent les mouvements dans ce même ordre ; en complément, traduire l'erreur 1205 (victime) en message clair (« opération simultanée, recommencez ») au lieu d'une erreur 500. À faire en TDD : d'abord un test SQL Server réel (deux validations parallèles, deux commandes différentes, articles A et B en ordre inverse, entrelacement imposé) qui montre le blocage ou l'erreur 1205 (rouge), puis la correction (vert).
- **[2026-11-21] Page `Commande_Client/Details` : le bouton de création de BL suivait l'ancienne règle** (commande Confirmée avec reste calculé par `QuantiteLivree`) et divergeait du serveur, qui accepte aussi les commandes En préparation et Expédiée et calcule le reste par le cumul des lignes de BL non annulés. **TRAITÉ dans S10b le 2026-11-21** (correctif de navigation ci-dessous) : le bouton utilise désormais `BonLivraisonService.PeutCreerBonAsync`, la même règle que le serveur. La colonne « Reste » du tableau de la fiche reste calculée par `QuantiteLivree` (n'y compte que ce qui est validé) : affichage seulement, à aligner avec S9 [vérifié].
- **[2026-11-21] Correctif de navigation S10b (bug constaté en test navigateur : « Nouveau bon de livraison » renvoyait silencieusement à la liste des commandes)** [vérifié par test, SQLite et SQL Server] :
  1. **Cause** : le bouton de la liste des BL appelle `BonsLivraison/Create` sans `commandeId` ; la page redirigeait vers la liste des commandes avec `TempData["ErrorMessage"]`, clé que la liste des commandes ne lit pas (elle lit `Success` et `Error`) : refus silencieux. Le seul chemin de création était le bouton de la fiche commande, réservé aux commandes Confirmées avec reste par `QuantiteLivree` : aucune commande de la base de dev ne l'affichait.
  2. **Correctif** : sans `commandeId`, la page affiche la liste des commandes éligibles (`BonLivraisonService.CommandesEligiblesAsync` : statut Confirmée, En préparation ou Expédiée, et reste > 0 par cumul des BL non annulés, brouillons inclus, jamais `QuantiteLivree`) avec un bouton « Créer un BL » par commande, ou « Aucune commande éligible ». Les refus (statut non autorisé, commande entièrement couverte) utilisent `TempData["Error"]` et sont donc affichés par la liste des commandes.
  3. **TRAITÉ le 2026-11-22 (bandeaux des pages BL)**, constat d'origine [vérifié par lecture] : **aucune page BL (`BonsLivraison/Details`, `Index`) n'affiche de message `TempData`** : les messages de validation, d'annulation (« facture liée », stock insuffisant, cumul dépassé, conflit de concurrence) et de succès sont posés puis jamais affichés ; l'utilisateur voit seulement le statut changer ou non. Seule la page de création affiche ses refus (résumé de validation). Les modules n'utilisent pas les mêmes clés (`Success`/`Error` pour les commandes clients, fournisseurs et règlements ; `SuccessMessage`/`ErrorMessage` ailleurs) : toute redirection entre modules doit utiliser la clé du module d'arrivée. **Corrigé** : le partiel `Pages/BonsLivraison/_MessagesBonLivraison.cshtml` est inclus dans `BonsLivraison/Details` et `Index` (succès en vert `alert alert-success`, erreur en rouge `alert alert-danger`, clés `SuccessMessage` et `ErrorMessage` du module BL ; toute redirection vers un autre module utilise la clé de ce module ; le message de conflit de concurrence reste la constante `DetailsModel.MessageConflitStock`). Tests : chaque gestionnaire (Valider et Annuler : succès, refus, conflit), texte des vues, et rendu réel du partiel par le moteur Razor. **Reste** : une clé unique pour tous les modules (dette) ; `BonsLivraison/Create` pose `SuccessMessage` pour la page Details (même module) et n'a pas de bandeau propre (ses refus passent par le résumé de validation).
- **Erreur de procédure corrigée (2026-11-21)** : une première procédure de test navigateur annonçait un « bandeau rouge » après le refus d'une commande En attente ; faux, le message n'était pas affiché (point 1 ci-dessus). La procédure à suivre est celle donnée après ce correctif.
- **Test à la main** : facturer un BL, tenter de le facturer à nouveau (refusé), générer la facture mensuelle d'un client ; créer un BL depuis une commande En attente (refusé) ; demander plus que le reste à livrer (refusé avec le reste).

### S11 – Règlements puis échéanciers
- **Objectif** : encaissements justes.
- **À faire** : supprimer la triple déduction de la retenue à la source ; refuser un règlement sur brouillon ou facture annulée ; transaction et concurrence ; remplacer la cascade Règlement vers Facture ; échéancier et suivi des retards. [déduit de l'audit du 2026-11-15, non revérifié dans le code]
- **Effort** : G.
- **Test à la main** : deux règlements partiels puis solde ; un règlement supérieur au reste est refusé.
- **Fait (2026-12-16, branche `s11-reglements`, partie 1 : règlements)** : la retenue n'est plus déduite deux fois (`ResteAPayer = TotalTtc - encaissé - retenue REÇUE`). La retenue se SAISIT sur le règlement (montant du certificat + référence), la retenue calculée à la facture reste indicative et pré-remplit une suggestion modifiable. Règlement refusé sur brouillon/annulée, au-delà du reste (encaissé + retenue), négatif, ou à plus de 3 décimales. Facture et règlement enregistrés ensemble, avec contrôle de version : deux règlements simultanés ne dépassent jamais le TTC (prouvé sur SQL Server, 10 tours). Migration `S11Reglements` (3 colonnes avec valeur 0, aucune donnée touchée) : script montré, **non appliquée à la base de dev**. Taux (défaut 1,5 %), seuil et tolérance restent des questions ouvertes (docs/REGLES-FISCALES.md §9) : rien de codé qui en dépende.
- **Fait (2026-12-16, partie 2 : échéancier)** : page `Factures/Echeancier` (bouton sur la liste des factures) : factures validées avec un reste dû (TTC - encaissé - retenue reçue), triées par retard décroissant, totaux par tranche (non échues, 1-30, 31-60, 61-90, plus de 90 jours), filtre par client. Retard = échéance strictement passée. Lecture seule, aucune migration. Pas de relances ni de pénalités.
- **Fait (2026-12-16, partie 3 : annulation des règlements)** : la suppression est remplacée par l'ANNULATION avec motif obligatoire (décision de l'utilisateur) : la ligne reste visible (barrée, motif et date), ne compte plus dans les totaux, la facture soldée redevient à payer. Migration `S11ReglementAnnulation` (3 colonnes : Annule, MotifAnnulation, DateAnnulation) : script montré, **non appliquée à la base de dev**.
- **Fait (2026-12-16, partie 4 : alerte espèces)** : si le cumul des règlements EN ESPÈCES (non annulés, y compris celui saisi) d'une facture dépasse le seuil (paramètre société `SeuilAlerteEspeces`, 5 000 DT par défaut, 0 = aucune alerte, comparaison stricte), le règlement est refusé tant que « Je confirme malgré le dépassement » n'est pas coché ; la confirmation est conservée sur le règlement. Les autres modes ne sont jamais concernés. Base de calcul (TTC de la facture côté client) et seuil à CONFIRMER par le comptable (docs/REGLES-FISCALES.md §9.1) : rien n'est bloqué définitivement. Migration `S11AlerteEspeces` (2 colonnes, seuil 5000 pour la ligne de paramètres existante) : script montré, **non appliquée à la base de dev**.
- **Fait (2026-12-16, partie 5 : chèque ou traite impayé)** : bouton « Impayé » sur un règlement par chèque ou traite : il est annulé ET marqué impayé (badge, date, motif facultatif « Impayé » par défaut), la créance se rouvre (facture « à payer »), la ligne reste visible. Refusé pour les autres modes et pour un règlement déjà annulé. Frais bancaires et pénalités d'impayé : NON traités (règle à voir avec le comptable). Migration `S11ReglementImpaye` (1 colonne) : script montré, **non appliquée à la base de dev**.
- **Fait (2026-12-16, partie 6 : fin de la cascade)** : la clé étrangère Règlement vers Facture passe de CASCADE à NO ACTION : supprimer une facture qui a des règlements est refusé par la base (erreur 547), les règlements ne disparaissent plus en silence. Aucune page ni service ne supprime de facture aujourd'hui. Migration `S11ReglementSansCascade` (contrainte seulement, aucune donnée) : script montré, **non appliquée à la base de dev**.
- **Reste S11** : remplacement de la cascade Règlement vers Facture ; alerte espèces > 5 000 DT ; acompte / trop-perçu (compte client, à décider) ; chèque impayé (réouverture de la créance).
- **Dette connue** : test SQL Server `Des_creations_simultanees_de_commandes...` : interblocage 1205 intermittent à la création du tout premier compteur (cause non trouvée).

### S12 – PDF et mentions légales
- **Objectif** : facture imprimable et conforme.
- **À faire** : lire les paramètres de la société (nom, matricule, adresse, logo) ; mentions légales validées par le comptable ; récapitulatif de TVA par taux ; FODEC ; montant en lettres ; « net à payer » correct ; archivage du PDF figé à la validation ; formats de nombres indépendants du serveur. [déduit de l'audit du 2026-11-15, non revérifié dans le code]
- **Effort** : M.
- **Test à la main** : comparer un PDF avec un exemple validé par le comptable.
- **Fait (2026-12-16, branche `s12-pdf`)** : PDF de facture et d'avoir : en-tête lu dans les paramètres société (nom, MF, RC, adresse, téléphone, email, logo), TVA par taux, FODEC, timbre, montant en lettres, brouillon ou annulé marqué, nombres en français. Décisions : « Net à payer » = TTC, retenue prévue en information ; archivage du PDF figé : PLUS TARD. `Facture.TauxFodec` / `BaseTvaInclutFodec` figés au calcul (migration `S12FactureParametresCalcul`, **non appliquée à la base de dev**). Mentions légales : [AVIS IA] seulement, à valider par le comptable. Corrections au passage : deux annulations simultanées d'un règlement ne réussissent plus toutes les deux (lecture de la facture avant le règlement) ; la validation d'un avoir revérifie les quantités.

### S13 – Avoirs
- **Objectif** : corriger une facture validée sans la modifier.
- **À faire** : modèle, numérotation, lien avec la facture d'origine, retour de stock éventuel, impact sur le solde client, PDF. [déduit de l'audit du 2026-11-15, non revérifié dans le code]
- **Prérequis** : règles d'avoir validées par le comptable.
- **Fait (2026-12-16, branche `s13-avoirs`, partie 1 : modèle + service, sans pages)** : `Avoir` / `LigneAvoir`, `AvoirService` (créer en brouillon, valider, annuler un brouillon). Décisions de l'utilisateur : avoir total ou par ligne et quantité ; retour en stock au choix par ligne (mouvement `RetourClient`) ; facture déjà réglée : l'avoir vient en déduction du reste dû et est REFUSÉ s'il le dépasse (remboursement et crédit client non gérés, voir acompte et trop-perçu) ; série propre `AV-AAAA-NNNNN` attribuée à la validation. Prix, remise, TVA, FODEC repris de la facture ; remise globale de la facture appliquée ; aucun timbre (le timbre de la facture reste dû : reste dû minimum = timbre pour un avoir total). `Facture.TotalAvoirs` ; le reste dû, le statut de paiement, les règlements et l'échéancier en tiennent compte. Refus : facture non validée, ancienne facture de règle 1, motif vide, quantité > facturé moins avoirs déjà faits (brouillons compris). Migration `S13Avoirs` : script montré, **non appliquée à la base de dev**. Règles à CONFIRMER par le comptable (REGLES-FISCALES §8). Partie 2 faite le même jour : pages Avoirs (liste, création depuis la fiche facture, détail avec validation ou abandon du brouillon), bouton et liste des avoirs sur la facture, avoirs visibles dans les règlements et l'échéancier. Reste : PDF de l'avoir (avec S12).
- **Effort** : G.

### S14 – Sécurité
- **Objectif** : accès contrôlé et traçable avant toute vraie donnée.
- **À faire** : authentification, rôles, `[Authorize]` sur toutes les pages, protection des paramètres fiscaux et des PDF ; journal d'audit (qui, quand, quoi) sur validations, annulations, règlements et paramètres ; seed de paramètres factices retiré ; `Migrate()` et configuration par environnement.
- **Effort** : G.

- **Fait (2026-12-16)** : partie 1 (branche `s14-securite`, migration `S14Securite` appliquée au dev) : connexion, rôles Admin/Vente/Stock sur toutes les pages, validations et annulations réservées à l'Admin, page de première installation, gestion des utilisateurs, blocage après 5 échecs. Partie 2 (branche `s15-journal`, migration `S15Journal` **non appliquée**) : journal des actions sensibles (connexions, échecs, validations, annulations, règlements, paramètres, comptes), noté dans le même enregistrement que l'action, consultable par l'Admin, non modifiable depuis l'application (la base reste modifiable par son administrateur).
- **Reste** : seed de paramètres factices toujours présent au démarrage ; `Migrate()` et configuration par environnement ; validation des BL ouverte au rôle Vente ; pas de récupération de mot de passe.

### S15 – Import Excel
- **Objectif** : reprendre les données existantes.
- **À faire** : import des articles, clients et fournisseurs avec contrôle, rapport d'erreurs et mode simulation avant écriture.
- **Contrainte (règle code-barres, voir S4)** : l'import des articles doit écrire par `ArticleService.CreerAsync` / `ModifierAsync` (jamais directement dans `Articles`), pour bénéficier du nettoyage, de la validation et du traitement des doublons et des courses. En particulier, une cellule de code-barres vide ou blanche doit devenir NULL (le service le fait) : l'index unique refuse deux chaînes vides.
- **Effort** : G.

- **Fait (2026-12-16, branche `s16-import`)** : page « Import Excel » (Admin), modèles à télécharger (articles, clients, fournisseurs), simulation, tout ou rien, doublons ignorés (jamais de mise à jour), stock d'ouverture avec mouvement et coût = prix d'achat. Bibliothèque ClosedXML. Aucune migration.
- **Non repris** : lien article-fournisseur, catégories (à créer avant), soldes et factures antérieurs.

### S16 – Reporting
- **Objectif** : tableaux de bord utiles.
- **À faire** : ventes, balance âgée, stock et valorisation, TVA, retenues à la source ; exports.
- **Effort** : G.

- **Fait (2026-12-16, branche `s17-reporting`)** : page Rapports (ventes, TVA collectée, retenues subies, balance âgée, stock valorisé) avec export Excel, droits par rôle, aucune migration.
- **Limites** : TVA déductible non suivie ; stock au prix d'achat de la fiche (CMUP non mis à jour par les réceptions) ; balance à la date du jour seulement ; pas de pagination.

### S17 – Audit final et exploitation
- **Objectif** : produit livrable.
- **À faire** : audit de performance (pagination, projections, `AsNoTracking`), nettoyage du code mort et de l'encodage, `Dockerfile` et configuration, journalisation, revue de sécurité, tests de bout en bout.
- **Rappel** : la sauvegarde SQL Server reste une tâche d'exploitation, hors développement.
- **Effort** : M.

### S18b – Passage à PostgreSQL (lots 1 à 8 faits sur la branche locale `s18b-postgresql`, non fusionnée ; aucune base de l'utilisateur touchée)
- **Décision de l'utilisateur (2026-12-21)** : abandon de SQL Server pour PostgreSQL ; recommandations D1 à D6 de `docs/ETUDE-POSTGRESQL.md` validées (citext, dates sans fuseau horaire, archivage des 32 migrations SQL Server, SQLite gardé pour les tests rapides).
- **Fait (2026-12-21, lots 1 à 3, aucune migration, aucune base de l'utilisateur touchée)** : fournisseur Npgsql 9.0.4 ; modèle compatible PostgreSQL (index filtrés, `RowVersion` relié à `xmin`, texte en `citext`, dates en `timestamp without time zone`) ; numérotation (`INSERT … ON CONFLICT … RETURNING`) et verrou de commande (`SELECT … FOR UPDATE`). 15 tests sur base PostgreSQL jetable (`GC_TESTS_POSTGRES=1`), stables sur trois passages ; suite SQLite inchangée (mêmes 12 échecs d'encodage et de culture qu'avant, voir S18).
- **Fait (2026-12-21, lot 4)** : reconnaissance des erreurs centralisée dans `Helpers/ErreursSql.cs` (PostgreSQL 23505 avec le nom de l'index, 23503, 40P01 ; SQLite pour les tests) ; plus aucune référence à SQL Server dans le code applicatif (hors anciennes migrations). 9 tests de course sur base PostgreSQL jetable (doublons de référence, de code-barres, de numéro de BL, de code client ; catégorie supprimée ; seconde facture d'un BL ; suppression d'un client qui reçoit une commande ; interblocage réel) : 24 tests PostgreSQL au total, stables sur trois passages.
- **Fait (2026-12-21, lot 5, rien n'est appliqué à aucune base)** : les 32 migrations SQL Server sont archivées dans `docs/archives/migrations-sqlserver/` ; nouvelle migration `PostgreSqlInitiale`, script complet relu dans `docs/migration-postgresql-initiale.sql` (36 tables, 62 index, extension `citext`, identifiants des taux de TVA et des devises à partir de 100). Dix décimaux sans précision déclarée (SQL Server leur donnait `decimal(18,2)`) sont figés en `numeric(18,2)` pour garder le même arrondi, sauf deux passés à 3 décimales sur décision de l'utilisateur (2026-12-21) : `BonReception.MontantRetenueSource` et `LigneFacture.Quantite`, comme leurs équivalents ailleurs. Le paquet SqlServer quitte l'application ; il reste provisoirement dans le projet de tests (63 anciens tests, lot 6). Reprise des compteurs réécrite pour PostgreSQL (`docs/reprise_compteurs_sequences_postgresql.sql`) et testée : 25 tests PostgreSQL au total.
- **Fait (2026-12-21, après accord de l'utilisateur)** : les tests PostgreSQL construisent leur base jetable avec la vraie migration (`Migrate()`), plus avec `EnsureCreated`. Nouveaux tests : migration unique et rien en attente ; précisions décimales lues dans la base. 30 tests PostgreSQL, stables sur deux passages ; suite par défaut inchangée (mêmes 12 échecs anciens). Aucune base de l'utilisateur n'a été touchée.
- **Fait (2026-12-21, lot 6, sur demande de l'utilisateur d'enchaîner les lots 6 à 8)** : 50 tests SQL Server portés sur PostgreSQL (51 avec la reprise des compteurs) ; 12 non portés car sans objet (anciennes migrations SQL Server, `nvarchar(30)`, empreinte du schéma), détail dans `docs/archives/tests-sqlserver/README.md`. Interblocage : PostgreSQL ne laisse pas choisir la victime, l'ordre des verrous fait de la page la victime. Différence documentée : PostgreSQL compte les espaces de fin dans les index uniques (sans effet, le service les retire). Paquet SqlServer retiré des tests. Intégration continue GitHub Actions (`.github/workflows/tests.yml`) : tâche PostgreSQL 16 et tâche suite complète — **jamais exécutée** (rien n'est poussé) ; la suite complète y sera rouge tant que S18 n'a pas corrigé les 12 échecs connus.
- **Fait (2026-12-21, lot 7)** : collation ICU `francais` (`fr-TN`) créée par la migration et posée sur les 116 colonnes de texte : tri français (T10 : eau, École, Fanny, Zoé) même sur une base en locale `C` (rouge avant la correction). Recherche vérifiée sur les vraies pages pour chaque forme de requête (Like, ToLower().Contains, Contains) : insensible à la casse, majuscules accentuées comprises ; sensible aux accents comme sous SQL Server. 89 tests PostgreSQL, stables.
- **Fait (2026-12-21, essai de démarrage et lot 8, sur bases locales du conteneur, supprimées ensuite)** : schéma créé par `psql -f docs/migration-postgresql-initiale.sql` avec un compte ordinaire propriétaire de sa base ; application démarrée : installation de l'administrateur, connexion, 24 pages sans erreur, saisie d'un article par le vrai formulaire. Sauvegarde `pg_dump` et restauration dans une nouvelle base testées (contenu identique, connexion et saisie sur la base restaurée, refus d'écraser une base existante), y compris par un compte ordinaire. Scripts et notes : `docs/exploitation/` (`sauvegarde.sh`, `restauration.sh`, `sauvegarde.md`, `installation.md`). Commandes Windows écrites mais non essayées (pas de Windows ici).
- **Reste à décider par l'utilisateur** : fusion de la branche ; hébergeur ou installation chez le client ; fréquence et conservation des sauvegardes ; comment créer le premier administrateur derrière le serveur mandataire d'un hébergeur.

### S18c – Plus de paramètres de société fictifs (branche locale `s18c-parametres-societe`, créée depuis `s18b-postgresql`, non fusionnée)
- **Demande de l'utilisateur (2026-12-21)** : corriger les paramètres fictifs créés au démarrage (constat de l'audit : « Raison Sociale 1 », adresse à Paris, matricule inventé, qui seraient apparus sur les factures).
- **Fait** : `Program.cs` ne crée plus rien. Sans paramètres enregistrés, création et validation des factures et des avoirs refusées avec un message clair (avant : exception non gérée « Sequence contains no elements ») ; bandeau sur la page d'accueil, avec le lien vers les Paramètres pour un administrateur. 7 tests, dont le démarrage réel de l'application ; parcours vérifié dans un navigateur sur PostgreSQL.
- **Fait (demande du 2026-12-21 : « rends obligatoires le matricule fiscal et l'adresse »)** : la page Paramètres refuse d'enregistrer sans matricule fiscal ou sans adresse (vides ou faits d'espaces) ; les deux champs sont marqués d'un astérisque et `required`. Factures et avoirs sont refusés tant que raison sociale, matricule et adresse ne sont pas tous renseignés (`ParametresSociete.EstCompletPourFacturer`) ; le bandeau d'accueil s'affiche dans ce cas aussi. Contrôle dans l'application seulement : les colonnes restent facultatives en base, **aucune migration**. 9 tests ; parcours vérifié dans un navigateur sur PostgreSQL.
- **Fait (décision du 2026-12-21 : « structure complète »)** : format du matricule fiscal contrôlé dans la page Paramètres (`Models/MatriculeFiscal.cs`) : 7 chiffres, 3 lettres, 3 chiffres, un « / » ou un espace facultatif entre les blocs ; enregistré sans espaces autour et en majuscules, séparateurs conservés. Aucune liste de lettres imposée et clé de contrôle non calculée (règles non fournies). Contrôle à la saisie seulement : la facturation ne vérifie pas le format, et le matricule des clients n'est pas concerné. 18 tests ; vérifié dans un navigateur sur PostgreSQL.
- **À savoir** : une base qui contient déjà la ligne fictive la garde (aucune donnée supprimée) ; la corriger dans la page Paramètres.

### S18d – Même contrôle du matricule fiscal pour les clients (branche locale `s18d-matricule-clients`, créée depuis `s18c-parametres-societe`, non fusionnée)
- **Demande de l'utilisateur (2026-12-21)** : « Oui » à la proposition de contrôler le matricule des clients avec la même règle que celui de la société.
- **Fait** : `ClientValidation.ValiderMatriculeFiscale` applique `MatriculeFiscal` (7 chiffres, 3 lettres, 3 chiffres, « / » ou espace facultatif) à la place de la règle souple du 2026-11-16 ; le matricule client reste **facultatif**. Il est enregistré en majuscules. Toutes les entrées passent par `ClientService` : fiche client (création et modification), nouveau client saisi dans une facture directe, import. Exemples d'aide corrigés (l'ancien « Ex: 12345678 » était faux). Aucune migration. Tests mis à jour ; vérifié dans un navigateur sur PostgreSQL.
- **À savoir** : un client déjà en base avec un matricule à l'ancien format ne pourra plus être modifié tant que son matricule n'est pas corrigé (aucune donnée modifiée automatiquement). Les fournisseurs ne sont pas concernés. Doublons : `1234567APM000` et `1234567A/P/M/000` ne sont pas reconnus comme le même matricule (comportement inchangé).

### S18e – Même contrôle du matricule fiscal pour les fournisseurs (branche locale `s18e-matricule-fournisseurs`, créée depuis `s18d-matricule-clients`, non fusionnée)
- **Demande de l'utilisateur (2026-12-21)** : « Oui » à la proposition d'appliquer la même règle aux fournisseurs.
- **Fait** : attribut `[MatriculeFiscalTunisien]` (dans `Models/MatriculeFiscal.cs`) sur `Fournisseur.MatriculeFiscale` et sur le champ du formulaire de création ; il s'applique à la création, à la modification et à l'import. Champ **facultatif** ; enregistré en majuscules. Exemples d'aide corrigés (l'ancien `1234567/A/M/000` n'avait que 2 lettres). Aucune migration (attribut de validation seulement). Tests dans l'application réelle et à l'import ; vérifié dans un navigateur sur PostgreSQL.
- **À savoir** : un fournisseur déjà en base avec un matricule à l'ancien format ne pourra plus être modifié tant que son matricule n'est pas corrigé (aucune donnée modifiée automatiquement). Même limite des doublons que pour les clients ; de plus, la création d'un fournisseur compare le matricule tel quel (inchangé).

### S18 – Encodage des fichiers et format des montants (branche `s18-encodage-culture`, créée depuis `main` après la fusion de la PR n°2)
- **Constat (intégration continue GitHub, 2026-12-21)** : la tâche « suite complète » échouait sur les 12 tests connus. 10 venaient de 29 fichiers `Pages/**/*.cshtml.cs` enregistrés en Windows-1252 : compilés sous Linux, leurs accents devenaient « � » dans les messages affichés (ex. « d�j� enti�rement couverte »). 2 venaient du format des montants dans les messages des services, qui dépendait de la culture du serveur (« 715.000 » sous Linux au lieu de « 715,000 »).
- **Fait** : les 29 fichiers sont convertis en UTF-8 (avec BOM), texte vérifié identique caractère par caractère ; une marque BOM en double retirée de `StockService.cs`. Nouveau test `EncodageSourcesTests` qui refuse tout fichier source qui ne serait pas en UTF-8. Montants des messages de `ReglementService`, `AvoirService` et `StockService` écrits au format français par `Helpers/FormatMontants.cs` (même culture fr-FR que les PDF), quelle que soit la culture du serveur. Suite complète : 892 réussis, **0 échec** ; PostgreSQL : 89 sur 89.
- **Reste à décider (constaté, non corrigé)** : l'application ne fixe aucune culture. Les vues affichent environ 80 montants avec `N2`/`N3` selon la culture du serveur : sous Linux (hébergeur), « 1,234.500 » au lieu de « 1 234,500 ». Les champs de saisie numériques (`type="number"`) envoient un point décimal, lu aujourd'hui avec la culture du serveur. Fixer une culture française pour tout le site corrigerait l'affichage mais doit s'accompagner d'une lecture des nombres saisis qui accepte le point et la virgule, sinon les saisies de prix seraient refusées. Observation liée, non vérifiée : un prix saisi avec une virgule enregistré à 0.

### S19 – Déploiement (2026-12-22)
- **Fait [V]** :
  - `Dockerfile` : publie l'application seule (avant : toute la solution, tests compris), port 8080, compte sans droits
    d'administration, fuseau horaire Africa/Tunis ; `.dockerignore` (ni `bin/`, ni `obj/`, ni secrets locaux, ni tests).
  - Clés de protection des données gardées en base (`DataProtectionKeys`) : un redéploiement ne déconnecte personne.
  - Logo de la société gardé en base (`LogoContenu`, `LogoTypeMime`), servi par `/logo-societe` aux utilisateurs connectés,
    contrôlé d'après son contenu (PNG ou JPG réels). Un ancien logo en fichier reste lu.
  - `Hebergement__Mandataire=true` : en-têtes X-Forwarded-For / X-Forwarded-Proto lus derrière l'hébergeur.
  - `INSTALLATION_JETON` : création du premier administrateur à distance ; un faux en-tête « 127.0.0.1 » n'ouvre pas la page.
  - Port imposé par la variable `PORT` ; contrôle de santé `/sante`.
  - Intégration continue : tâche `image-docker` (construction, base créée par les scripts SQL, démarrage, `/sante`).
  - Migrations `S19ClesProtectionDonnees` et `S19Deploiement`, script relu : `docs/migrations/S19-deploiement.sql`.
- **Vérifié dans le conteneur, sur une base jetable** : installation avec jeton, connexion, paramètres avec logo, article,
  facture directe, PDF (polices embarquées : aucun paquet système nécessaire). La validation de la facture a été refusée
  à juste titre (« Stock insuffisant ») : le stock ne peut entrer que par le cycle d'achat (S20).
- **Supposé [S]** : le comportement sur Render lui-même (non essayé ici).

### S20 – Cycle d'achat (2026-12-22, branche `s20-cycle-achat` créée depuis `s19-deploiement`)
- **Fait [V]** :
  - `AchatService` : seul point d'entrée des achats. Commande (brouillon → confirmée → partiellement reçue → reçue, ou
    annulée), bons de réception partiels, validation (entrée en stock), annulation (sortie « annulation de réception »,
    refusée si la marchandise a déjà été vendue). Verrou de ligne PostgreSQL : deux validations simultanées n'ajoutent le
    stock qu'une fois.
  - Montants au millime : prix saisi à 3 décimales, TVA figée par ligne depuis l'article, totaux par `CalculTotaux`,
    retenue à la source du fournisseur reprise du service existant.
  - Pages Commandes fournisseur et Bons de réception réécrites (listes paginées et filtrées, fiche, saisie en formulaire
    classique sans JSON). Les anciens scripts `goods-receipt-*.js` sont supprimés (plus utilisés).
  - Taux de TVA en paramètre : page « Paramètres > Taux de TVA » (administrateur). Les taux tunisiens 0, 7, 13 et 19 %
    sont déjà en base. La fiche article propose une liste au lieu d'un champ libre. Un taux désactivé reste valable pour les
    articles qui l'ont déjà. Tant qu'aucun taux n'est actif, l'ancienne règle (0 à 100, 2 décimales) s'applique.
  - Migration `S20CycleAchat` (TVA et quantité reçue par ligne de commande, lien ligne de réception → ligne de commande ;
    reprise : les lignes existantes prennent le taux de TVA de leur article). Script relu : `docs/migrations/S20-cycle-achat.sql`.
- **Vérifié** : tests (934 SQLite, 90 PostgreSQL), et parcours navigateur dans le conteneur Docker sur base jetable :
  fournisseur, commande 5 × 10,125 = 50,625, confirmation, réception 3 puis 2, stock 5, commande « Reçue », puis
  validation de la facture brouillon restée bloquée en S19 et PDF.
- **À valider par le comptable** : la valorisation du stock (champ CMUP) n'est calculée nulle part, ni avant ni après S20, et
  aucun écran ne l'affiche. Choix à faire : coût retenu à la réception (prix HT de la commande ?), traitement des
  annulations.

### S21 – Nettoyage (2026-12-22, branche `s21-nettoyage` créée depuis `s20-cycle-achat`)
- **Supprimé** (accord donné sur le plan d'audit) :
  - `Pages/Supplier/` (6 pages en double, hors menu, adresses françaises) ;
  - pages factices `Fournisseurs/Delete` (faux client), `Commande_Client/Delete` (faux client « Jean Dupont »),
    `Categories/Delete` et `Categories/Details` (liste en dur, suppression simulée). La suppression réelle se fait depuis
    chaque liste, comme avant.
  - modèle `Categorie` (non mappé en base), dossier `ViewModel/` (8 classes utilisées nulle part),
    `appsettings.Persistence.json` (reste SQL Server) ;
  - scripts et styles inutilisés : `supplier-create.js`, `fournisseur-form.js` (contenait du CSS cassé),
    `category-index.js`, `commande-form.js`, `supplier-create.css`, `Popup.css`, `goods-receipt-details.css`,
    `goods-receipt-index.css`.
- **Déplacé** dans `docs/archives/anciens-documents/` : `ARCHITECTURE.md`, `ARCHITECTURE1.md`, `EF-Migrations.md`,
  `LISEZMOI_Lot1.md` (décrivent SQL Server et l'état de 2026-10).
- **Corrigé [V]** :
  - la liste des fournisseurs utilisait le modèle C# du dossier `Supplier/`. Elle a maintenant le sien : l'ancien
    `Fournisseurs/Index.cshtml.cs`, jamais utilisé, est remplacé par ce code. Le test PostgreSQL de recherche visait le
    modèle mort ; il vise maintenant la vraie liste.
  - `Fournisseurs/Edit` appelait un script `supplier-form.js` inexistant (erreur 404) : appel retiré.
- **Ajouté** : vraie fiche fournisseur `Fournisseurs/Details/{id}` (identité, conditions, retenue, articles rattachés,
  commandes en cours, total reçu, dernières commandes et réceptions, bouton « Nouvelle commande »), liée depuis la liste.
- **Vérifié** : 944 tests SQLite, 90 PostgreSQL.

### S22 – Formats (2026-12-22, branche `s22-formats` créée depuis `s21-nettoyage`)
- **Cause [V]** : aucune culture n'était configurée. Sous Windows l'application prenait le français du poste ; dans le
  conteneur Linux, la culture neutre affichait « 2.00 », « ¤ », et refusait les nombres saisis avec une virgule
  (« The value '100.000' is not valid », déjà constaté).
- **Fait [V]** :
  - `Infrastructure/CultureFrancaise.cs` : français pour toutes les requêtes, quelle que soit la langue du navigateur ;
    nombres saisis acceptés avec virgule ou point (« 1 234,567 », « 1234.567 », « 1.234,5 ») ; une saisie ambiguë
    (« 1.234.567 ») est refusée ; messages de saisie en français.
  - Les champs numériques restent remplis avec un point (seul format accepté par le navigateur).
  - Montants à 3 décimales et « DT » : commandes client (liste, fiche, modification), fiche article (prix fournisseurs),
    modèles des commandes fournisseur, scripts des articles (ils formataient en euros, 2 décimales).
    Facture à l'écran : TVA et remise en « % », quantités sans zéros inutiles.
  - Test qui interdit le format monétaire de la culture (« C ») et les euros dans les vues, les scripts et les modèles.
- **Vérifié** : 961 tests SQLite, 90 PostgreSQL ; dans le conteneur : facture « 15,750 / 38,485 / 19 % », article saisi
  dans le navigateur enregistré à 3,125.

### S23 – Sécurité et robustesse (2026-12-22, branche `s23-securite-performance` créée depuis `s22-formats`)
- **Corrigé [V], failles confirmées par un test qui échouait avant** :
  - création de catégorie : un formulaire trafiqué pouvait imposer l'identifiant et créer en même temps des
    sous-catégories et des **articles** ;
  - création de client : même défaut (identifiant imposé, commandes glissées). Un nouvel objet ne reçoit plus que les
    champs saisis ; la création et la modification partagent la même liste de champs.
  - « Modifier une catégorie » plantait (erreur 500) pour toute catégorie jamais modifiée (trouvé en relisant les
    avertissements de compilation).
- **Ajouté** : pagination (25 par page, filtres conservés) des factures, bons de livraison et avoirs. Les utilisateurs ne
  sont pas paginés (quelques comptes).
- **Page d'erreur** réécrite en français, sans détails techniques ; message précis quand il suffit de recommencer
  (opération simultanée, fiche modifiée entre-temps : rien n'a été enregistré).
- **Vérifié, sans changement** :
  - accès aux Rapports : déjà réservé par rapport et par rôle (TVA et retenues : Admin ; ventes et balance : Admin et
    Vente ; stock : Admin et Stock), couvert par des tests. Le point de l'audit était erroné.
  - pages de modification (articles, fournisseurs, catégories, paramètres, clients) : elles recopient déjà les champs
    un par un.
- **Décision ouverte (non traitée, volontairement)** : la validation d'un BL ne change pas le statut de la commande client
  (choix documenté en S9 : le contrôle de quantité protège, le statut reste manuel). Faut-il passer la commande à
  « Livrée » quand tout est livré, et que faire en cas d'annulation d'un BL ?
- **Vérifié** : 971 tests SQLite, 90 PostgreSQL.

### S24 – Parcours de bout en bout (2026-12-22, branche `s24-parcours-final` créée depuis `s23-securite-performance`)
- **Méthode** : base PostgreSQL neuve construite avec les scripts SQL du dépôt, application dans son image Docker, navigateur
  piloté par script. Deux parcours (35 étapes : installation, paramètres, achat, vente complète jusqu'au règlement et à
  l'avoir, facture directe, facture mensuelle, annulation de BL, inventaire, rapports et exports Excel, utilisateurs),
  puis un robot qui ouvre tous les liens avec chacun des trois profils (Admin 68 écrans, Vente 35, Stock 29).
  Résultat final : aucune erreur serveur, aucune erreur JavaScript, aucun lien cassé ou refusé, stock juste à chaque étape.
- **Corrigé [V]** (chaque point a été constaté au parcours, puis couvert par un test) :
  - les **Paramètres** ne s'enregistraient pas depuis le navigateur : la validation du navigateur refusait « 19,00 »
    (affiché à la française) ; elle lit désormais les nombres comme le serveur (`wwwroot/js/validation-fr.js`) ;
  - **Supprimer** une catégorie depuis sa fiche menait à une page retirée en S21 (404) et le script de la fiche plantait à
    l'ouverture ;
  - listes paginées (commandes clients, clients, fournisseurs, mouvements) : à date ou nom égal, l'ordre était aléatoire,
    une ligne pouvait apparaître sur deux pages ou sur aucune ; l'identifiant départage désormais ;
  - noms techniques affichés (« Confirmee », « EnPreparation », « AjustementPositif », « Cheque », y compris dans le
    journal) : libellés français partout ;
  - une adresse inexistante affichait une page blanche : page « Page introuvable » en français (le code 404 est conservé) ;
  - la fiche facture affichait l'identifiant interne du BL au lieu de son numéro ; il est maintenant cliquable ;
  - l'**accueil** proposait à tous les profils les tuiles Fournisseurs et Réceptions (« Accès refusé » pour un vendeur), et
    la tuile « commandes d'achat » ouvrait les commandes clients : tuiles et compteurs selon le profil ;
  - les **icônes** venaient d'un site externe (cdnjs) : sans Internet ou derrière un pare-feu, elles disparaissaient. La
    police Font Awesome Free 6.5.1 est livrée avec l'application (licence dans `wwwroot/lib/fontawesome`) ; la police
    Google d'une page est remplacée par la police système ;
  - barre de navigation : elle débordait entre 992 et 1440 px (bouton Déconnexion hors écran) ; repliée sous 1200 px,
    titre de l'accueil illisible corrigé ; exemples de saisie français remplacés par des exemples tunisiens.
- **Reste à faire (repéré, non traité, sans risque fonctionnel)** : plusieurs feuilles de style propres à une page
  (articles, fournisseurs, commandes, catégories) sont chargées sur toutes les pages par le gabarit commun et redéfinissent
  les boutons partout. Les retirer demande de revoir chaque écran ; la barre de navigation en est protégée.
- **Vérifié** : 992 tests SQLite, 90 PostgreSQL, parcours navigateur et robot ci-dessus.

### S25 – Hébergement Render (2026-12-22, branche `s25-render` créée depuis `main`)
- **Choix de l'utilisateur** : offres gratuites (démonstration), tables créées au premier démarrage.
- **Ajouté** : `render.yaml` (Blueprint, comme DictaDevis) : service web Docker et base PostgreSQL 16 à Francfort, contrôle
  de santé `/sante`, jeton d'installation généré par Render, base fermée à Internet.
- **Ajouté** : lecture de l'adresse de base au format Render (`postgresql://…`) et initialisation d'une base **vide** avec les
  scripts relus du dépôt (les mêmes que l'intégration continue), embarqués dans l'application. Une base qui contient déjà
  des tables n'est jamais modifiée : les migrations suivantes restent manuelles.
- **Corrigé [V]** pendant la simulation : la première écriture après l'initialisation échouait (« type Citext absent ») ;
  le test a été renforcé pour le reproduire avant la correction. Le `Dockerfile` copie désormais les scripts SQL.
- **Vérifié** : base PostgreSQL vide, image Docker, adresse au format Render : tables créées, redémarrage sans rien
  rejouer, parcours navigateur (35 étapes) et robot (68 écrans) sans erreur.
- **Supposé (non vérifiable ici, aucun accès au compte Render)** : acceptation du Blueprint par Render, extension `citext`
  et collation ICU `fr-TN` disponibles sur la base Render.

### S26 – Design et ergonomie (2026-12-23, branche `s26-design` créée depuis `main`)
- **Demande** : ranger les feuilles de style et donner à l'application un rendu professionnel, moderne et facile à utiliser.
- **Feuilles de style rangées** : une seule feuille, `wwwroot/css/app.css`, remplace les 16 feuilles de `wwwroot/css`
  et `_Layout.cshtml.css`, **supprimées** (elles se contredisaient et redéfinissaient les boutons sur toutes les pages).
  Aucune page ne les référence plus (contrôlé par un test).
- **Gabarit** : menu latéral regroupé par métier (Ventes, Achats, Stock, Pilotage, Administration), filtré selon le profil,
  page courante signalée ; sur téléphone, menu repliable (bouton, voile, touche Échap). Pages de connexion et d'installation
  sur une carte centrée.
- **Système de design** : police IBM Plex Sans livrée avec l'application (licence OFL dans `wwwroot/lib/ibm-plex-sans`),
  palette bleu faïence, tableaux à chiffres alignés, statuts à pastille dans les listes, « cachet » de statut et bloc de
  totaux sur les fiches de documents (commande, BL, facture, avoir, commande fournisseur, bon de réception).
- **Pages refaites** : accueil (circuits de vente et d'achat), listes et fiches clients, fournisseurs, articles,
  catégories, commandes clients (onglets par statut, dont « Confirmées » ajouté), factures ; formulaires harmonisés.
  Les autres pages Bootstrap prennent le même rendu par la feuille commune.
- **Corrigé [V]** : les commandes **confirmées** s'affichaient « Inconnu » dans la liste ; le bouton **Supprimer** de la liste
  des catégories ne faisait rien (il envoie maintenant la suppression, que le serveur refuse toujours si la catégorie contient
  des articles ou des sous-catégories) ; la colonne « Paiement » de la liste des factures n'avait pas d'en-tête.
- **Retiré** : la colonne « Marque » de la liste des articles (la marque est affichée sous la désignation).
- **Vérifié** : 1010 tests SQLite (14 nouveaux), 92 PostgreSQL, parcours navigateur (35 étapes) et robots (134 écrans,
  3 profils) sans erreur ; captures à 390, 1024 et 1440 px.
- **Limite connue** : sur téléphone, les grands tableaux défilent horizontalement.

### S27 – Devis (2026-12-23, branche `s27-devis` créée depuis `main`)
- **Constat [V]** : le modèle, les tables (`Devis`, `LigneDevis`, déjà dans la base PostgreSQL initiale) et un service existaient,
  sans aucun écran. **Aucune migration** n'est nécessaire.
- **Ajouté** : menu « Devis » (profils Admin et Vente), liste par statut avec recherche, saisie client ou prospect avec lignes
  (prix et remise modifiables, TVA reprise de l'article), fiche avec cachet, PDF (« Valable jusqu'au », conditions imprimées),
  versions, transformation en commande client, lien « Issue du devis » sur la commande, étape Devis sur l'accueil.
- **Cycle** : Brouillon → Envoyé → Accepté / Refusé ; un devis envoyé dont la date est passée devient Expiré ; Envoyé, Refusé ou
  Expiré → nouvelle version (même numéro, « -V2 »). Accepté et Refusé sont aussi possibles depuis le brouillon (devis remis en main
  propre).
- **Corrigé [V] dans le service existant** : TVA calculée ligne par ligne au lieu de la règle unique (par taux) ; taux de TVA non
  recopié sur les lignes de la commande créée (commande à 0 % de TVA) ; totaux de la commande non recalculés.
- **Changé** : un prospect n'est plus transformé en fiche client automatiquement (la fiche exige matricule et adresse valides) :
  bouton « Créer la fiche client du prospect » (formulaire prérempli), puis retour au devis, client présélectionné.
- **Règle reprise de la commande** : un même article ne peut figurer que sur une ligne (constaté au parcours navigateur sur
  PostgreSQL : la commande refusait le doublon).
- **Supposé, à confirmer** : un devis n'est pas un document fiscal ; il est affiché et imprimé hors FODEC et timbre (mention
  imprimée). La remise d'une ligne de devis est reportée dans le prix unitaire de la commande (la commande n'a pas de remise).
- **Vérifié** : 1025 tests SQLite (15 nouveaux), 93 PostgreSQL (1 nouveau), parcours navigateur du devis (client et prospect).

### S28 – Envoi des documents par e-mail (2026-12-23, branche `s28-courriel` créée depuis `s27-devis`)
- **Ajouté** : bouton « Envoyer par e-mail » sur une facture validée, un avoir validé et un devis (sauf version remplacée) :
  page d'envoi avec destinataire (e-mail du client ou du prospect), copie, objet et message préremplis et modifiables, PDF joint.
  Un devis en brouillon envoyé passe à « Envoyé ». Chaque envoi est noté au journal des actions.
- **Réglages** : variables d'environnement `Courriel__…` (serveur SMTP, port, sécurité, compte, expéditeur), jamais dans le
  dépôt ni en base ; état affiché dans Paramètres de la société ; notice `docs/exploitation/courriel.md`. **Aucune migration.**
- **Dépendance ajoutée** : MailKit 5.2.0 (envoi SMTP).
- **Vérifié** : 7 tests du service (faux serveur), 2 tests de pages, envoi réel vers un serveur SMTP local de test (devis et
  facture reçus, PDF joints), 1034 tests SQLite, 93 PostgreSQL.
- **Non vérifiable ici** : l'envoi par le serveur de messagerie réel de l'utilisateur (information manquante : son fournisseur
  et ses identifiants SMTP, à saisir sur Render).

### S29 – Relances des impayés (2026-12-23, branche `s29-relances` créée depuis `s28-courriel`)
- **Ajouté** : menu Ventes → « Relances » : clients ayant au moins une facture validée échue et non soldée (même calcul que
  l'échéancier), triés du plus ancien retard ; date de la dernière relance et nombre de relances.
- Fiche de relance d'un client : factures en retard, texte prérempli modifiable, **lettre PDF**, **e-mail** (lettre et
  factures jointes, via S28) ou **appel noté** avec compte rendu ; historique des relances.
- Les relances sont enregistrées dans le **journal des actions** (action « Relance ») : **aucune migration**.
- **Non fait, volontairement** : pénalités ou intérêts de retard, relances automatiques programmées (règle à confirmer avec
  le comptable : information manquante).
- **Vérifié** : 4 tests du service, 1 test d'accès, parcours navigateur (lettre PDF, e-mail reçu par un serveur SMTP local
  avec lettre et facture jointes, appel noté, historique), 1039 tests SQLite, 93 PostgreSQL.

### S30 – Inventaire (2026-12-23, branche `s30-inventaire` créée depuis `s29-relances`)
- **Ajouté** : menu Stock → « Inventaire » : feuille de comptage PDF (avec ou sans stock théorique), saisie des quantités
  comptées (tout le stock ou une catégorie), recherche par référence / désignation / code-barres (douchette : Entrée
  place le curseur sur la quantité), écarts et valeur calculés à l'écran, saisie gardée dans le navigateur jusqu'à la validation.
- **Validation** : chaque écart devient un ajustement positif ou négatif numéroté `INV-AAAA-NNNNN`, en une transaction ;
  les articles non comptés ne sont pas touchés ; si un stock a changé pendant le comptage, rien n'est validé et les lignes
  concernées sont signalées. Journal des actions. Historique et détail des inventaires.
- **Aucune migration** : l'inventaire validé est retrouvé par ses mouvements (source « Inventaire », référence = numéro).
- **Supposé** : la valeur des écarts utilise le prix d'achat HT de la fiche (le CMUP n'est pas calculé dans l'application).
  Règle de valorisation du stock à confirmer avec le comptable.
- **Vérifié** : 8 tests du service, 1 test HTTP, 1 test PostgreSQL, parcours navigateur (douchette, brouillon repris après
  rechargement, feuille PDF, validation, mouvement créé), 1048 tests SQLite, 94 PostgreSQL.

### S31 – Design : pages secondaires, mobile, accueil (2026-12-23, branche `s31-design` créée depuis `s30-inventaire`)
- **Gabarit** : les 29 pages restées à l'ancien style (avoirs, BL, commandes, factures directes et mensuelles, règlements,
  échéancier, fournisseurs, réceptions, import, journal, paramètres, taux de TVA, rapports, stock, utilisateurs) ont l'en-tête
  et les tableaux du système S26. Pages laissées telles quelles : connexion, installation, erreur, accès refusé, confidentialité.
- **Téléphone** : sous 768 px, les tableaux de liste s'affichent en fiches (chaque valeur précédée du titre de sa colonne).
  Les tableaux de saisie restent des tableaux.
- **Accueil** : indicateurs facturé HT du mois, impayés en retard (vers Relances), devis en attente, articles à
  réapprovisionner ; graphique du facturé HT des 6 derniers mois (factures validées moins avoirs validés, comme le rapport des
  ventes), avec infobulle par mois et tableau des chiffres.
- **Corrigé** : la page d'envoi par e-mail montrait à un vendeur un lien vers les Paramètres (accès refusé) : réservé à l'administrateur.
- **Vérifié** : 1048 tests SQLite, robots de navigation (86 écrans administrateur, 51 vente, 31 stock : aucune erreur), 50 captures relues.

### S32 – Recherche globale et saisie rapide (2026-12-23, branche `s32-recherche` créée depuis `s31-design`)
- **Recherche globale** : champ en haut du menu (touche « / » pour y aller) et page Recherche : clients, devis, commandes,
  BL, factures, avoirs pour les profils Admin et Vente ; articles, fournisseurs, commandes fournisseur, réceptions pour Admin et
  Stock. Un numéro de document, un code-barres, une référence ou un code client trouvé tel quel ouvre directement sa fiche.
- **Saisie rapide des lignes** (devis, facture directe, brouillon de facture, commande fournisseur) : code-barres, référence ou
  début de désignation puis Entrée ; un article déjà présent voit sa quantité augmenter de 1 ; les scans enchaînés d'une
  douchette sont traités dans l'ordre. Les commandes clients (fenêtre d'ajout existante) ne sont pas concernées.
- **Limite connue** : la recherche distingue les accents (« zephyr » ne trouve pas « Zéphyr »).
- **Vérifié** : 3 tests HTTP (droits par profil, ouverture directe, liste des articles actifs), parcours navigateur sur les
  trois formulaires (3 scans d'affilée = quantité 3, code inconnu signalé), 1051 tests SQLite, 94 PostgreSQL.

### S33 – Mot de passe oublié et exports Excel (2026-12-23, branche `s33-compte-exports` créée depuis `s32-recherche`)
- **Mot de passe oublié** : lien sur la page de connexion ; e-mail avec un lien valable une heure et une seule fois ;
  même réponse que le compte existe ou non ; rien pour un compte désactivé ; un e-mail au plus toutes les 5 minutes par compte ;
  lien construit sur l'adresse publique configurée (`Courriel__AdresseApplication`, ou `RENDER_EXTERNAL_URL` sur Render) ;
  un blocage temporaire (trop d'essais) est levé après le changement. Journal des actions. Sans envoi d'e-mails configuré,
  la page renvoie vers l'administrateur.
- **Exports Excel** des listes Clients, Articles et Factures (bouton « Exporter (Excel) ») : mêmes filtres et même tri que
  l'écran, toutes pages, 50 000 lignes au plus. Les textes restent du texte (une désignation commençant par « = » n'est pas une formule).
- **Aucune migration.**
- **Vérifié** : 3 tests HTTP du mot de passe oublié (lien unique, adresse inconnue, non configuré), 2 tests des exports
  (filtres, droits, pas de formule), parcours navigateur réel (e-mail reçu par un serveur SMTP local, nouveau mot de passe,
  connexion, 3 fichiers Excel ouverts), 1056 tests SQLite, 94 PostgreSQL.

### S34 – Tarifs et remises des grossistes (2026-12-23, branche `s34-tarifs` créée depuis `main`)
- **Remise du client appliquée** : la « remise par défaut » de la fiche client existait mais n'était utilisée nulle part [V].
  Elle est maintenant proposée sur ses devis (remise de ligne), ses commandes (remise globale, nouveau champ, modifiable) et
  ses factures directes. La remise de la commande suit jusqu'à la facture (circuit existant).
- **Grilles tarifaires** (désactivées par défaut) : « Revendeurs », « Demi-gros »… Chaque grille a une remise sur le prix de
  vente et, si besoin, un prix propre par article. Un client est rattaché à une grille depuis sa fiche (administrateur).
- **Prix dégressifs** (désactivés par défaut) : à partir de N pièces, prix HT plus bas, pour tous les clients.
- **Règle unique** (`Services/TarifService`) : prix de vente → prix de grille → palier dégressif s'il est plus bas ;
  la remise du client s'ajoute sur le document. Le navigateur préremplit, le serveur recalcule toujours (le prix posté
  d'une commande est ignoré ; sur un devis, le prix reste modifiable comme avant).
- **Remise maximale d'un vendeur** (paramètre, 100 % = aucune limite) : au-delà, refus sur devis, commande et fiche
  client ; la remise déjà accordée au client par un administrateur reste utilisable.
- Écrans : « Administration > Tarifs et remises », bloc « Tarifs et remises » des Paramètres, bloc « Conditions
  commerciales » ajouté à la création d'un client, grille affichée sur la fiche, brut et remise affichés sur la commande.
- **Migration `S34Tarifs`** : tables `GrillesTarifaires`, `PrixGrilles`, `PrixDegressifs`, colonne `Clients.GrilleTarifaireId`,
  4 réglages dans `ParametresSociete` (pour une société déjà paramétrée : remise client appliquée, aucune limite de remise,
  grilles et paliers désactivés → **aucun prix ne change tant qu'on n'active rien**, sauf la remise client si elle était
  renseignée). Script relu : `docs/migrations/S34-tarifs.sql`.
  - Base vide (premier démarrage sur Render) : appliqué automatiquement avec les autres scripts.
  - **Base déjà remplie : à appliquer à la main AVANT de déployer cette version** (sauvegarde, puis `psql … -f
    docs/migrations/S34-tarifs.sql`), sinon l'application ne trouve pas les nouvelles colonnes. Jamais sans accord.
- **Supposé, à confirmer** : remise du client et prix de grille se cumulent (mettre la remise du client à 0 pour un client
  qui n'a que sa grille) ; le palier dégressif ne s'applique que s'il est plus avantageux que le prix de grille.
- **Vérifié** : 10 tests (règle de prix, facture directe, commande, plafond vendeur, droits), 1 test PostgreSQL (tarif,
  unicité des prix, grille utilisée non supprimable), scripts SQL = modèle (test existant), 1066 tests SQLite, 95 PostgreSQL ;
  parcours navigateur réel (grille 14,000 au lieu de 15,750, palier 13,500 dès 5 pièces, remise client 3 % proposée,
  montants affichés = montants enregistrés, remise de 20 % refusée au vendeur) ; robots 86 et 49 écrans sans problème.

### S35 – Plafond de crédit et portefeuille des chèques et traites (2026-12-23, branche `s35-credit` créée depuis `s34-tarifs`)
- **Encours client** (`Services/EncoursService`) = reste à payer des factures validées + BL validés pas encore facturés
  (TTC estimé) + chèques et traites reçus pas encore encaissés (réglage) + reste à livrer des commandes en cours (réglage).
  Affiché sur la fiche client (avec le détail et le crédit encore autorisé) et dès le choix du client dans une commande.
- **Plafond de crédit** : le champ « Plafond de crédit » de la fiche client existait sans effet [V] ; il est maintenant
  contrôlé à la création d'une commande et quand une commande augmente. Réglage « Contrôle du plafond » : aucun,
  avertir (par défaut) ou bloquer. En blocage, seul un administrateur peut passer outre (case à cocher, noté au journal).
  Plafond 0 = pas de plafond.
- **Portefeuille des chèques et traites** (« Ventes > Chèques et traites ») : tout chèque ou traite saisi entre « en
  portefeuille » avec son échéance (nouveau champ du règlement ; vide = date du règlement). Onglets En portefeuille /
  Remis / Encaissés / Impayés, indicateurs, filtre « arrivés à échéance ». Remise en banque groupée avec bordereau
  numéroté `REM-AAAA-NNNNN` et PDF, encaissement groupé, impayé (le règlement est annulé et la facture redevient due :
  règle existante). Remise et encaissement notés au journal.
- **Correction** : une commande renvoyée en erreur (remise refusée, plafond…) perdait ses lignes ; elles sont gardées.
- **Migration `S35Credit`** : 6 colonnes dans `Reglements` (échéance, état, remise, encaissement), 3 réglages dans
  `ParametresSociete`, 2 index. Script relu : `docs/migrations/S35-credit.sql`. Pour une société déjà paramétrée : contrôle
  « avertir », effets et commandes comptés. **Les chèques et traites déjà saisis restent « non suivis »** (pas d'état) :
  on ne suppose pas qu'ils sont encaissés ; ils n'entrent ni dans le portefeuille ni dans l'encours.
  - Base vide : appliqué automatiquement. **Base déjà remplie : à appliquer à la main AVANT de déployer** (sauvegarde,
    puis `psql … -f docs/migrations/S35-credit.sql`, après S34). Jamais sans accord.
- **Supposé, à confirmer** : les commandes non livrées comptent dans l'encours (réglage désactivable) ; un chèque compte
  dans l'encours jusqu'à son encaissement (réglage) ; le contrôle se fait à la commande, pas au BL ni à la facture directe.
- **Vérifié** : 7 tests (encours, réglages, avertir/bloquer/passer outre, cycle portefeuille → banque → encaissé,
  impayé, droits), scripts SQL = modèle, 1073 tests SQLite, 95 PostgreSQL ; parcours navigateur réel (échéance visible
  seulement pour chèque et traite, bordereau REM-2026-00002 en PDF, encaissement, impayé qui rouvre la facture, commande
  bloquée pour le vendeur, forcée par l'administrateur avec trace au journal) ; robots 95 et 58 écrans sans problème.

### S36 – Achats complets (2026-12-23, branche `s36-achats` créée depuis `s35-credit`)
- **Factures fournisseurs** (« Achats > Factures fournisseurs », rôles Stock et Admin) : une facture reprend un ou plusieurs
  bons de réception validés du fournisseur, qui passent « Liquidé » (statut qui existait sans être utilisé [V]) et ne
  peuvent plus être annulés. Montants = somme des bons (+ timbre fiscal, case à cocher), retenue à la source reprise des
  bons, net à payer. Le total imprimé sur la facture papier se saisit pour contrôle : l'écart est signalé avant et après
  l'enregistrement. Un même n° de facture ne peut pas être saisi deux fois pour un fournisseur. Échéance = date + délai de
  paiement du fournisseur (modifiable). Numérotation interne `FF-AAAA-NNNNN`. Annulation (motif, sans paiement actif) :
  les bons redeviennent à facturer.
- **Paiements fournisseurs** : plusieurs paiements par facture (espèces, chèque, virement, carte, traite avec échéance),
  annulables avec motif. Liste « À payer » par échéance, indicateurs (total dû, échu, à payer sous 7 jours, bons à
  facturer), reste à payer sur la fiche fournisseur. Tout est noté au journal.
- **Coût de revient et coût moyen pondéré** : le champ CMUP de l'article existait sans être calculé [V]. À la validation
  d'une réception, des **frais d'approche** HT (transport, transit, douane) peuvent être saisis ; ils sont répartis sur les
  lignes au prorata du montant HT → coût de revient unitaire, affiché sur le bon. Le CMUP est recalculé à chaque
  réception ; chaque mouvement de stock porte désormais son coût (entrée : coût de revient ; autres : CMUP du moment).
  Réglage (désactivé par défaut) : le prix d'achat de la fiche article prend le dernier coût de revient.
- **Réapprovisionnement** : la page « À réapprovisionner » propose une quantité par article (stock maximum, à défaut
  2 × stock minimum, moins le stock et ce qui est déjà commandé), au prix de gros du fournisseur habituel, groupée par
  fournisseur ; un clic crée une commande fournisseur brouillon par fournisseur (à vérifier puis confirmer).
- **Migration `S36Achats`** : tables `FacturesAchat`, `PaiementsFournisseur`, colonnes `BonsReception.FraisApproche`,
  `BonsReception.FactureAchatId`, `LignesBonReception.CoutRevientUnitaire`, 1 réglage. Aucune donnée existante modifiée.
  Script relu : `docs/migrations/S36-achats.sql`. **Base déjà remplie : à appliquer à la main AVANT de déployer**
  (après S34 et S35). Jamais sans accord.
- **Supposé, à confirmer** : article jamais valorisé → son prix d'achat de fiche sert de coût de départ du CMUP ; les
  frais d'approche sont répartis au prorata de la valeur (pas du poids ni du volume) ; les frais sont saisis en DT HT
  (la conversion des achats en devises reste celle de la fiche article : **information manquante** sur la façon dont les
  importateurs veulent saisir le cours, à voir avec le comptable) ; les factures fournisseurs sont gérées par les rôles
  Stock et Admin (pas Vente).
- **Vérifié** : 7 tests (répartition des frais, CMUP, facture multi-bons, doublon, paiements, annulations, retenue,
  réapprovisionnement, droits), 1 test PostgreSQL (facture, paiement, n° insensible à la casse, version de ligne),
  1079 tests SQLite, 96 PostgreSQL ; parcours navigateur réel (réapprovisionnement → commande CF-2026-00002 → réception
  avec 12,500 DT de frais → coût 100,625 et CMUP 70,583 vérifiés en base → facture FF-2026-00001 avec contrôle d'écart →
  virement puis traite → « Payée ») ; robots 105, 58 et 41 écrans sans problème.

### S37 – Dépôts et conditionnements (2026-12-23, branche `s37-depots` créée depuis `s36-achats`)
- **Plusieurs dépôts** (réglage « Gérer plusieurs dépôts », désactivé par défaut ; page « Stock > Dépôts », rôles Stock et
  Admin) : création / modification / désactivation des dépôts (un dépôt qui contient encore de la marchandise, ou le
  dépôt principal, ne peut pas être désactivé). Le stock total d'un article (`Article.Quantite`) reste la référence et
  vaut toujours la somme de ses dépôts. Tout ce qui n'a pas de dépôt choisi va au **dépôt principal** (créé par la
  migration, n° 1) : le stock existant y est, sans aucune écriture en base (la ligne d'un article dans le dépôt
  principal est créée au premier mouvement avec le stock qui n'est dans aucun autre dépôt).
- **Choix du dépôt** (seulement si le réglage est actif) : validation d'un bon de réception, validation d'un bon de
  livraison, mouvement manuel sur la fiche article, inventaire (le théorique devient le stock du dépôt et les
  ajustements portent sur lui). Les annulations de réception et de livraison reprennent le dépôt d'origine. Une sortie
  est refusée si le dépôt n'a pas assez, même si le stock total suffit. Factures directes et retours d'avoirs : dépôt
  principal. Chaque mouvement de stock porte son dépôt. La fiche article affiche la répartition par dépôt.
- **Transferts** entre dépôts (n° `TR-AAAA-NNNNN`, plusieurs articles, commentaire, auteur, journal) : le stock total ne
  change pas. Deux opérations simultanées sur le même dépôt sont détectées (version de ligne) et l'utilisateur voit le
  message habituel « le stock a changé ».
- **Conditionnement au carton** : champ « Pièces par carton » sur l'article ; réglage « Saisir les quantités en cartons ».
  Sur les commandes clients, devis et commandes fournisseurs, une petite case « Cartons » apparaît sous la quantité pour
  les articles concernés : 2 cartons de 12 → 24 pièces, et la quantité saisie s'affiche « soit 2 cartons + 3 pièces ».
  Le stock, les prix et les documents restent **à la pièce** (votre réponse : « plutôt à la pièce »).
- **Migration `S37Depots`** : tables `Depots` (+ le dépôt principal), `StocksDepot`, `TransfertsStock`, `LignesTransfert`,
  colonnes `Articles.PiecesParCarton`, `MouvementsStock.DepotId`, `BonsReception.DepotId`, `BonsLivraison.DepotId`,
  2 réglages. Aucune donnée existante modifiée. Script relu : `docs/migrations/S37-depots.sql`. **Base déjà remplie : à
  appliquer à la main AVANT de déployer** (après S34, S35, S36). Jamais sans accord.
- **Supposé, à confirmer** : facture directe (sans BL) et retour d'avoir → dépôt principal ; prix toujours à la pièce
  (pas de prix au carton) ; un transfert est immédiat (pas d'état « en transit ») ; les lots et dates de péremption ne
  sont **pas** gérés (non demandé : à confirmer si certains clients en ont besoin, alimentaire ou pharmacie par exemple).
- **Vérifié** : 11 tests (stock d'avant les dépôts, sortie refusée par dépôt, transfert, inventaire par dépôt,
  annulation de réception, désactivation, affichage en cartons, réglage), 1 test PostgreSQL (dépôt principal de la
  migration, transfert, unicité rendue en conflit), 1 test de droits, 1091 tests SQLite, 97 PostgreSQL (dont le test de
  concurrence S6c, qui a révélé puis confirmé la correction du conflit simultané) ; parcours navigateur réel (réglages →
  dépôt « Entrepôt Sfax » → transfert TR-2026-00001 de 5 pièces → transfert trop grand refusé avec le stock du dépôt →
  12 pièces par carton → commande : 2 cartons = 24, 27 = « 2 cartons + 3 pièces » → inventaire de Sfax : théorique 5 →
  BL validé depuis Sfax : Sfax 4, principal 25, total 29 vérifiés en base) ; robots sans problème.

### S38 – Préparation, tournées et livreurs (2026-12-23, branche `s38-livraisons` créée depuis `s37-depots`)
- **Bon de préparation** (bouton sur chaque BL) : articles à prélever triés par **emplacement** (nouveau champ article,
  ex. « A-03-2 »), avec cases à cocher, quantités en pièces et en cartons, visas « préparé par / contrôlé par ».
- **Tournées** (réglage « Organiser les livraisons en tournées », désactivé par défaut ; menu « Livraisons », rôles
  Admin, Vente et Stock) : les BL validés à livrer se regroupent en tournée (n° `TOU-AAAA-NNNNN`, date, livreur,
  véhicule repris du livreur, commentaire). Ordre de passage modifiable, ajout / retrait de BL, **feuille de chargement**
  (total par article pour le camion) et **feuille de route** (arrêts, adresse, téléphone, pièces, montant, case
  signature) en PDF. Départ, puis pour chaque BL « Livré » (réceptionnaire, somme remise au livreur et mode) ou
  « Non livré » (motif obligatoire). Au retour, la tournée ne se termine que si chaque BL a un résultat ; le total à
  remettre par mode (espèces, chèques, traites) est affiché. Un BL non livré redevient « à livrer » pour une prochaine
  tournée. Un BL dans une tournée ouverte, ou déjà livré, ne peut pas être annulé.
- **Livreurs** et **rôle « Livreur »** : un livreur peut être relié à un compte utilisateur du nouveau rôle. Ce compte
  arrive directement sur « Mes livraisons » (page faite pour le téléphone : appeler, itinéraire, articles, Livré / Non
  livré) et ne voit **que ses tournées**, aucune autre page. Tout est noté au journal.
- **Les BL validés avant S38 ne sont pas « à livrer »** (suivi vide, aucune écriture en base) ; tout BL validé depuis
  commence à « À livrer ». Les livraisons ne touchent ni au stock (sorti à la validation du BL) ni à la comptabilité.
- **Migration `S38Livraisons`** : tables `Livreurs`, `Tournees`, colonnes de suivi sur `BonsLivraison`,
  `Articles.Emplacement`, 1 réglage. Aucune donnée existante modifiée. Script : `docs/migrations/S38-livraisons.sql`.
  **Base remplie : à appliquer à la main AVANT de déployer** (après S34 → S37). Jamais sans accord.
- **Supposé, à confirmer** : l'argent remis au livreur est noté pour contrôler la caisse au retour, mais le règlement
  reste à saisir sur la facture (pas de règlement automatique, car un BL n'est pas toujours facturé) ; les tournées sont
  organisées par Admin, Vente et Stock ; pas de géolocalisation ni de photo de signature (le lien « Itinéraire » ouvre
  Google Maps sur l'adresse du client).
- **Vérifié** : 7 tests (bons à livrer, BL validé, tournée complète, double affectation, droits du livreur, annulation
  refusée, PDF et chargement), 2 tests de droits HTTP (redirection du livreur, refus partout ailleurs), 1 test
  PostgreSQL, 1100 tests SQLite, 98 PostgreSQL ; parcours navigateur réel (compte livreur → fiche livreur → 2 BL
  validés → bon de préparation → tournée TOU-2026-00001, ordre inversé, chargement et feuille de route en PDF → départ →
  le livreur sur iPhone : Livré avec 20,5 DT espèces, Non livré « Magasin fermé », /Factures refusé → retour → le BL non
  livré revient à livrer) ; robots sans problème.

### S39 – Pilotage : marges, commissions, produits dormants (2026-12-23, branche `s39-pilotage` créée depuis `s38-livraisons`)
- **Coût figé à la validation** : chaque ligne de facture garde le coût moyen pondéré de l'article au moment de la
  validation (`LignesFacture.CoutUnitaire`), et la facture garde le commercial du client (`Factures.CommercialId`).
- **Marges** (« Pilotage > Marges », administrateur seulement) : sur une période, par article, client, catégorie ou
  commercial : quantité, CA HT net (remise globale déduite, avoirs validés déduits), coût des ventes (un avoir avec
  retour en stock rend son coût), marge et taux ; export Excel. Factures d'avant S39 : coût moyen actuel de l'article,
  marqué « * estimé ».
- **Commerciaux et commissions** (administrateur) : fiche commercial (nom, téléphone, taux de commission), attribution
  sur la fiche client, tableau de la période : facturé HT, avoirs, encaissé HT, taux, commission. Réglage : commission sur
  le **facturé** (avoirs déduits, par défaut) ou sur l'**encaissé** (règlements non annulés ni impayés, retenue comprise,
  ramenés au HT).
- **Produits dormants** (« Stock > Produits dormants », rôles Stock et Admin) : articles en stock sans aucune vente (facture
  directe ou BL) depuis N jours (réglage, 90 par défaut), triés par valeur immobilisée au coût.
- **Migration `S39Pilotage`** : table `Commerciaux`, colonnes `Clients.CommercialId`, `Factures.CommercialId`,
  `LignesFacture.CoutUnitaire`, 2 réglages (le délai « dormant » vaut 90 pour la société déjà enregistrée). Aucune donnée
  existante modifiée. Script : `docs/migrations/S39-pilotage.sql`. **Base remplie : à la main AVANT de déployer** (après
  S34 → S38). Jamais sans accord.
- **Supposé, à confirmer** : la marge se calcule au coût moyen pondéré (pas au dernier prix d'achat) ; pour une facture
  issue d'un BL, le coût est celui du jour de la facture (pas du BL) ; les factures d'avant S39 sont attribuées au
  commercial **actuel** du client ; la commission est un pourcentage unique par commercial (pas de barème par article ni
  d'objectif) ; marges et commissions sont réservées à l'administrateur.
- **Vérifié** : 5 tests (coût et commercial figés, marge avec avoir et retour, coût estimé, commission facturé puis
  encaissé, dormants), 1 test de droits, 1106 tests SQLite, 98 PostgreSQL ; parcours navigateur réel (commercial Karim à
  2,5 % → attribué au client → marges par article et par client, export Excel → commission 1,575 DT sur 63,000 DT net) ;
  robots 117, 61 et 47 écrans sans problème. Correction au passage : un test S35 dépendait de l'ordre d'exécution
  (licence QuestPDF), il passe désormais seul.

### S40 – Application terrain des commerciaux et portail des clients revendeurs (2026-12-23, branche `s40-terrain-portail` créée depuis `s39-pilotage`)
- **Deux nouveaux rôles** : « Commercial » (commercial sur le terrain) et « Client » (revendeur). **Sécurité renforcée** :
  toute page sans règle propre (accueil, recherche, rapports…) est désormais réservée aux rôles internes (Admin, Vente,
  Stock) ; un livreur, un commercial ou un client n'ouvre que son espace. Après connexion, chacun arrive sur son espace ;
  la page « Accès refusé » le renvoie au bon endroit.
- **Terrain** (« Mes clients », pensé pour le téléphone) : le commercial relié à sa fiche (Pilotage > Commerciaux, champ
  « Compte ») ne voit **que ses clients** (encours, commandes en attente, bouton d'appel). Fiche client : reste à payer,
  échu, crédit disponible, factures à payer, dernières commandes, et **prise de commande** (recherche, +/−, « +1 carton »,
  total estimé). Admin et ventes voient tous les clients.
- **Portail client** (réglage « Ouvrir le portail aux clients », fermé par défaut) : l'administrateur relie un compte
  « Client » à sa fiche (Utilisateurs > Accès au portail). Le client voit son solde, ses factures à payer et réglées
  (PDF), ses commandes, et **commande en ligne** à ses prix. Il ne voit jamais les autres clients (404).
- **Mêmes règles qu'au bureau** : prix recalculés par le serveur (tarif, grille, prix dégressifs, remise du client ; le prix
  envoyé par le téléphone est ignoré), stock contrôlé sans réservation, plafond de crédit (en mode blocage : refus, seul un
  administrateur passe outre depuis le bureau). La commande arrive **« En attente »** avec une étiquette « Commercial
  terrain » ou « Portail client » ; le bureau la confirme comme d'habitude. Chaque commande est notée au journal.
- **Migration `S40TerrainPortail`** : colonnes `Clients.UtilisateurPortailId` (unique), `CommandesClient.Origine` (0 =
  bureau pour l'existant), réglage `PortailClientsActif` (faux). Aucune donnée existante modifiée. Script :
  `docs/migrations/S40-terrain-portail.sql`. **Base remplie : à la main AVANT de déployer** (après S34 → S39). Jamais
  sans accord.
- **Supposé, à confirmer** : le commercial ne voit pas les prix d'achat ni les marges ; il ne peut ni modifier la remise ni
  passer outre le plafond ; la disponibilité montrée au client est indicative (« En stock », « Stock limité », « Sur
  commande ») sans quantité exacte ; un compte client = une seule fiche client ; pas d'application à installer (site web
  adapté au téléphone, utilisable hors bureau avec une connexion internet ; pas de mode hors ligne).
- **Vérifié** : 4 tests de service (prix serveur + remise, regroupement des lignes, stock, article inactif, plafond
  bloquant, catalogue), 3 tests HTTP de cloisonnement (commercial limité à ses clients y compris en envoi forgé, client
  limité à ses factures, portail fermé, pages internes refusées, lien admin), 1 test PostgreSQL (marge au millime,
  commande portail, compte unique), 1113 tests SQLite et 99 PostgreSQL ; parcours réel sur iPhone simulé (commercial :
  liste → fiche → filtre « hdmi » → +1 carton → CC-2026-00010 ; client : solde, PDF de facture, facture d'un autre client
  refusée, commande CC-2026-00011 ; plafond bloquant vérifié) ; robots 124, 67 et 47 écrans sans problème. Corrigés au
  passage : lien PDF mal formé dans la liste des factures, libellés des indicateurs collés à la valeur sur téléphone.

### S41 – Mise à jour automatique de la base au démarrage (2026-12-23, branche `s41-migration-auto`, accord explicite du propriétaire)
- Avec `Base__MigrationAuto=true` (render.yaml ; **absente, elle prend la valeur de `Base__InitialisationAuto`**), une
  base qui contient déjà les tables de l'application reçoit au démarrage les scripts relus `docs/migrations/*.sql` qui lui
  manquent, dans l'ordre. Un script n'est lancé que si une de ses migrations manque dans `__EFMigrationsHistory` ; chaque
  script est une transaction (tout ou rien) ; un verrou empêche deux démarrages simultanés de le faire deux fois. En cas
  d'erreur, ce script ne change rien et l'application ne démarre pas (Render garde la version précédente en ligne).
- **Pour une installation de production chez un client** : mettre `Base__MigrationAuto=false` et appliquer les scripts à
  la main après sauvegarde.
- **Vérifié** : test PostgreSQL (base arrêtée avant S34 avec une donnée → 7 scripts appliqués, donnée conservée, aucune
  migration en attente, second démarrage sans effet) ; image Docker finale lancée sur une base d'avant S34 **sans** la
  nouvelle variable (comme Render si render.yaml n'est pas relu) : « 7 script(s) appliqué(s) », puis « déjà à jour » au
  redémarrage ; parcours complets 35 étapes sans échec, robots 208 écrans sans problème ; 1114 tests SQLite, 100 PostgreSQL.

### S42 – Envoi par WhatsApp (2026-12-23, branche `s42-whatsapp` créée depuis `main`)
- Bouton **WhatsApp** sur les factures et avoirs validés, les devis, les commandes (confirmation), la page de relance et la
  fiche client du commercial terrain. Une page montre le numéro (mobile du client d'abord, mis au format +216) et le
  message, **modifiables** ; « Ouvrir WhatsApp » ouvre la conversation avec le message prêt (lien wa.me) : c'est
  l'utilisateur qui envoie, depuis son téléphone ou WhatsApp Web. **Aucun abonnement, aucun compte WhatsApp Business**.
- Le message contient un **lien vers le PDF** du document, ouvrable **sans mot de passe**, signé par l'application, limité
  à ce document et valable N jours ; un document annulé ou remplacé n'est plus servi (page « lien plus valable »).
- La relance WhatsApp liste les factures en retard (un lien par facture) et compte comme une relance (date de dernière
  relance). Chaque envoi est noté au journal.
- **Réglages** (Société > WhatsApp) : activer, joindre le lien PDF, durée du lien (30 jours), indicatif pays (216).
- **Migration `S42WhatsApp`** : 4 réglages (valeurs ci-dessus pour la société existante). Script :
  `docs/migrations/S42-whatsapp.sql`, appliqué **automatiquement** au démarrage là où `Base__MigrationAuto` est actif (S41).
- **Supposé, à confirmer** : un lien PDF sans mot de passe est acceptable (qui a le lien voit le document, comme une pièce
  jointe transférée) ; messages en français (l'arabe arrive en S43).
- **Vérifié** : 15 tests (numéros tunisiens et étrangers, mobile avant fixe, encodage du lien, jeton modifié / expiré /
  d'une autre installation refusés, textes facture et relance, brouillon refusé, réglages), 1 test HTTP (droits, redirection
  wa.me, numéro invalide, PDF sans connexion, faux lien 404) ; 1130 tests SQLite, 100 PostgreSQL ; parcours navigateur
  (facture → WhatsApp → adresse wa.me identique au message, PDF ouvert sans connexion, lien modifié refusé, commande,
  relance, journal) ; robots sans problème. Corrigé au passage : lien de retour de la commande (adresse « ?id= »).

### S43 – Langue arabe (2026-12-23, branche `s43-arabe` créée depuis `s42-whatsapp`)
- **Fiche client** : « Langue du client » (Français / Arabe). Pour un client de langue arabe : factures, avoirs et devis
  **bilingues**, messages **WhatsApp en arabe**, **espace client en arabe**. Réglage Société > Langue arabe : documents
  bilingues pour **tous** les clients.
- **PDF bilingues** : chaque libellé en français et en arabe (titre, en-têtes de colonnes, totaux, pied de page), plus une
  ligne arabe « حُدّد المبلغ بـ … دينار » sous le montant en lettres français. Police arabe embarquée (IBM Plex Sans Arabic).
- **Espaces portail, terrain et chauffeur en arabe**, de droite à gauche (Bootstrap RTL, menu à droite, flèches
  retournées) ; bouton « العربية / Français » en haut (choix gardé un an). Le **bureau reste en français**.
- Toutes les traductions sont dans **un seul fichier** : `GestionCommerciale/Services/Langue.cs` ; un test vérifie que
  chaque texte des pages traduites y figure.
- **Migration `S43Arabe`** : `Clients.Langue` (0 = français) et `ParametresSociete.DocumentsBilingues` (non) : rien ne change
  pour l'existant. Script `docs/migrations/S43-arabe.sql`, appliqué automatiquement au démarrage (S41).
- **Supposé, à confirmer** :
  - **traductions écrites par moi, à faire relire par un arabophone** (termes tunisiens : « حريف » pour client, « أداء »
    pour TVA, « فاتورة تعديلية » pour avoir) ;
  - le montant en lettres reste en français (l'écriture en lettres arabe n'est pas faite) ; chiffres occidentaux (0-9) ;
  - les bons de livraison, relevés et lettres de relance PDF restent en français ; les messages d'erreur rares
    (ex. quantité non disponible) aussi ;
  - police : fichiers WOFF du paquet npm officiel `@ibm/plex-sans-arabic` (licence SIL OFL 1.1), décompressés en TTF
    sans modification pour les PDF (`GestionCommerciale/Polices/`).
- **Vérifié** : PDF bilingue rendu et regardé (lettres liées, sens de lecture, valeurs latines dans le bon ordre) ;
  8 tests (PDF, bilingue selon client ou réglage, WhatsApp arabe, dictionnaire complet, portail arabe → bouton
  Français, retour vers un autre site refusé, bureau toujours en français) ; 1138 tests SQLite, 100 PostgreSQL ; parcours
  iPhone (client de langue arabe : portail en arabe d'office, commande CC-2026-00004 envoyée en arabe, PDF ; terrain,
  chauffeur, menu à droite) ; robots sans problème.

### S44 – Codes-barres (2026-12-23, branche `s44-codes-barres` créée depuis `main`)
- **Douchette (lecteur USB ou Bluetooth)** : elle « tape » le code puis Entrée, rien à installer. Reconnue dans la
  recherche globale (ouvre la fiche), l'ajout rapide des lignes (devis, factures, commandes fournisseur), l'inventaire
  (curseur sur la quantité), le catalogue terrain / portail (+1) et le nouveau **contrôle de préparation**.
- **Appareil photo** (téléphone, tablette, webcam) : bouton 📷 à côté de ces mêmes champs et du code-barres de la fiche
  article. Lecture dans le navigateur (bibliothèque ZXing 0.21.3, licence Apache 2.0, servie par l'application :
  `wwwroot/lib/zxing/`), aucune image n'est envoyée. Un code tenu devant l'objectif ne compte qu'une fois. Besoin du
  HTTPS (Render l'a) et de l'accord du navigateur pour la caméra.
- **Code du carton** (fiche article, onglet Stock) : scanné, il ajoute un carton entier (`Pièces par carton`). Un code ne
  désigne qu'une seule chose : ni la pièce ni le carton d'un autre article. Les codes UPC (12 chiffres) sont aussi
  reconnus lus avec un 0 devant.
- **Articles sans code-barres** : Articles > **Étiquettes** crée un code interne EAN-13 commençant par **20** (préfixe
  réservé à l'usage en magasin, jamais attribué à un fabricant) : 20 + numéro de l'article + clé. Bouton « Créer un code
  interne » aussi sur la fiche. Puis impression de **planches A4** (10, 24 ou 40 étiquettes) : désignation, référence,
  prix TTC (pièce ou carton), code-barres dessiné en vectoriel.
- **Contrôle de préparation** (bon de livraison > « Contrôler la préparation », ou depuis la tournée) : on scanne les
  articles prélevés ; chaque ligne passe au vert quand la quantité est juste, « en trop » / « manque » sinon ; un code
  qui n'est pas sur le bon est signalé. Préparation conforme : notée au journal. Ne touche ni au stock ni au bon.
- **Migration `S44CodesBarres`** : colonne `Articles.CodeBarreCarton` (vide) et son index unique. Script
  `docs/migrations/S44-codes-barres.sql`, appliqué automatiquement au démarrage (S41).
- **Supposé, à confirmer** :
  - les codes internes « 20… » ne servent qu'en interne : un article vendu à un revendeur qui le scanne chez lui devrait
    avoir son vrai code GS1 (619… pour la Tunisie, payant auprès de GS1 Tunisie) ;
  - planches A4 sans marge, étiquettes découpées ou planches autocollantes au même format ; formats Avery précis non
    calés (à régler sur une vraie imprimante) ;
  - la lecture par caméra a été vérifiée avec une caméra simulée (vidéo d'une étiquette imprimée) dans Chromium, **pas
    encore sur un vrai téléphone** : à essayer sur iPhone et Android ;
  - pas de saisie rapide sur la création de bon de livraison et de commande client (ces écrans n'en avaient pas ; leur
    contrôle se fait au moment de la préparation).
- **Vérifié** : 13 tests (clé EAN-13, code interne, dessin 95 modules, variantes UPC, code carton unique et différent,
  recherche par code pièce / carton / article inactif, droits des pages, création des codes, planche, contrôle noté au
  journal, saisie rapide) ; 1151 tests SQLite, 100 PostgreSQL ; navigateur : codes créés puis **relus par ZXing depuis
  le dessin imprimé**, douchette simulée (pièce +1, carton +6 deux fois → 12, inventaire, recherche, catalogue terrain,
  contrôle de préparation conforme noté), caméra simulée sur iPhone (article ajouté une seule fois) ; robots sans
  problème.

### S45 – Preuve de livraison (2026-12-23, branche `s45-preuve-livraison` créée depuis `main`)
- **Sur le téléphone du livreur** (page Chauffeur, et page de la tournée au bureau) : le client **signe au doigt**, le
  livreur prend une **photo** de la marchandise déposée et peut écrire une **remarque** (« carton abîmé »). La position du
  téléphone est jointe si le livreur l'autorise. Pour un passage sans livraison (« magasin fermé »), une photo et la
  remarque peuvent aussi être jointes.
- La photo est réduite par le téléphone (1280 px, JPEG) avant l'envoi : quelques centaines de Ko au plus. Le serveur
  vérifie que la signature est bien un PNG et la photo un JPEG (contenu, pas seulement le nom) et leur taille.
- **Consultation** : bon de livraison > « Preuve de livraison », ou lien dans la tournée : signature, photo, remarque,
  heure, position (lien Google Maps) ; **bon de livraison signé en PDF** (articles, réceptionnaire, somme encaissée,
  signature, photo). Page réservée à l'administration, aux ventes et au stock.
- **Réglages** (Société > Livraisons, sous « Organiser les livraisons en tournées ») : « Signature du client obligatoire »
  et « Photo obligatoire » (non par défaut : proposées sans être exigées).
- Une preuve par bon : une nouvelle saisie la remplace ; une saisie sans signature ni photo retire l'ancienne.
- **Migration `S45PreuveLivraison`** : table `PreuvesLivraison` et les deux réglages (non). Script
  `docs/migrations/S45-preuve-livraison.sql`, appliqué automatiquement au démarrage (S41).
- **Supposé, à confirmer** :
  - images gardées **dans la base de données** (simple, sauvegardée avec le reste) ; environ 25 Ko par signature et
    100 à 400 Ko par photo : à surveiller avec l'offre gratuite de Neon (0,5 Go) si les livraisons sont nombreuses ;
  - la signature au doigt vaut accusé de réception, sans valeur de signature électronique certifiée ;
  - pas de preuve visible par le client dans son espace (à ajouter si utile).
- **Vérifié** : 6 tests (contrôle des images, preuve complète, remplacement et retrait, non-livré avec photo,
  obligations, position impossible ignorée, PDF, envoi par un compte livreur, droits d'accès aux images) ; 1157 tests
  SQLite, 100 PostgreSQL ; navigateur iPhone : signature tracée, photo choisie, position simulée, preuve affichée et PDF
  produit ; page livreur vérifiée en arabe.

### S46 – Retours clients (2026-12-23, branche `s46-retours-clients` créée depuis `s45-preuve-livraison`)
- **Fiche facture > « Retour de marchandise »** : pour chaque article, la quantité rendue, le **motif** (abîmé / cassé,
  erreur de livraison, non conforme, invendu repris, autre) et la **destination** (remise en stock ou mise au rebut). La
  valeur HT se calcule à la saisie. On ne peut jamais rendre plus que le facturé (retours en brouillon et avoirs compris).
- **Validation** : numéro « RET-2026-00001 », création de l'**avoir** (prix, remises et TVA de la facture, sans timbre,
  règles S13) ; la marchandise « remise en stock » rentre en stock, celle « au rebut » n'y rentre pas. Le retour est noté
  au journal.
- **Réglage** (Société > Retours clients) : « Valider l'avoir dès la validation d'un retour » (oui par défaut). Sinon,
  ou si l'avoir ne peut pas être validé (facture déjà réglée : remboursement non géré, voir S13), l'avoir reste en
  brouillon et le message le dit.
- **Page Retours** (menu Ventes) : retours de la période, valeur remise en stock et valeur au rebut, classement par
  motif. Réservée aux ventes et à l'administration.
- **Migration `S46RetoursClients`** : tables `RetoursClients` et `LignesRetourClient`, réglage (oui). Script
  `docs/migrations/S46-retours-clients.sql`.
- **Supposé, à confirmer** : la série « RET » est un document interne (le document fiscal reste l'avoir « AV ») ; le
  rebut n'a pas d'écriture de perte séparée (sa valeur s'affiche dans la page Retours) ; un retour porte sur une seule
  facture.
- **Vérifié** : 6 tests (validation complète avec stock et rebut, plafond des quantités, saisies refusées, avoir laissé en
  brouillon, facture déjà réglée, droits) ; 1163 tests SQLite, 100 PostgreSQL ; navigateur : retour saisi, quantité trop
  grande refusée, retour validé (avoir AV créé, stock 10 → 12), page mobile.

### S47 – Remises par quantité (2026-12-23, branche `s47-remises-quantite` créée depuis `s46-retours-clients`)
- **Tarifs et remises > « Remises par quantité »** : un pourcentage pour toute une **catégorie** d'articles (ou pour tous les
  articles), à partir d'un seuil compté **en pièces ou en cartons**. Exemple : Boissons, −3 % dès 5 cartons, −5 % dès 10.
  Complète les prix dégressifs de S34 sans saisir un prix article par article.
- **Règle de prix** (`TarifService`, la même partout : commandes, factures, devis, terrain, portail) : un article qui a ses
  propres prix dégressifs garde ceux-là ; sinon les remises de sa catégorie, ou à défaut celles de « tous les articles »,
  deviennent des paliers : seuil en pièces (cartons × pièces par carton), prix = prix du client (vente ou grille) moins la
  remise. Une règle en cartons ne s'applique pas à un article sans nombre de pièces par carton. Le palier ne joue que s'il
  baisse le prix ; la remise du client s'ajoute ensuite comme avant.
- **Réglage** : suit l'interrupteur existant « Utiliser des prix dégressifs selon la quantité » (désactivé : aucun prix ne
  change, les règles sont conservées). Création, remplacement et suppression notés au journal ; page réservée à
  l'administrateur.
- **Migration `S47RemisesQuantite`** : table `RemisesQuantite`. Script `docs/migrations/S47-remises-quantite.sql`.
- **Supposé, à confirmer** : la remise par quantité se compte **par ligne** (quantité d'un même article), pas sur le total
  d'une catégorie dans la commande ; elle n'est pas cumulée avec un prix dégressif propre à l'article.
- **Vérifié** : 6 tests (cartons traduits en pièces, bon palier, règle en cartons ignorée sans pièces par carton, catégorie
  prioritaire, prix propre prioritaire, désactivé, appliqué au prix de grille, droits et remplacement) ; 1169 tests SQLite,
  100 PostgreSQL ; navigateur : règle « 2 cartons −5 % » créée, prix proposé 0,800 DT à 6 pièces puis 0,760 DT à 12.

### S48 – Trésorerie prévisionnelle (2026-12-23, branche `s48-tresorerie-previsionnelle` créée depuis `s47-remises-quantite`)
- **Pilotage > Trésorerie** (administrateur) : semaine par semaine (lundi → dimanche, 4, 8, 12 ou 26 semaines), ce qui
  doit rentrer et sortir, d'après ce que l'application connaît :
  - entrées : reste dû des factures clients validées (à l'échéance), chèques et traites reçus pas encore encaissés (à leur
    échéance ; tout de suite s'ils sont échus ou sans échéance) ;
  - sorties : reste à payer des factures fournisseurs (à l'échéance), chèques et traites remis aux fournisseurs dont
    l'échéance n'est pas passée.
- **Solde de départ** (banque + caisse) saisi sur la page : l'application ne connaît pas les comptes bancaires. Graphique du
  solde en fin de semaine (rouge sous zéro), alerte « le solde passe sous zéro la semaine du… », tableau, et détail d'une
  semaine au clic (documents cliquables).
- **Retards** (factures échues non payées) montrés à part ; comptés dans la semaine en cours seulement si on coche
  « Compter les retards » (prudence : un retard n'est pas une rentrée sûre).
- Lecture seule, **sans migration**.
- **Supposé, à confirmer** : une facture client sans échéance est attendue à sa date ; un effet remis à un fournisseur et
  dont l'échéance est passée est considéré comme débité ; les charges hors application (salaires, loyer, impôts) ne sont pas
  comptées : à ajouter si utile (saisie de dépenses prévues).
- **Vérifié** : 4 tests (semaines du lundi, cumul du solde et retards, sources : factures, effets, achats, annulations et
  effets déjà débités exclus, droits et montant saisi « 1 500,250 ») ; 1173 tests SQLite, 100 PostgreSQL ; navigateur :
  solde 50 + 59,228 attendus = 109,228, retard de 1,000 compté sur demande, détail de la semaine.

### S49 – Commandes du commercial sans réseau (2026-12-23, branche `s49-commandes-hors-ligne` créée depuis `s48-tresorerie-previsionnelle`)
- **Pages terrain gardées sur le téléphone** (service worker `wwwroot/sw.js`) : la liste des clients et les fiches déjà
  ouvertes (compte du client, catalogue à son prix) se rouvrent sans réseau. Réseau d'abord quand il y en a (données à
  jour). Les autres pages de l'application ne sont pas gardées. Cache vidé à la déconnexion.
- **Commande sans réseau** : sur la fiche client, « Envoyer la commande » part tout de suite s'il y a du réseau ; sinon (ou
  si l'envoi échoue en route) elle est **gardée sur le téléphone** et part **toute seule au retour du réseau** (ou par
  « Envoyer maintenant »). Panneau « Commandes à envoyer » sur les pages terrain, avec l'heure de prise et le total estimé.
- **Jamais de doublon** : chaque commande porte une clé tirée par le téléphone ; un renvoi avec la même clé rend la commande
  déjà reçue. Le numéro « CC » est attribué à la réception.
- **Contrôles à la réception** (prix du jour, stock, plafond de crédit) : une commande refusée reste sur le téléphone avec
  le motif (« Quantité non disponible… ») ; le commercial la supprime et en refait une. La commande porte « prise sans
  réseau le 23/12 à 22:36 » et le journal le note.
- Seules les commandes du compte connecté sont envoyées depuis un téléphone partagé.
- **Migration `S49CommandesHorsLigne`** : colonnes `CleHorsLigne` (index unique) et `DateSaisieHorsLigne` sur
  `CommandesClient`. Script `docs/migrations/S49-commandes-hors-ligne.sql`.
- **Supposé, à confirmer** : prix, remise et stock sont ceux du jour de la réception, pas du jour de la prise ; les
  commandes gardées sont dans le navigateur du téléphone (effacer les données du navigateur les supprime) ; pas de prise de
  commande pour un client dont la fiche n'a jamais été ouverte sur ce téléphone.
- **Vérifié** : 4 tests (même clé = même commande, clé invalide ou d'un autre client, heure absurde ignorée, stock contrôlé
  à la réception, envoi par un commercial, renvoi sans doublon, refus 422 avec motif, client d'un autre commercial 404,
  jeton obligatoire) ; 1177 tests SQLite, 100 PostgreSQL ; navigateur iPhone réseau coupé : fiche rouverte, commande
  gardée (rien en base), refus « stock » affiché au retour du réseau, commande CC-2026-00005 reçue au retour du réseau,
  envoi direct avec réseau ; 3 robots : 274 écrans sans problème.

### S50 – Tableau de bord « À faire aujourd'hui » (2026-12-23, branche `s50-tableau-de-bord` créée depuis `main`)
- **Accueil** : une liste d'actions concrètes, chacune avec son nombre, son montant et le lien qui mène à la page où la
  traiter. Les urgences d'abord (en rouge). Rien n'apparaît s'il n'y a rien à faire (« Rien d'urgent »).
- **Ventes** : commandes clients à confirmer (urgent s'il y en a des commerciaux ou du portail), clients à relancer
  (urgent au-delà de 30 jours de retard), devis dont la validité se termine d'ici 3 jours, retours en brouillon,
  chèques et traites à remettre en banque (échéance d'ici 2 jours ou déjà passée).
- **Livraisons** : bons validés à livrer (dont sans tournée), livraisons en échec à replanifier (urgent).
- **Achats et stock** : articles manquants pour les commandes clients en cours (urgent), articles à réapprovisionner,
  commandes fournisseurs attendues avant aujourd'hui, factures fournisseurs à payer d'ici 7 jours.
- Chaque profil ne voit que ce qu'il peut ouvrir (ventes, stock, livraisons). Lecture seule, **sans migration**.
- **Supposé, à confirmer** : les délais (2 jours avant remise, 3 jours pour les devis, 7 jours pour les fournisseurs,
  30 jours pour l'urgence des relances) sont fixes dans le code ; à passer en paramètres si vous voulez les régler.
- **Vérifié** : 3 tests (base vide, chaque situation et son ordre, filtre par profil) ; 1180 tests SQLite, 100 PostgreSQL ;
  navigateur : administrateur, ventes et stock voient chacun leurs lignes, liens valides, page mobile.

### S51 – Réapprovisionnement selon les ventes (2026-12-23, branche `s51-reappro-ventes` créée depuis `s50-tableau-de-bord`)
- La page « À réapprovisionner » (S36) tient maintenant compte des **ventes récentes** : un article est proposé quand son
  stock + ce qui est déjà commandé ne tiendra pas jusqu'à la livraison du fournisseur (délai de sa fiche) + une marge de
  sécurité, **même sans stock minimum**. La règle du stock minimum reste ; la plus grande des deux quantités l'emporte.
- Ventes par jour = sorties (livraisons et factures directes) − retours clients et annulations de livraison, sur la période
  observée. Quantité visée = ventes par jour × (délai + marge + stock voulu après réception) − stock − déjà commandé.
- **Arrondi au carton complet** pour les articles qui ont un nombre de pièces par carton (la saisie avance aussi par carton).
- Nouvelles colonnes : ventes par jour, jours de stock restants, raison (« Rupture prévue dans 10 j, livraison en 5 j »).
- Création des commandes fournisseurs brouillons en un clic, une par fournisseur (inchangé depuis S36).
- **Paramètres** (section « Réapprovisionnement ») : tenir compte des ventes (oui), ventes observées sur 60 jours, stock
  voulu après réception 30 jours, marge de sécurité 7 jours, arrondi au carton (oui).
- **Migration** `S51ReapproVentes` : 5 colonnes ajoutées à `ParametresSociete`, avec valeurs par défaut ; script
  `docs/migrations/S51-reappro-ventes.sql`. Aucune donnée modifiée.
- **Supposé, à confirmer** : les valeurs par défaut ci-dessus ; le délai de livraison du fournisseur vaut 0 jour s'il
  n'est pas renseigné sur sa fiche (à renseigner pour que le calcul soit utile) ; les ventes comptent les sorties de
  stock, pas les commandes non livrées.
- **Vérifié** : 4 tests (ventes, période, carton et réglage désactivé, règle la plus forte) ; 1184 tests SQLite, 100 PostgreSQL ;
  navigateur : réglages enregistrés, une suggestion « carton de 6 » puis commande brouillon CF créée et article retiré de la liste.
  Défaut trouvé et corrigé pendant l'essai : la saisie par carton refusait la quantité proposée (minimum 1, pas de 6).

### S52 – Promotions datées (2026-12-24, branche `s52-promotions` créée depuis `main`)
- **Tarifs → Promotions** (administrateur) : nom, période du … au … (inclus), un article, une catégorie ou tous les articles,
  remise en % ou prix fixe HT (article seulement). Liste « en cours et à venir » avec bouton « Arrêter », et historique.
- Le prix promotionnel s'applique tout seul partout où le prix est proposé : devis, commandes, factures directes, espace des
  commerciaux et portail (étiquette « Promo », traduite en arabe).
- **Règles** : la promotion remplace le prix (de vente ou de grille) seulement si elle est plus basse ; plusieurs promotions
  pour un article : la plus avantageuse ; **pas de cumul** avec les prix dégressifs / remises par quantité : le plus bas des
  deux l'emporte. La remise du client (fiche client) s'ajoute ensuite sur le document, comme avant.
- **Paramètre** « Appliquer les promotions datées en cours » (oui par défaut).
- **Migration** `S52Promotions` : table `Promotions` + 1 colonne de paramètre ; script `docs/migrations/S52-promotions.sql`.
- **Supposé, à confirmer** : non-cumul avec les prix dégressifs ; cumul avec la remise du client ; la date qui compte est
  celle du jour de saisie (pas la date du document) ; une commande déjà saisie garde son prix.
- **Vérifié** : 5 tests (période, plus avantageuse, désactivation, dégressifs, grille, droits et refus) ; 1189 tests SQLite,
  100 PostgreSQL ; navigateur : refus d'un prix supérieur au prix de vente, promotion créée, prix 12,500 au lieu de 15,750
  sur le catalogue terrain avec l'étiquette « Promo » et dans le tarif des devis/commandes.

### S53 – Ristourne de fin d'année (2026-12-24, branche `s53-ristourne` créée depuis `s52-promotions`)
- **Pilotage → Ristournes** (administrateur) : paliers « dès X DT HT de chiffre d'affaires annuel : Y % », choix de l'année,
  liste des clients avec CA HT de l'année, palier atteint, ristourne, et « encore N DT pour passer à Z % ».
- **Accorder** : enregistre la ristourne de l'année pour un client (une seule par client et par année), figée au montant
  du jour, avec le mode de versement (avoir, chèque, virement, déduite d'une prochaine facture, autre) et une note.
  Si l'année n'est pas terminée, un avertissement le rappelle.
- **Aucune écriture comptable automatique** : le document de versement (avoir, chèque…) reste à établir comme d'habitude.
- **Migration** `S53Ristournes` : tables `PaliersRistourne` et `RistournesAccordees` ; script `docs/migrations/S53-ristournes.sql`.
- **Information manquante (comptable)** : comment comptabiliser la ristourne (avoir financier avec ou sans TVA, règlement…).
  Une fois connu, l'avoir pourra être créé automatiquement.
- **Supposé, à confirmer** : année civile ; CA = factures validées − avoirs validés HT ; le pourcentage du palier atteint
  s'applique à tout le CA (pas seulement à la tranche au-dessus) ; mêmes paliers pour tous les clients.
- **Vérifié** : 3 tests (CA net et palier, accord unique et refus, droits) ; 1192 tests SQLite, 100 PostgreSQL ; navigateur :
  2 paliers ajoutés, 2 clients listés avec « encore … pour 2,5 % », ristourne accordée par chèque.
  Défaut trouvé et corrigé : tri des paliers impossible sous SQLite (fait en mémoire).

### S54 – Objectifs des commerciaux (2026-12-24, branche `s54-objectifs` créée depuis `s53-ristourne`)
- **Pilotage → Objectifs** (administrateur) : choix du mois, un objectif HT par commercial, barre d'avancement, réalisé,
  pourcentage, et pour le mois en cours l'estimation de fin de mois (« il manque N DT » si elle n'atteint pas l'objectif).
  Bouton « Reprendre les objectifs du mois précédent ». Lien aussi depuis la page Commerciaux.
- **Espace terrain** : chaque commercial voit « Mon objectif du mois » (réalisé / objectif, reste), en français ou en arabe.
- **Réalisé** = chiffre d'affaires HT facturé net des avoirs du mois, attribué comme pour les commissions (commercial de la
  facture, à défaut celui du client). **Estimation** = réalisé ÷ jours écoulés × jours du mois.
- **Migration** `S54Objectifs` : table `ObjectifsCommerciaux` ; script `docs/migrations/S54-objectifs.sql`.
- **Supposé, à confirmer** : objectif en chiffre d'affaires facturé (pas encaissé ni en nombre de commandes) ; estimation
  sur les jours calendaires (pas les jours ouvrés).
- **Vérifié** : 3 tests (réalisé net, attribution, estimation, enregistrement/suppression/copie, droits et affichage terrain) ;
  1195 tests SQLite, 100 PostgreSQL ; navigateur : objectif enregistré, estimation affichée, copie vers janvier, carte terrain
  en français et en arabe. Défaut trouvé et corrigé : la copie du mois précédent visait le mois en cours au lieu du mois affiché.

### S55 – Alerte du matin par e-mail, délais de « À faire aujourd'hui » en paramètres (2026-12-24, branche `s55-alerte-matin` créée depuis `s54-objectifs`)
- **Alerte du matin** : chaque utilisateur (administrateur, ventes, stock, commercial) choisit de la recevoir depuis
  « Alerte du matin » (menu, sous son nom), avec un bouton « M'envoyer un essai maintenant ». L'e-mail reprend sa liste
  « À faire aujourd'hui » (selon ses rôles), avec un lien vers chaque page, et les objectifs du mois (tous pour
  l'administrateur, le sien pour un commercial). Rien n'est envoyé un jour où il n'y a rien à signaler.
- **Envoi** : une vérification toutes les 5 minutes ; un seul e-mail par jour et par personne (noté en base, même après un
  redémarrage), à partir de l'heure réglée, heure de Tunis, du lundi au samedi (dimanche en option).
- **Paramètres** (section « À faire aujourd'hui et alerte du matin ») : jours avant remise des chèques/traites (2), devis
  qui expirent (3), factures fournisseurs à payer (7), relance urgente au-delà de (30) jours ; alerte active (oui),
  heure (7 h), dimanche (non).
- **Migration** `S55AlerteMatin` : table `AbonnementsAlerte` + 7 colonnes de paramètres avec valeurs par défaut ; script
  `docs/migrations/S55-alerte-matin.sql`.
- **Corrigé au passage** : le journal affichait des noms techniques (« Cheque ») pour le mode de versement d'une ristourne
  (S53) et le mode d'un paiement fournisseur (antérieur) ; il affiche maintenant « Chèque », « Espèces »…
- **Limites** : il faut un serveur d'e-mails configuré (réglages `Courriel__…`) ; sur l'offre gratuite de Render, le serveur
  s'endort : l'e-mail part au réveil (premier visiteur), pas forcément à l'heure. Si l'envoi échoue, il n'est pas retenté
  le même jour. Envoi par WhatsApp automatique **non fait** : il faudrait un compte WhatsApp Business API (payant).
- **Vérifié** : 2 tests (abonnement, trop tôt, un seul envoi par jour, dimanche, contenu selon le rôle, désabonnement, accès
  refusé au livreur ; délais lus dans les paramètres) ; 1197 tests SQLite, 100 PostgreSQL ; essai réel avec un faux serveur
  d'e-mails local : e-mail d'essai reçu, puis envoi automatique reçu une seule fois ; robots : aucun problème après correction.

### S56 – Assistant de démarrage (2026-12-24, branche `s56-demarrage` créée depuis `main`)
- Carte « Mise en place : N étapes sur 7 » sur l'accueil de l'administrateur, avec la prochaine étape et son bouton ;
  page complète Administration → Démarrage. Étapes : société, taux de TVA, comptes de l'équipe, articles, clients,
  fournisseurs, première facture validée ; chacune se coche d'après les données (seule la TVA se confirme d'un clic).
  Import Excel proposé pour articles, clients et fournisseurs. « Masquer » retire la carte de l'accueil.
- **Migration** `S56Demarrage` : 2 colonnes booléennes (défaut faux) dans `ParametresSociete` ; script `docs/migrations/S56-demarrage.sql`.
- **Supposé** : « comptes de l'équipe » = au moins 2 comptes ; « première vente » = une facture validée.
- **Vérifié** : 2 tests (avancement selon les données, TVA, masquage, accès refusé aux ventes) ; captures bureau et mobile.

### S57 – Aide intégrée (2026-12-24, branche `s57-aide` créée depuis `s56-demarrage`)
- Page **Aide** (profils internes) : 17 sujets repris du guide d'utilisation, sommaire, recherche sans accents, sujet
  ciblé mis en avant. Bouton **« Aide »** dans l'en-tête de chaque page (ordinateur), dans la barre mobile et dans le menu :
  il ouvre le sujet de la page en cours (`AideService.Lien`, préfixe le plus long).
- Espaces commercial, client et livreur : aide courte propre à chacun (`/Terrain/Aide`, `/Portail/Aide`, `/Chauffeur/Aide`),
  traduite en arabe (15 phrases ajoutées).
- **Vérifié** : 12 tests (correspondance page → sujet, accès, arabe) ; captures bureau et téléphone en arabe.

### S58 – Fiche client complète et relevé de compte (2026-12-24, branche `s58-fiche-client` créée depuis `s57-aide`)
- **Fiche client** : chiffre d'affaires HT de l'année (évolution sur un an à la même date), reste à payer, retard (lien vers
  la relance), dernière commande et panier moyen, ristourne en cours ; graphique des 12 derniers mois ; dernières factures
  (échéance, statut, reste), commandes, devis, avoirs, retours ; coordonnées cliquables (téléphone, e-mail) ;
  « Nouvelle commande » et « Nouveau devis » préremplis avec le client.
- **Notes internes** (2 000 caractères, jamais imprimées), notées au journal.
- **Relevé de compte** PDF sur une période (par défaut depuis le 1er janvier) : solde de départ, factures au débit,
  avoirs et règlements au crédit, solde courant, solde final. Envoi par **WhatsApp** avec lien signé (relevé depuis le 1er janvier).
- **Migration** `S58FicheClient` : colonne `Notes` (facultative) dans `Clients` ; script `docs/migrations/S58-fiche-client.sql`.
- **Supposé, à confirmer** : un chèque ou une traite reçu compte comme réglé dès sa réception (s'il revient impayé, son
  règlement est annulé et disparaît du relevé) ; la retenue à la source est créditée avec le règlement.
- **Vérifié** : 2 tests (calcul du relevé, solde final = reste à payer, règlement annulé exclu, PDF ; page, notes, PDF,
  lien WhatsApp ouvert sans connexion, accès refusé au profil stock) ; captures bureau et mobile ; débordement corrigé.

### S59 – Cloche des notifications (2026-12-24, branche `s59-notifications` créée depuis `s58-fiche-client`)
- **Cloche** en haut du menu (et dans la barre mobile) pour le personnel interne, avec pastille du nombre de nouveautés,
  relue chaque minute quand l'onglet est visible ; panneau déroulant (fermeture par Échap ou clic ailleurs) et page `/Notifications`.
- Signale sur 7 jours : **commandes du portail et des commerciaux** (administration, ventes) et **livraisons en échec**
  avec le motif (administration, ventes, stock ; le stock est envoyé vers les tournées).
- **Aucune migration, aucune écriture en base** : l'heure de la dernière consultation est gardée dans le navigateur.
  Conséquence (vérifié) : sur un autre appareil ou navigateur, les notifications apparaissent de nouveau comme nouvelles.
- **Vérifié** : 5 tests (contenu et ordre selon le rôle, refus au portail, libellés de date) ; navigateur : pastille 3,
  panneau, Échap rend le focus à la cloche, pastille éteinte après lecture, page mobile.

### S60 – Raccourcis clavier (2026-12-24, branche `s60-raccourcis` créée depuis `s59-notifications`)
- Personnel interne uniquement (pas le portail, ni les espaces commercial et livreur) : `?` affiche la liste,
  `/` recherche (S32), **Alt+N** nouveau document de la liste (lien « Create » de l'en-tête), **Alt+L** ajouter une ligne
  (devis, commandes clients et fournisseurs, factures directes et brouillons, transferts entre dépôts),
  **Ctrl+Entrée** enregistre le formulaire où se trouve le curseur, **Échap** ferme la fenêtre, la cloche ou le menu.
- Alt+N ouvre en priorité le bouton principal de la liste (corrigé en S61 : « Nouvelle facture » sur les factures).
- **Vérifié** : 1 test serveur ; navigateur : `?` ouvre la liste, Échap la ferme, Alt+N sur Clients → nouveau client,
  Alt+L dans un devis ajoute une ligne (4 → 5), Ctrl+Entrée enregistre les notes d'une fiche client.
- **Non vérifié** : sur Mac, Option+N / Option+L (le code lit la touche physique, cela devrait marcher).

### S61 – Finitions : arabe, mode sombre, accessibilité (2026-12-24, branche `s61-finitions` créée depuis `s60-raccourcis`)
- **Arabe** : 14 messages d'erreur restés en français pour le livreur, le commercial et le client sont traduits ; un message
  avec valeurs (« Quantité non disponible pour … ») est traduit par modèle. Un test vérifie désormais que chaque message
  renvoyé par ces écrans a sa traduction.
- **Mode sombre** : bouton « Thème » dans le menu (automatique → clair → sombre), gardé dans le navigateur ; « automatique »
  suit le réglage du téléphone ou de l'ordinateur. Écran uniquement : impression et PDF restent sur fond blanc ; la zone
  de signature reste blanche.
- **Accessibilité** : lien « Aller au contenu » (premier arrêt de la touche Tab), texte d'aide des champs plus contrasté,
  lignes annulées lisibles, menu nommé en arabe ; la barre mobile ne dépasse plus l'écran (défaut apparu avec la cloche).
- **Vérifié** : 4 tests ; navigateur : accueil, fiche client, devis, factures et espace livreur arabe en sombre ;
  bascule du thème et mémorisation ; Tab puis Entrée amène au contenu ; barre mobile à 320 px en arabe et en français.
- **Non vérifié** : toutes les pages en mode sombre (≈ 120 pages ; les composants communs sont couverts, une page à
  styles propres peut garder une zone claire) ; contraste mesuré à l'outil (estimé à la main sur les couleurs principales).

### S62 – Rapprochement bancaire (2026-12-24, branche `s62-rapprochement` créée depuis `main`)
- Page **Pilotage → Rapprochement bancaire** (administrateur). Import du relevé en Excel (.xlsx) ou CSV : la ligne de titres
  est cherchée (Date, Libellé, Débit/Crédit ou Montant, Référence) ; montants « 1 234,567 », « 1.234,567 », « (12,500) » ;
  lignes de solde et de total ignorées. Réimporter le même relevé n'ajoute rien (empreinte unique).
- Rapprochement **automatique** quand une seule pièce a le même montant au millime dans la fenêtre de dates, ou une seule
  porte sa référence dans le libellé ; jamais quand une pièce convient à deux lignes. Pièces : **remise** de chèques/traites
  (un crédit pour tout le bordereau), **règlement** client (virement, carte, espèces versées, effet encaissé hors remise),
  **paiement fournisseur** (débit). Sinon : choix parmi les propositions, ou « sans pièce » avec un motif (frais, agios…).
  « Défaire » remet la ligne à rapprocher. Chaque action est notée au journal.
- **Pas encore vues en banque** : remises, virements reçus et paiements fournisseurs de plus de 15 jours, sur la période
  des relevés importés, que la banque n'a pas passés.
- **Migration** `S62RapprochementBancaire` : nouvelle table `LignesBanque` (aucune table existante modifiée) ;
  script `docs/migrations/S62-rapprochement-bancaire.sql`.
- **Supposé, à confirmer** : fenêtre de dates (pièce jusqu'à 15 jours avant ou 5 jours après l'opération bancaire) ;
  format des relevés de vos banques (**information manquante** : un relevé réel exporté de votre banque, à me fournir
  anonymisé, pour vérifier les noms de colonnes) ; versements d'espèces rapprochés règlement par règlement.
- **Vérifié** : 9 tests (lecture des montants, CSV réel avec lignes de solde et de total, doublons, remise, virement,
  paiement fournisseur, cas ambigu, sans pièce, défaire, pièces non vues, import par la page, refus au profil ventes) ;
  navigateur : import d'un relevé CSV.

### S63 – Visites des commerciaux (2026-12-24, branche `s63-visites` créée depuis `s62-rapprochement`)
- **Téléphone du commercial** : nouvelle page **Mes visites** (Terrain) en français et en arabe : visites du jour et en retard,
  visites de la semaine, clients **à revoir** avec bouton « Prévoir », derniers comptes rendus. Sur la fiche du client :
  bloc **Visite** (résultat en un geste : commande prise, pas de besoin, client absent, paiement récupéré, réclamation,
  prospection, autre ; compte rendu ; prochaine visite). Une **commande envoyée** du téléphone vaut visite faite
  « Commande prise » (le compte rendu déjà saisi est conservé), y compris les commandes prises hors ligne (S49).
- Une visite notée termine la visite prévue la plus ancienne, en retard ou prévue dans les 7 prochains jours.
- **Bureau** : page **Pilotage → Visites** (administrateur) : chiffres du mois par commercial (visites faites, avec commande,
  prévues en retard, clients à revoir), visites prévues sur 14 jours (annulables), comptes rendus des 30 derniers jours,
  clients à revoir avec « Prévoir » (la visite va au commercial du client).
- **Paramètre** `JoursSansVisite` (Paramètres, 30 jours par défaut, de 7 à 365) : seuil « client à revoir ».
  Seuls les clients actifs ayant un commercial attribué sont concernés.
- **Migration** `S63Visites` : table `Visites` + colonne `ParametresSociete.JoursSansVisite` (valeur 30 pour la fiche
  existante) ; script `docs/migrations/S63-visites.sql`.
- **Supposé, à confirmer** : la liste des résultats de visite, le seuil de 30 jours, la fenêtre de 7 jours. Pas de
  géolocalisation (choix volontaire : vie privée et autorisation du téléphone ; à discuter si vous la voulez).
- **Vérifié** : 2 tests (service complet ; parcours du commercial : périmètre, compte rendu, commande = visite, arabe,
  page bureau réservée à l'administrateur) ; navigateur : téléphone en français et en arabe (aucun débordement), bureau.

### S64 – Vente au comptoir (2026-12-24, branche `s64-comptoir` créée depuis `s63-visites`)
- Page **Ventes → Comptoir** (administrateur et ventes) : champ article pour douchette, caméra, référence ou nom ; panier
  (+/−, quantité, retirer) recalculé en direct par le serveur avec les règles de la facture directe (grille, prix dégressifs,
  promotions, remise du client, TVA, FODEC, timbre). Paiement espèces (montants rapides, monnaie à rendre), carte, chèque (n°).
- **Encaisser** = facture directe créée, **validée** (numéro, sortie de stock) et **réglée** en totalité. Refus (stock
  insuffisant, paramètres société incomplets) : le brouillon est supprimé, rien ne reste, le panier reste à l'écran.
  Espèces au-delà du seuil d'alerte (Paramètres) : case de confirmation, comme pour les règlements.
- **Client** : « Client comptoir » (passager, créé à la première vente, retenu dans `ParametresSociete.ClientComptoirId`)
  ou un client passager existant (facture à son nom et à son matricule).
- **Ticket 80 mm** imprimable (`/Comptoir/Ticket/{id}`, impression lancée à l'ouverture), facture A4 toujours disponible.
  Résumé du jour en haut de page (nombre, total, espèces / carte / chèques).
- **Migration** `S64Comptoir` : colonnes `Factures.VenteComptoir`, `Factures.EspecesRecues` (decimal 18,3),
  `ParametresSociete.ClientComptoirId` ; aucune donnée modifiée ; script `docs/migrations/S64-comptoir.sql`.
- **Supposé, à confirmer** : une vente au comptoir donne une **facture** (et non un simple ticket) avec timbre fiscal, comme la
  facture directe — à valider avec le comptable ; un seul mode de paiement par vente ; pas de remise manuelle à la caisse ;
  pas encore de clôture de caisse (fond de caisse, écart).
- **Vérifié** : 2 tests (calcul, refus sans écriture, stock, monnaie, seuil espèces, client comptoir unique, résumé du jour,
  page, ticket, panier conservé après erreur, refus au profil stock) ; navigateur : douchette simulée, recherche par nom,
  erreur de stock, encaissement, ticket, aucun débordement sur téléphone.

### S65 – Corrections de l'audit qualité et sécurité (2026-12-25, branche `s65-securite` créée depuis `main`)
- **Passage à .NET 10 (LTS, suivi jusqu'en novembre 2028)** : .NET 8 n'a plus de correctifs de sécurité depuis le
  10/11/2026. EF Core, Identity, DataProtection 10.0.16, Npgsql 10.0.4 ; images Docker et CI en 10.0.
  Plus aucun paquet vulnérable (`dotnet list package --vulnerable`). **Aucune migration** (modèle identique selon EF 10).
- **En-têtes de sécurité** sur toutes les réponses (`Securite/ProtectionsWeb.cs`) : CSP, nosniff, anti-cadre,
  Referrer-Policy, Permissions-Policy. Les scripts écrits dans les pages restent permis ('unsafe-inline') : les retirer
  demanderait de réécrire 26 pages ; la CSP bloque tout chargement ou envoi vers un autre site.
- **Limite d'essais par adresse IP** (en plus du blocage du compte après 5 erreurs) : 10 envois/minute sur connexion,
  mot de passe oublié, réinitialisation, installation ; 30 ouvertures/minute des liens de partage. Réglages
  `Securite__EssaisParMinute`, `Securite__PartagesParMinute`. Réponse 429 en français.
- Délai maximum sur 5 expressions régulières ; service worker : messages acceptés de l'application seulement ;
  34 champs de saisie reliés à un libellé.
- **Supposé, à confirmer** : les seuils de 10 et 30 par minute. Derrière Render, l'adresse lue est celle transmise par le
  mandataire (`Hebergement__Mandataire=true`) : non vérifié en ligne (pas d'accès à Render).
- **À vérifier sur une vraie imprimante** : le format de page « 80mm auto » du ticket, jugé invalide par SonarQube.
- **Vérifié** : 15 tests ; suites complètes SQLite 1249 réussis / 97 ignorés, PostgreSQL 100 réussis ; 81 pages du menu
  sans blocage CSP ni erreur JavaScript ; 11e essai de connexion refusé en 429 ; vente au comptoir ; SonarQube :
  vulnérabilités 10 → 0 réelles (4 fausses alertes annotées NOSONAR avec leur raison), « bugs » 120 → 77
  (le reste : alertes d'accessibilité de l'analyseur statique, 0 champ sans libellé mesuré dans le navigateur).

### S66 – Actions groupées et filtres enregistrés (2026-12-25, branche `s66-actions-groupees` créée depuis `main`)
- **Factures** : filtres statut, paiement, période (Du/Au), « Échéance dépassée » ; raccourcis Brouillons à valider,
  Impayées, En retard de paiement, Ce mois-ci. L'export Excel reprend tous les filtres.
- **Cases à cocher + barre d'actions** (apparaît dès qu'une case est cochée) : Valider les brouillons, PDF à imprimer
  (un seul PDF, factures annulées écartées), Envoyer par e-mail (chaque facture validée à l'adresse de son client),
  Excel de la sélection (`Services/ActionsGroupeesService.cs`, `wwwroot/js/listes.js`).
- **Bons de livraison** : filtres en bandeau, raccourcis, « Facturer les bons cochés » (une facture brouillon par BL
  validé, puis la liste des brouillons s'ouvre pour les valider ensemble).
- **Bilan** de chaque action : nombre réussi + raison de chaque refus (déjà validée, client sans e-mail, BL non validé
  ou déjà facturé…). Chaque document passe par la même règle qu'à l'unité (numéro définitif, sortie de stock).
- **Mes vues** sur 13 listes : « Enregistrer ces filtres » sous un nom, retrouvés en un clic. Gardées dans le navigateur
  de l'utilisateur (rien envoyé au serveur ; elles ne suivent pas d'un appareil à l'autre). **Aucune migration.**
- **Supposé, à confirmer** : 100 documents au plus par action (prudence sur la génération des PDF en hébergement gratuit).
- **Vérifié** : 5 tests (sélection, validation + stock, PDF groupé, e-mail, facturation de BL, page et filtres) ;
  navigateur bureau et téléphone sans erreur JavaScript.

### S67 – Saisie protégée (2026-12-25, branche `s67-saisie-protegee` créée depuis `s66-actions-groupees`)
- **Enregistrement automatique** des formulaires de création (devis, commande client, commande fournisseur, facture
  directe, client, article, fournisseur) : la saisie est gardée dans le navigateur moins d'une seconde après chaque
  modification, lignes ajoutées comprises (`wwwroot/js/brouillon.js`).
- **Reprise** : si la page est rouverte (coupure, onglet fermé, téléphone éteint), un bandeau propose « Reprendre la
  saisie » ou « Ignorer ». Les lignes sont recréées puis remplies ; la commande client recharge ses lignes elle-même.
- **Brouillon effacé** dès que le document est enregistré (page suivante différente) ; gardé si le serveur renvoie
  la page avec une erreur. Oublié après 7 jours. Jamais de mot de passe ni de jeton ; rien n'est envoyé au serveur.
- **Avertissement avant de quitter** une page modifiée non enregistrée (création et modification). Les pages de
  modification n'ont pas de reprise automatique, pour ne pas remettre d'anciennes valeurs sur un document qui a pu changer.
- **Vérifié** : navigateur (facture directe 2 lignes, devis 2 lignes, commande client, « Ignorer », effacement après
  création d'un client, alerte au rechargement) ; 5 tests de page ; suite SQLite 1259 réussis / 97 ignorés.

### S68 – Application installable (2026-12-25, branche `s68-application-installable` créée depuis `s67-saisie-protegee`)
- **Manifeste** (`wwwroot/manifest.webmanifest`) et **icônes** (`wwwroot/icones/`, logo du menu) : l'application
  s'installe sur l'écran d'accueil du téléphone, de la tablette ou de l'ordinateur et s'ouvre en plein écran.
  Raccourcis (appui long sur l'icône) : Mes clients, Mes livraisons, Vente au comptoir, Factures.
- **Bouton « Installer l'application »** dans le menu, visible seulement quand le navigateur le propose
  (Chrome, Edge, Samsung Internet). Sur iPhone : Partager → « Sur l'écran d'accueil » (icône Apple fournie).
- **Ouverture selon le profil** (`/Compte/Demarrer`) : livreur → ses livraisons, commercial → ses clients, client
  revendeur → portail, autres → accueil ; connexion demandée si besoin. Règle commune avec la connexion (`Roles.Accueil`).
- **Service worker sur tout le site** (version v3) : sans réseau, une page claire « Pas de réseau » au lieu de
  l'erreur du navigateur ; les pages « Mes clients » déjà ouvertes restent disponibles (S49). Aucune donnée gardée en plus.
- **Vérifié** : Chrome ne signale aucune erreur d'installabilité ni de manifeste ; page hors ligne ; 7 tests ;
  84 pages du menu sans blocage CSP ni erreur JavaScript ; suites SQLite 1266 réussis / 97 ignorés, PostgreSQL 100.
- **Non vérifié** : l'installation réelle sur un téléphone Android et un iPhone (à faire sur le site en ligne, en HTTPS).

### S69 – Finitions des écrans, téléphone et PC (2026-12-25, branche `s69-finitions-ecrans` créée depuis `main`)
- **Zoom de l'iPhone** : Safari agrandissait la page dès qu'on touchait un petit champ (moins de 16 px), et la page
  restait zoomée et coupée à droite (cas signalé sur l'inventaire). Tous les champs passent à 16 px sur téléphone.
- **Inventaire** : la case « Compté » est alignée à droite comme les autres valeurs (elle gardait la largeur de
  colonne du PC) ; le pied (résumé, validation) ne cache plus la liste sur téléphone.
- **Fiches sur téléphone** : la liste des factures (cases à cocher S66), les tableaux de détail (avoir, fournisseur,
  règlements, rapprochement bancaire, utilisateurs, taux de TVA) et les tableaux de saisie de lignes (devis, commandes,
  factures) s'affichent en fiches au lieu de déborder ; lignes de total sur une ligne ; lignes ajoutées après coup comprises.
- **Mise en page** : boutons d'en-tête deux par ligne, filtres en grille régulière, périodes « Du … au … » alignées,
  rangées de boutons qui passent à la ligne, champs trop étroits élargis, bloc « Mes vues » masqué quand il est vide.
- **Cohérence** : action principale toujours en bleu (fin des boutons verts isolés), boutons des catégories remis au
  style commun, libellés « DateCommande » / « ClientId » remplacés par des libellés français, page Confidentialité
  rédigée en français (elle affichait le texte anglais du modèle de départ).
- **Vérifié** : contrôle automatique de 81 pages (et fiches) à 320, 390 et 1366 px de large : 0 débordement ;
  revue visuelle des captures ; 84 pages du menu sans erreur ; suites SQLite 1266 / PostgreSQL 100 réussis.
- **Non vérifié** : rendu sur un vrai iPhone (le zoom automatique de Safari ne se reproduit pas dans le navigateur de test).
- **Reste** : champ « Remise » de la nouvelle commande client un peu étroit à 320 px (83 px, lisible).

### S70 – Coût de revient des importations (2026-12-25, branche `s70-cout-revient-import` créée depuis `main`)
Demande d'un utilisateur (grossiste importateur) : coefficient de coût de revient calculé à partir de charges fixes et
variables, pour obtenir le prix d'achat importation HT. Ses réponses : répartition par valeur, poids, volume ou quantité
selon l'opération (voitures → valeur, marbre et carrelage → poids) ; une répartition par opération d'importation (conteneur,
palettes, cartons) ; droits et taxes par code NGP selon la nature et la provenance ; but : connaître le vrai coût. Tout est paramétrable.
- **Dossier d'importation** (Achats → Importations) : articles (saisis ou repris d'une commande fournisseur), prix dans la
  devise de l'achat et cours de l'opération, poids, volume, code NGP ; charges **fixes** (montant total réparti selon valeur,
  poids, volume ou quantité) ou **variables** (% de la valeur, ou DT par kg, par m³, par unité) ; case « valeur en douane ».
  Calcul en direct à la saisie, recalculé par le serveur ; fiche avec coût unitaire et coefficient par article, détail des
  charges, droits par code NGP, export Excel, impression.
- **Nomenclature NGP** : codes, taux de droits et taxes non récupérables, taux particulier par provenance. Aucun taux fourni.
- **Fiche article** : code NGP, poids et volume unitaires (proposés dans les dossiers).
- **Clôture** : coûts figés ; option « mettre à jour le prix d'achat des articles ». La validation d'une réception d'une
  commande liée reprend le coût du dossier (au lieu du prix + frais d'approche du bon), donc le coût moyen du stock aussi.
  Un dossier déjà repris par une réception ne peut plus être rouvert.
- **Paramètre** : répartition proposée pour une nouvelle charge (Société → Achats).
- **Migration** : 5 tables (`DossiersImport`, `LignesDossierImport`, `ChargesDossierImport`, `CodesNgp`,
  `TauxNgpProvenances`) et 5 colonnes ajoutées (`Articles.CodeNgp`, `PoidsUnitaireKg`, `VolumeUnitaireM3`,
  `LignesBonReception.DossierImportId`, `ParametresSociete.CleRepartitionImport`) ; rien de supprimé ni modifié ;
  script `docs/migrations/S70-importations.sql`, appliqué au démarrage (Base__MigrationAuto).
- **Vérifié** : calcul testé sur un exemple fait à la main (4 charges, 2 codes NGP) et répartitions justes au millime ;
  parcours complet sur PostgreSQL local (saisie, fiche, clôture, réouverture, reprise à la réception) ; aperçu en direct
  identique au calcul du serveur ; écrans contrôlés à 320, 390 et 1366 px ; tests SQLite 1274 / PostgreSQL 100 réussis.
- **Supposé, à confirmer (comptable ou transitaire)** :
  - un seul taux « droits et taxes non récupérables » par code NGP (droit de douane, droit de consommation… cumulés) ;
    la TVA payée à l'importation, récupérable, n'entre pas dans le coût ;
  - les droits se calculent sur la valeur en douane = valeur des marchandises + charges cochées (souvent fret et assurance) ;
  - les montants des charges sont saisis en dinars ;
  - coefficient = coût de revient ÷ valeur d'achat convertie en dinars ;
  - une réception validée **avant** la clôture du dossier n'est pas revalorisée (seules les réceptions suivantes reprennent le coût).
