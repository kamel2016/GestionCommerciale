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
- **Avant tout déploiement sur une base existante : rejouer la reprise des compteurs de numérotation** (`docs/reprise_compteurs_sequences.sql`, testée sur SQL Server réel). Pour chaque type de document numéroté par la table `SequencesDocument` (BL, FAC, DEV, CC au format `CC-AAAA-NNNNN`) et chaque exercice, elle fixe `DernierNumero` = max(valeur actuelle, plus grand numéro déjà émis) : elle ne diminue jamais un compteur, elle est idempotente, elle ne touche à aucun document, elle ignore les numéros de format inconnu. Procédure : sauvegarde `COPY_ONLY` vérifiée, exécution (`sqlcmd -S <serveur> -d <base> -E -i docs\reprise_compteurs_sequences.sql`), relecture de la sortie (lignes créées ou relevées). **Pourquoi** (incident du 2026-11-21) : le BL-2026-00001 a été numéroté le 2026-11-05 par l'ancienne méthode (recherche du dernier numéro par préfixe), avant la création de la table de séquences (migration du 2026-11-08) ; aucun compteur `BL` n'a donc jamais été initialisé, et la création d'un BL produisait de nouveau `BL-2026-00001` : doublon. La base de dev n'a pas encore été corrigée (en attente de confirmation, après sauvegarde fraîche).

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
- **Reste à faire (S10)** [déduit de l'audit, non revérifié dans le code, sauf mention] : facture directe pour le client passager (traitée le 2026-12-15, S10d, voir plus bas) ; facture mensuelle depuis plusieurs BL ; modification du brouillon ; échéance selon `Client.DelaiPaiement` (aujourd'hui 30 jours fixes [vérifié]) ; une seule numérotation : traité pour les factures le 2026-12-15 (lot 1 du plan a), voir plus bas) ; retenue à la source (S11) : dette connue documentée par un test (`ResteAPayer` déduit deux fois la retenue) ;  `ParametresSociete.FodecDefaut` n'a plus aucun effet (libellé de la page de paramètres adapté) ; aucun article n'est marqué FODEC (à renseigner selon le comptable) ; devis vers commande : `TauxTVA` à 0 et remise perdue (voir S7bis) ; facture annulée et avoir : S13.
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
- **[2026-12-15] S10d : facture directe pour le client passager (branche `s10d-facture-directe`, à partir de `s10c-numerotation`, NON commitée)** [vérifié par `dotnet test` : 629 réussis, 47 ignorés dont les tests SQL Server, 0 échec ; avec `GC_TESTS_SQLSERVER=1` : 678 sur 678 réussis, base jetable supprimée ensuite ; page ouverte en lecture seule : HTTP 200] :
  1. **Création** (`FactureService.CreerDirecteAsync`, page `Factures/CreateDirecte`, bouton « Facture directe » dans la liste) : client passager ACTIF seulement (un client en compte est refusé : il passe par les BL) ; lignes = article et quantité ENTIÈRE > 0 ; prix de vente HT, TVA et marquage FODEC de l'article copiés puis figés (règle de calcul 2, `CalculTotaux`, un timbre) ; un même article saisi deux fois donne une ligne ; échéance = jour de création (paiement comptant). Aucune remise. Pas de migration.
  2. **Sortie de stock à la VALIDATION de la facture** (décision de l'utilisateur, 2026-12-15) : nouveau type de mouvement `SortieFacture` (sens -1, valeur 9 : colonne entière, aucune migration), quantité positive, référence = numéro de facture, `SourceType` « Facture ». Seulement pour une facture de règle 2 SANS bon de livraison ; une facture issue d'un BL ne touche jamais au stock (le BL l'a déjà fait). Tout le stock est contrôlé avant la moindre écriture : un stock insuffisant refuse la validation sans numéro, sans mouvement, sans sortie. Annuler un brouillon ne touche pas au stock.
  3. **Concurrence** [vérifié sur SQL Server réel, 5 tours] : deux validations simultanées qui demandent tout le stock d'un même article : une seule gagne, le stock reste à 0 (jamais négatif), un seul mouvement, la perdante est refusée par le jeton de version de l'article, rend son numéro et reste brouillon.
  4. **Non traité, à décider** : remise par défaut du client (`RemiseDefaut`) non appliquée ; prix modifiable à la saisie non prévu (prix de l'article) ; retour de stock si une facture directe validée est corrigée : passera par l'avoir (S13), qui devra restituer le stock ; facture mensuelle (BL de clients en compte) et modification d'un brouillon : suite de S10.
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

### S12 – PDF et mentions légales
- **Objectif** : facture imprimable et conforme.
- **À faire** : lire les paramètres de la société (nom, matricule, adresse, logo) ; mentions légales validées par le comptable ; récapitulatif de TVA par taux ; FODEC ; montant en lettres ; « net à payer » correct ; archivage du PDF figé à la validation ; formats de nombres indépendants du serveur. [déduit de l'audit du 2026-11-15, non revérifié dans le code]
- **Effort** : M.
- **Test à la main** : comparer un PDF avec un exemple validé par le comptable.

### S13 – Avoirs
- **Objectif** : corriger une facture validée sans la modifier.
- **À faire** : modèle, numérotation, lien avec la facture d'origine, retour de stock éventuel, impact sur le solde client, PDF. [déduit de l'audit du 2026-11-15, non revérifié dans le code]
- **Prérequis** : règles d'avoir validées par le comptable.
- **Effort** : G.

### S14 – Sécurité
- **Objectif** : accès contrôlé et traçable avant toute vraie donnée.
- **À faire** : authentification, rôles, `[Authorize]` sur toutes les pages, protection des paramètres fiscaux et des PDF ; journal d'audit (qui, quand, quoi) sur validations, annulations, règlements et paramètres ; seed de paramètres factices retiré ; `Migrate()` et configuration par environnement.
- **Effort** : G.

### S15 – Import Excel
- **Objectif** : reprendre les données existantes.
- **À faire** : import des articles, clients et fournisseurs avec contrôle, rapport d'erreurs et mode simulation avant écriture.
- **Contrainte (règle code-barres, voir S4)** : l'import des articles doit écrire par `ArticleService.CreerAsync` / `ModifierAsync` (jamais directement dans `Articles`), pour bénéficier du nettoyage, de la validation et du traitement des doublons et des courses. En particulier, une cellule de code-barres vide ou blanche doit devenir NULL (le service le fait) : l'index unique refuse deux chaînes vides.
- **Effort** : G.

### S16 – Reporting
- **Objectif** : tableaux de bord utiles.
- **À faire** : ventes, balance âgée, stock et valorisation, TVA, retenues à la source ; exports.
- **Effort** : G.

### S17 – Audit final et exploitation
- **Objectif** : produit livrable.
- **À faire** : audit de performance (pagination, projections, `AsNoTracking`), nettoyage du code mort et de l'encodage, `Dockerfile` et configuration, journalisation, revue de sécurité, tests de bout en bout.
- **Rappel** : la sauvegarde SQL Server reste une tâche d'exploitation, hors développement.
- **Effort** : M.
