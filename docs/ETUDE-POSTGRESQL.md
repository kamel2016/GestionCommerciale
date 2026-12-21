# Étude : passage de SQL Server à PostgreSQL

- **Date** : 2026-12-21
- **Base étudiée** : branche `s17-reporting` (commit `48897c4`), qui contient toutes les branches de sprint précédentes.
- **Méthode** : lecture du code uniquement. Aucune base n'a été créée, modifiée ou migrée. Aucun code n'a été changé.
- **Légende** : **[V]** vérifié dans le code ; **[S]** supposé, à prouver par le test indiqué.

---

## 1. Résumé

| Question | Réponse |
|---|---|
| Faisable ? | Oui. Les dépendances à SQL Server sont peu nombreuses et bien localisées [V]. |
| Charge | **8,5 à 11 jours** (confiance moyenne). |
| Moment favorable | Maintenant : la base est locale, aucune donnée réelle n'est à transférer. |
| Plus gros risques | 1) Recherches et unicité sensibles aux majuscules. 2) Contrôle de concurrence (`RowVersion`). 3) Dates `DateTime.Now`. Tous ont une solution connue et un test associé. |
| Garder SQL Server en parallèle ? | **Déconseillé.** Il faudrait deux chaînes de migrations et deux séries de tests, en permanence. |

---

## 2. Inventaire des dépendances à SQL Server

### 2.1 SQL écrit à la main (2 endroits) [V]

| Fichier | Ce qu'il fait | Équivalent PostgreSQL |
|---|---|---|
| `Services/NumerotationService.cs` (l. 26-34) | `MERGE SequencesDocument WITH (UPDLOCK, HOLDLOCK) … OUTPUT inserted.DernierNumero` : numéro suivant sans trou, verrouillé jusqu'à la fin de la transaction | `INSERT INTO "SequencesDocument" (…) VALUES (…, 1) ON CONFLICT ("TypeDocument","Exercice") DO UPDATE SET "DernierNumero" = "SequencesDocument"."DernierNumero" + 1 RETURNING "DernierNumero"`. La ligne reste verrouillée jusqu'à la fin de la transaction : même garantie, pas de trou. |
| `Services/BonLivraisonService.cs` (l. 88-97) | `SELECT Id … FROM CommandesClient WITH (UPDLOCK, HOLDLOCK) WHERE Id = …` : sérialise les BL d'une même commande. Désactivé hors SQL Server (`IsSqlServer()`). | `SELECT "Id" FROM "CommandesClient" WHERE "Id" = … FOR UPDATE`. Remplacer le test `IsSqlServer()` par `IsNpgsql()`. |

### 2.2 Reconnaissance des erreurs par code SQL Server (5 fichiers) [V]

| Fichier | Code SQL Server | Code PostgreSQL (`PostgresException.SqlState`) |
|---|---|---|
| `Helpers/ErreursSql.cs` l. 16 | 1205 (interblocage) | `40P01` |
| `Services/FactureService.cs` l. 404 | 2601/2627 (doublon) + nom d'index | `23505` + `ConstraintName` |
| `Services/ClientService.cs` l. 191 | 547 (clé étrangère) | `23503` |
| `Services/ClientService.cs` l. 291 | 2601/2627 sur `IX_Clients_Code` | `23505` + `ConstraintName` |
| `Services/BonLivraisonService.cs` l. 261 | 2601/2627 sur `IX_BonsLivraison_Numero` | `23505` + `ConstraintName` |
| `Services/ArticleService.cs` l. 281 | 2601/2627 + nom d'index | `23505` + `ConstraintName` |

Proposition : regrouper ces cas dans `ErreursSql` (`EstDoublon(ex, nomIndex)`, `EstCleEtrangere(ex)`, `EstInterblocage(ex)`). Les services ne connaîtront plus aucun code d'erreur. Le contrôle passe par `ConstraintName` plutôt que par le texte du message, ce qui est plus fiable [S, test T5].

### 2.3 Configuration du modèle [V]

| Élément | Où | Changement |
|---|---|---|
| Index filtrés, syntaxe `[Colonne]` et `= 1` | `ApplicationDbContext.cs` l. 148, 155, 303, 348 ; `ArticleConfiguration.cs` l. 28 | `"Colonne"` et `= true`, par exemple `"CodeBarre" IS NOT NULL`, `"Actif" = true` |
| `HasDefaultValueSql("SYSUTCDATETIME()")` | `ArticleConfiguration.cs` l. 24 | `now() at time zone 'utc'` (ou `now()`, selon la décision D4) |
| `[Column(TypeName = "nvarchar(3)")]` | `Models/Devise.cs` l. 19 | Supprimer l'attribut et utiliser `[MaxLength(3)]` |
| `[Timestamp] byte[] RowVersion` (rowversion) | `Facture`, `Avoir`, `SequenceDocument`, `Article`, `MouvementStock` | PostgreSQL n'a pas de rowversion. Remplacer par `uint RowVersion` marqué `[Timestamp]`, que Npgsql relie à la colonne système `xmin` [S, test T6]. Aucune page ne renvoie `RowVersion` dans un formulaire [V], l'impact se limite aux modèles et à un test (`ArticleServiceCreationTests.cs` l. 335). |
| `TimeSpan HeureReception` (type `time`) | `Models/BonReception.cs` l. 25 | Forcer le type `time` (par défaut, Npgsql choisit `interval`) |
| Données initiales avec identifiants imposés (`HasData`) | `TauxTva` (4 lignes), `Devise` (3 lignes) | Après une insertion avec identifiant imposé, PostgreSQL ne fait pas avancer le compteur : le prochain ajout sans identifiant entrerait en collision. Aucun écran n'en ajoute aujourd'hui [V], mais il faut recaler le compteur dans la migration initiale [S, test T9]. |

### 2.4 Types de colonnes (instantané du modèle) [V]

| SQL Server | Nombre | PostgreSQL | Remarque |
|---|---|---|---|
| `decimal(p,s)` | 90 | `numeric(p,s)` | Équivalent exact. Les montants à 3 décimales sont conservés. |
| `nvarchar(n)` / `nvarchar(max)` | 102 / 14 | `varchar(n)` / `text`, ou `citext` (voir 2.5) | — |
| `bit` | 28 | `boolean` | — |
| `datetime2` | 39 | `timestamp without time zone` | Voir 2.6 |
| `datetimeoffset` | 1 (Identity : `LockoutEnd`) | `timestamp with time zone` | `DateTimeOffset.MaxValue` sert à désactiver un compte (`GestionComptes.cs` l. 22) [S, test T8] |
| `rowversion` | 5 | `xmin` | Voir 2.3 |

### 2.5 Majuscules et minuscules : le piège principal [V + S]

SQL Server, avec sa collation par défaut `…_CI_AS`, **ignore les majuscules** dans les comparaisons, les recherches et les index uniques [S : collation par défaut de LocalDB, à confirmer sur votre base]. PostgreSQL **les distingue**. Sans précaution :

- **Recherches** : 29 fichiers utilisent `Contains()` ou `EF.Functions.Like` dans une requête [V], par exemple `Pages/Clients/Index.cshtml.cs` l. 70-77. « dupont » ne trouverait plus « Dupont ».
- **Unicité** : `Article.Reference` est saisie à la main avec un index unique [V]. « REF-01 » et « ref-01 » deviendraient deux articles différents. Même chose pour les contrôles applicatifs `Categories.Code`, `Fournisseurs.Nom` et `Fournisseurs.Email` (`Pages/Categories/Create.cshtml.cs` l. 44, `Pages/Fournisseurs/Create.cshtml.cs` l. 47).

**Solution recommandée : le type `citext`** (extension standard de PostgreSQL) pour toutes les colonnes de texte, posé par une convention unique dans `ConfigureConventions`. Comparaisons, `LIKE`, `strpos` et index uniques ignorent alors les majuscules : c'est le comportement actuel de SQL Server. Le code des pages ne change pas, et les tests SQLite ne sont pas touchés [S, tests T3 et T4].

- Inconvénient : `citext` n'a pas de longueur maximale. La limite reste contrôlée par l'application (`[StringLength]`), pas par la base.
- Alternative : `citext` seulement sur les colonnes recherchées ou uniques. C'est moins simple et le risque d'oubli est plus grand.

### 2.6 Dates [V + S]

- 114 appels à `DateTime.Now` / `DateTime.Today`, aucun `DateTime.UtcNow` [V].
- Depuis la version 6, Npgsql refuse d'enregistrer une date « locale » dans une colonne `timestamp with time zone`.
- **Solution recommandée** : convention qui mappe tous les `DateTime` vers `timestamp without time zone`. C'est exactement le comportement actuel de `datetime2`, et les 114 appels restent inchangés [S, test T7].
- Passer à l'heure UTC partout serait plus propre, mais c'est un autre chantier, sans rapport avec la base.

### 2.7 Comportement des transactions [S]

- SQL Server, en `READ COMMITTED` sans option RCSI, **bloque** certaines lectures. PostgreSQL ne bloque jamais une lecture (MVCC).
- Les deux endroits qui ont besoin d'un verrou le posent déjà explicitement (2.1). Les mises à jour du stock sont protégées par `RowVersion` [V].
- Je n'ai trouvé aucun autre endroit qui compte sur une lecture bloquante, mais ce n'est pas prouvable par la seule lecture. **Ce sont les tests de concurrence portés (T1, T2, T6) qui trancheront.**
- 11 transactions explicites (`BeginTransactionAsync`), toutes au niveau d'isolation par défaut [V] : pas de changement nécessaire.

### 2.8 Tri alphabétique [S]

- 14 tris par nom ou désignation [V].
- Si la base PostgreSQL est créée avec la locale `C`, fréquente dans les images Docker, « École » se range après « Zoé ».
- Il faut créer la base avec une collation française ICU (`fr-TN` ou `fr-FR`, PostgreSQL 15 et plus) [test T10].
- **Information manquante** : un hébergeur géré (Render ou autre) permet-il de choisir la locale ? À vérifier chez l'hébergeur retenu.

### 2.9 Noms de tables

Conserver les noms actuels (`"CommandesClient"`, en casse mixte). Aucun code applicatif ne change. En contrepartie, tout SQL écrit à la main doit mettre les noms entre guillemets :

- 2 requêtes applicatives (2.1) ;
- le test `FactureNumerotationTests.cs` l. 173 (`UPDATE Factures …`) ;
- le script `docs/reprise_compteurs_sequences.sql` (43 lignes, à réécrire).

### 2.10 Ce qui ne change pas [V]

- ASP.NET Identity : pris en charge par Npgsql.
- Le journal des actions (`InterceptionJournal`) : intercepteur EF générique, sans SQL.
- L'import Excel, les rapports (aucune fonction SQL propre à SQL Server, aucun `EF.Functions.DateDiff…`), les PDF.
- Les 842 tests qui tournent sur SQLite.

---

## 3. Décisions à prendre avant de coder

| # | Décision | Recommandation |
|---|---|---|
| D1 | Abandonner SQL Server, ou garder les deux bases ? | Abandonner. |
| D2 | Version de PostgreSQL | 16 ou 17, selon l'hébergeur et les postes Windows des clients. |
| D3 | `citext` sur toutes les colonnes de texte, ou seulement sur certaines ? | Toutes. |
| D4 | Dates : `timestamp without time zone` (comportement actuel) ou passage à UTC ? | Comportement actuel. L'UTC sera un chantier séparé. |
| D5 | Les 32 migrations SQL Server : les supprimer, ou les archiver hors du projet ? | Les archiver dans `docs/archives/migrations-sqlserver/`. **CLAUDE.md impose votre accord pour toute suppression.** |
| D6 | Tests | Garder SQLite pour les tests rapides. Remplacer les 63 tests SQL Server par des tests PostgreSQL, exécutés aussi dans l'intégration continue (GitHub Actions avec un service `postgres`). |

---

## 4. Tests à écrire avant le code

Ils tournent sur une **base PostgreSQL jetable**, avec les mêmes garde-fous que l'actuel `SqlServerJetable.cs` : serveur local uniquement, nom de base préfixé `GestionCommerciale_Test_`, suppression à la fin, jamais la base de développement. Ils sont activés par `GC_TESTS_POSTGRES=1`.

| # | Test | Ce qu'il prouve |
|---|---|---|
| T1 | Deux transactions demandent un numéro de facture en même temps : numéros distincts et consécutifs. Une transaction annulée ne laisse pas de trou. Un nouvel exercice repart à 1. | La numérotation fonctionne (2.1) |
| T2 | Deux BL concurrents sur la même commande ne dépassent jamais la quantité commandée | Le verrou de commande fonctionne (2.1, 2.7) |
| T3 | Créer « ref-01 » quand « REF-01 » existe est refusé avec le message métier | L'unicité ignore les majuscules (2.5) |
| T4 | Rechercher « dupont » trouve « Dupont » (clients, articles, factures) | La recherche ignore les majuscules (2.5) |
| T5 | Deux factures non annulées sur le même BL : la seconde est refusée avec le message métier. Après annulation, une nouvelle facture est acceptée. | Index filtré et reconnaissance des erreurs (2.2, 2.3) |
| T6 | Deux modifications concurrentes du stock d'un article : la seconde lève `DbUpdateConcurrencyException` | `xmin` remplace bien `rowversion` (2.3) |
| T7 | Enregistrer `DateTime.Now` puis le relire : même valeur, aucune exception | Les dates (2.6) |
| T8 | Désactiver un compte (`LockoutEnd = MaxValue`), le relire : il est toujours désactivé | `datetimeoffset` (2.4) |
| T9 | Ajouter un `TauxTva` sans identifiant après la migration initiale : aucune collision | Compteurs recalés après `HasData` (2.3) |
| T10 | Trier « Zoé, École, eau, Fanny » donne « eau, École, Fanny, Zoé » | La collation française (2.8) |
| T11 | Enregistrer `1234,567` en `numeric(18,3)` le restitue exactement | Les montants (2.4) |
| T12 | Supprimer un client qui a des factures est refusé avec le message métier | Erreur de clé étrangère (2.2) |
| T13 | Les 63 tests SQL Server actuels, portés un par un | Non-régression |

---

## 5. Découpage en lots et charge

| Lot | Contenu | Charge |
|---|---|---|
| 0 | Valider les décisions D1 à D6 | 0,5 j |
| 1 | Paquet `Npgsql.EntityFrameworkCore.PostgreSQL` 9.0.x (aligné sur EF Core 9.0.7), `UseNpgsql` dans `Program.cs`, chaîne de connexion par variable d'environnement, `appsettings` sans LocalDB | 0,5 j |
| 2 | Modèle : index filtrés, valeur par défaut, `Devise`, `RowVersion` vers `xmin`, conventions `citext` et dates, `HeureReception`, recalage des compteurs | 1,5 j |
| 3 | SQL écrit à la main : numérotation et verrou de commande, avec T1 et T2 | 1 j |
| 4 | Erreurs : `ErreursSql` centralisé, 5 fichiers, avec T5 et T12 | 1 j |
| 5 | Migrations : archiver les anciennes (après votre accord), nouvelle `InitialCreate` PostgreSQL, relue avec vous avant toute application, script de reprise des compteurs réécrit | 0,5 à 1 j |
| 6 | Tests : base jetable PostgreSQL, port des 63 tests, intégration continue GitHub Actions | 2 à 3 j |
| 7 | Recherche et tri : vérifier les 29 fichiers de recherche avec `citext`, collation française, T3, T4, T10 | 0,5 à 1 j |
| 8 | Exploitation : sauvegarde (`pg_dump`) et restauration testée, notes d'installation (serveur Windows et hébergement) | 1 j |
| **Total** | | **8,5 à 11 jours** |

Confiance moyenne. La part la plus incertaine est le lot 6 : le port des tests de concurrence peut faire apparaître des différences de comportement non anticipées (2.7).

---

## 6. Risques et parades

| Risque | Probabilité | Parade |
|---|---|---|
| Une partie du code comptait sans le dire sur une lecture bloquante de SQL Server | Faible | Tests T1, T2, T6 ; verrou explicite `FOR UPDATE` si besoin |
| Oubli d'une colonne sensible aux majuscules | Moyenne sans convention, faible avec | Convention `citext` globale ; T3, T4 |
| L'hébergeur ne permet pas de choisir la collation | Inconnue | Collation ICU posée colonne par colonne en dernier recours ; T10 |
| Différence de comportement non couverte par les tests SQLite | Moyenne | Les tests PostgreSQL tournent dans l'intégration continue à chaque commit |
| Données réelles saisies entre-temps sur SQL Server | Aujourd'hui nulle | Faire la bascule avant toute saisie réelle |

**Retour arrière** : sans donnée réelle, revenir en arrière revient à rester sur la branche actuelle. La migration se fait sur une branche dédiée et n'est fusionnée qu'avec votre accord.

---

## 7. Ce que cette étude ne couvre pas

- Le choix entre SaaS et installation chez le client. L'étude montre seulement que PostgreSQL convient aux deux.
- Le choix de l'hébergeur, son coût et sa politique de sauvegarde : **information manquante**.
- Le passage des dates en UTC (décision D4).
