# Note de décision : précisions decimal (écart S2)

Statut : **décision prise pour la base de DEV uniquement et exécutée (voir la section 7) ; document NON commité.** Rédigé le 2026-11-19 à partir du dépôt au commit `09f40bb` (branche `s4-articles`).
Les sections 1 à 6 décrivent l'analyse et les options AVANT la décision ; la section 7 consigne ce qui a été décidé et fait. Aucune migration S2 n'est écrite dans le dépôt (l'option « migration manuelle » n'a pas été retenue).
Légende : **[vérifié]** = constaté par requête ou commande ; **[déduit]** = raisonnement, non prouvé.

## 1. Constat

### 1.1 L'écart sur 9 colonnes
| Table | Colonnes | Modèle et chaîne de migrations | Base de dev |
|---|---|---|---|
| `BonsReception` | `MontantHT`, `MontantTVA`, `MontantTTC` | `decimal(18,3)` | `decimal(18,2)` |
| `CommandesClient` | `MontantHT`, `MontantTVA`, `MontantTTC` | `decimal(18,3)` | `decimal(18,2)` |
| `CommandesFournisseur` | `MontantHT`, `MontantTVA`, `MontantTTC` | `decimal(18,3)` | `decimal(18,2)` |

- **[vérifié]** La chaîne des 19 migrations appliquée sur une base vide jetable (SQL Server 13.0.4001, LocalDB) donne `decimal(18,3)` pour ces 9 colonnes. La base de dev a `decimal(18,2)`. Tout le reste du schéma est identique (24 tables, 296 colonnes en nombre, 68 index, 74 colonnes d'index, 32 clés étrangères, valeurs par défaut).
- **[vérifié]** Les fichiers de migration disent `decimal(18,3)` : `InitialCreate` (lignes 147-149 et 217-219) et `AddBonReception` (lignes 25-27).
- **[déduit, non prouvé]** Cause probable : la base de dev a été créée avec une **version antérieure** de `InitialCreate` (montants en `(18,2)`), modifiée ensuite après avoir été appliquée. Rien dans le dépôt ne permet de le prouver (l'historique git ne contient pas l'état antérieur).

### 1.2 Données concernées dans la base de dev [vérifié]
| Table | Lignes | Somme HT | Somme TVA | Somme TTC |
|---|---|---|---|---|
| `BonsReception` | 0 | - | - | - |
| `CommandesClient` | 3 (toutes à zéro, créées du 16/10 au 05/11/2026) | 0,00 | 0,00 | 0,00 |
| `CommandesFournisseur` | 1 (créée le 24/10/2026) | 105,00 | 21,00 | 126,00 |

- La colonne étant en `(18,2)`, **aucune valeur ne peut avoir de 3e décimale** : le comptage « valeurs avec une 3e décimale non nulle » donne 0, ce qui ne prouve ni n'exclut un arrondi passé.
- Pour la seule commande fournisseur avec montants, le total d'en-tête (105,00) égale la somme de ses lignes (105,00) : aucun indice d'arrondi.
- Aucune contrainte `DEFAULT`, aucun index et aucune colonne calculée sur ces 9 colonnes.

### 1.3 Conséquence
Tant que les colonnes restent en `(18,2)`, un montant calculé avec 3 décimales (le dinar a 3 décimales) est **arrondi silencieusement** à l'enregistrement. Aujourd'hui la perte est nulle faute de données réelles.

### 1.4 Incohérence plus large entre colonnes monétaires [vérifié, chaîne et base de dev]
La précision n'est pas homogène : prix des articles `(18,3)` ; en-têtes ci-dessus `(18,3)` dans la chaîne ; **lignes de commande** (`LignesCommandeClient.MontantLigne`, `PrixUnitaire`, `LignesCommandeFournisseur.MontantLigne`, `PrixUnitaire`) en `(18,2)` dans la chaîne comme dans la base ; `LignesBonReception.PrixUnitaireHT` `(18,3)`. Aligner les 9 colonnes d'en-tête ne règle donc pas le niveau « lignes » : une décision métier est nécessaire (combien de décimales pour les montants, partout ?).

## 2. Option recommandée : recréer la base de dev depuis la chaîne

À utiliser **seulement pour la base de dev** (jamais pour une base contenant des données réelles).

1. **Sauvegarde manuelle** de la base de dev (`BACKUP DATABASE`), vérifiée (restauration d'essai dans une base jetable).
2. **Export des données de test à conserver** (aujourd'hui : 6 articles, 1 commande fournisseur et ses lignes, 3 commandes client à zéro, 1 ligne de paramètres société, 4 taux de TVA fournis par la migration). Rien n'est supprimé sans votre accord explicite.
3. **Créer une NOUVELLE base** (nom distinct), sans supprimer l'ancienne : `dotnet ef database update` sur la chaîne complète, après affichage du script et accord. La chaîne réintégrée (commit `3ddb9d5`) se construit sur base vide (vérifié).
4. Rejouer les données de test, repointer la chaîne de connexion de dev, vérifier avec l'empreinte du schéma (même requête que celle utilisée pour le constat : elle doit alors être identique à la chaîne).
5. Appliquer ensuite `UniciteCodeBarre` (étape 4), avec ses prérequis écrits (sauvegarde, 4 requêtes de contrôle).
6. Supprimer l'ancienne base **seulement sur demande explicite**.

**Avantages :** aucune migration manuelle ; la base de dev devient identique à la chaîne (corrige aussi tout écart de schéma non vu par l'empreinte) ; éprouve `database update` sur une base vide.
**Inconvénients :** les données de test non exportées sont perdues ; le journal `__EFMigrationsHistory` repart propre (19 puis 20 lignes) ; **ne s'applique pas à la production**.

## 3. Option alternative : migration manuelle S2 avec garde-fou Down

- `dotnet ef` **ne peut pas la générer** : le modèle et le snapshot sont déjà en `(18,3)`, donc `migrations add` produit une migration vide. Elle s'écrit à la main (`AlterColumn`).
- Sur une base neuve (chaîne complète) l'`Up` est sans effet. Sur une base en `(18,2)` il élargit les colonnes sans perte.
- Brouillon (non écrit dans le dépôt ; produit dans une copie jetable) :

```csharp
private static readonly string[] Tables = { "BonsReception", "CommandesClient", "CommandesFournisseur" };
private static readonly string[] Colonnes = { "MontantHT", "MontantTVA", "MontantTTC" };

protected override void Up(MigrationBuilder migrationBuilder)
{
    foreach (var table in Tables)
        foreach (var colonne in Colonnes)
            migrationBuilder.AlterColumn<decimal>(name: colonne, table: table, type: "decimal(18,3)",
                nullable: false, oldClrType: typeof(decimal), oldType: "decimal(18,2)");
}

protected override void Down(MigrationBuilder migrationBuilder)
{
    // Garde-fou : 3 -> 2 décimales ARRONDIT (perte d'information). On refuse si une valeur serait modifiée.
    foreach (var table in Tables)
        migrationBuilder.Sql(
            $"IF EXISTS (SELECT 1 FROM [{table}] WHERE [MontantHT] <> ROUND([MontantHT], 2) OR [MontantTVA] <> ROUND([MontantTVA], 2) OR [MontantTTC] <> ROUND([MontantTTC], 2)) " +
            $"THROW 50000, N'Retour arrière refusé : {table} contient des montants à 3 décimales (la conversion en decimal(18,2) les arrondirait).', 1;");

    foreach (var table in Tables)
        foreach (var colonne in Colonnes)
            migrationBuilder.AlterColumn<decimal>(name: colonne, table: table, type: "decimal(18,2)",
                nullable: false, oldClrType: typeof(decimal), oldType: "decimal(18,3)");
}
```
- Script `dotnet ef` obtenu dans la copie jetable : 9 fois (suppression d'une éventuelle contrainte DEFAULT, inexistante ici) `ALTER TABLE [...] ALTER COLUMN [...] decimal(18,3) NOT NULL;` puis l'insertion dans `__EFMigrationsHistory`, le tout dans une transaction. Le `Down` fait d'abord les 3 contrôles `IF EXISTS ... THROW`, puis les 9 `ALTER COLUMN ... decimal(18,2) NOT NULL`.
- **Risque au retour arrière (3 -> 2 décimales)** : SQL Server **arrondit** (demi vers l'extérieur) : 1,235 -> 1,24 ; 1,234 -> 1,23 ; -1,235 -> -1,24 ; 999,999 -> 1000,00 (constaté par `SELECT CAST(...)`). Que `ALTER COLUMN` applique la même règle qu'un `CAST` est **[déduit]**, non testé sur une table. Le garde-fou du `Down` refuse l'opération dès qu'une valeur serait modifiée.

**Avantages :** s'applique à n'importe quelle base, y compris la production ; ne détruit aucune donnée.
**Inconvénients :** migration écrite à la main (revue et tests à prévoir) ; elle n'a de sens que pour les bases créées avec l'ancienne version ; elle ne règle pas l'incohérence du niveau « lignes » (1.4).

## 4. Point production

### 4.1 Fait établi : aucune production n'existe à ce jour
- **Il n'existe ni serveur ni base de production à ce jour.** Aucune requête de contrôle n'a donc été exécutée sur une production.
- Les valeurs précédemment présentées comme venant de la production (liste de migrations, colonnes en `decimal(18,2)`, compteurs 0 / 3 / 1 pour `BonsReception`, `CommandesClient` et `CommandesFournisseur`) **n'ont pas été relevées sur une production** : elles sont identiques à celles de la base de dev et sont à considérer comme **provenant de la dev**. Pour la production, elles sont **non applicables** et ne doivent pas être citées comme un constat de production. Le type des colonnes et les compteurs de la dev figurent en section 1.
- **Conséquence sur l'option recommandée (section 2)** : tant qu'aucune production n'existe, la recréation de la base de dev depuis la chaîne (après sauvegarde des données de test) **ne présente pas de risque pour des données réelles** : il n'y a que des données de test. La sauvegarde et l'export des données de test utiles restent conseillés, et aucune suppression d'ancienne base ne se fait sans accord explicite.
- **Décision sur la précision cible (`decimal(18,2)` ou `decimal(18,3)`)** : elle reste ouverte et **doit être rejouée au moment du premier déploiement, si des montants réels existent à ce moment-là** (relecture comptable, sauvegarde vérifiée et restaurable, tests manuels). Une base de production créée directement depuis la chaîne actuelle aurait les 9 colonnes d'en-tête en `(18,3)` dès le départ ; selon la cause probable (non prouvée) décrite en section 1, l'écart ne concernerait que des bases créées avec une version antérieure de `InitialCreate`, comme probablement la dev.

### 4.2 Liste de contrôle à exécuter AVANT tout futur déploiement
Aucune de ces requêtes n'a été exécutée sur une production (elle n'existe pas). À exécuter en **lecture seule**, sur la base cible, après avoir confirmé noir sur blanc son serveur et son nom, et seulement si une base existe déjà (reprise de données, restauration d'une copie, ou base créée hors de la chaîne). Sur une base neuve créée par la chaîne, les contrôles P3 à P5 sont triviaux (tables vides).

| # | Requête (SELECT) | Résultat attendu / lecture |
|---|---|---|
| P1 | Type des colonnes concernées (`sys.columns` + `sys.types`), dont `TauxRetenueSource` (Fournisseurs, ParametresSociete, BonsReception) et `Taux` (TauxTva) | `(18,2)` pour les 9 montants d'en-tête -> la conversion S2 serait utile ; `(18,3)` -> rien à faire sur ces 9 colonnes |
| P2 | `SELECT MigrationId FROM __EFMigrationsHistory ORDER BY 1`, comparé à la liste des migrations du dépôt **au commit réellement déployé** | doit contenir `20261109184448_AjoutParametres` et `20261111082521_AjoutDevis1` ; vérifier en particulier que `20261115223951_AjoutCodeClientEtModeFacturation` correspond au fichier du dépôt à ce commit (ne pas conclure sans cette comparaison) ; `UniciteCodeBarre` n'y figure que si elle a été appliquée volontairement |
| P3 | Pour `BonsReception`, `CommandesClient`, `CommandesFournisseur` : `COUNT(*)`, `SUM(MontantHT)`, `SUM(MontantTVA)`, `SUM(MontantTTC)` | table vide ou montants de test -> peu de risque ; montants réels -> voir 4.3 |
| P4 | Si P1 = `(18,3)` : lignes dont `MontantX <> ROUND(MontantX, 2)` (3e décimale non nulle) | sans objet si `(18,2)` ; un nombre > 0 prouve que des montants à 3 décimales existent et seraient arrondis par un `Down` |
| P5 | Si P1 = `(18,2)` : écart entre en-tête et lignes (ex. `CommandesFournisseur.MontantHT` contre `SUM(LignesCommandeFournisseur.MontantLigne)`, idem client et bon de réception) | un écart non nul est un **indice** d'arrondi passé |
| P6 | Les 4 requêtes de contrôle du code-barres (voir `ROADMAP.md`, étape 4) | toutes vides avant d'appliquer `UniciteCodeBarre` |

### 4.3 Ce qui changerait si des montants réels existent au moment du déploiement
- **Aucune recréation de la base** ; seule la migration manuelle (section 3) est envisageable, après une **sauvegarde vérifiée et restaurable** (restauration d'essai réussie dans une base jetable), jouée d'abord sur cette copie restaurée.
- Si les colonnes sont en `(18,2)`, des arrondis ont pu déjà se produire et **ne sont pas récupérables** depuis ces colonnes : S2 empêcherait les pertes futures, pas les passées. Une éventuelle reprise (recalcul depuis les lignes et les prix) est une décision métier à part, non proposée ici.
- Fenêtre sans activité (verrou de schéma court sur de petites tables) ; le `Down` refuse de lui-même si des valeurs à 3 décimales existent.
- **Rappel** : la décision sur la précision cible est alors à rejouer (relecture comptable, sauvegarde vérifiée, tests manuels), comme indiqué en 4.1.

## 5. Autres colonnes `decimal` sans précision explicite

Avertissements EF (« No store type was specified for the decimal property ... silently truncated ») relevés sur le modèle actuel.

**Ajoutées à la demande :**
- `TauxRetenueSource` sur trois entités : `ParametresSociete` (**base de dev : `decimal(18,2)`**, 1 ligne), `Fournisseur` et `BonReception`.
- `Taux` sur `TauxTva` (**base de dev : `decimal(18,2)`**, 4 lignes fournies par la migration : 0, 7, 13 et 19 %).
Pour ces deux colonnes, le type effectif est la précision par défaut du fournisseur SQL Server, `(18,2)`, non choisie explicitement : sans risque pour les valeurs actuelles, mais à fixer dans le modèle pour que la précision soit voulue et non subie.

**Liste complète des 19 propriétés concernées (EF) :**
`Facture` : `MontantFodec`, `MontantRetenueSource`, `NetAPayer`, `RemiseGlobalePourcent`, `TimbreFiscal`, `TotalHt`, `TotalTtc`, `TotalTva` ;
`LigneFacture` : `PrixUnitaireHt`, `Quantite`, `RemisePourcent`, `TauxTva`, `TotalHt` ;
`BonReception` : `MontantRetenueSource`, `TauxRetenueSource` ;
`Fournisseur` : `TauxRetenueSource` ;
`ParametresSociete` : `TauxFodec`, `TauxRetenueSource` ;
`TauxTva` : `Taux`.
Les précisions de `Facture`, `LigneFacture`, `ParametresSociete` et `BonReception` avaient été exclues du périmètre S4 (« migration à part ») : elles peuvent être traitées dans la même session S2 ou dans une autre, selon votre décision.

## 6. Décisions attendues
1. **Option** pour la base de dev : recréation (recommandée) ou migration manuelle S2 ?
2. **Périmètre** : seulement les 9 colonnes, ou aussi les taux (`TauxRetenueSource`, `Taux`, `TauxFodec`) et le niveau « lignes » / factures ?
3. **Nombre de décimales cible** pour les montants (3 pour le dinar ?) : décision métier, à confirmer.
4. **Production** : sans objet tant qu'aucune base de production n'existe ; contrôles P1 à P6 (lecture seule) à exécuter avant le premier déploiement (voir 4.2).
5. **Moment** : avant ou après l'étape 6 (Détails réels) ?

## 7. Décision prise et exécution (base de dev uniquement, 2026-11-19)

### 7.1 Décisions
| Point (section 6) | Décision |
|---|---|
| 1. Option pour la base de dev | **Recréation** de la base depuis la chaîne de migrations (option recommandée de la section 2). Pas de migration manuelle S2. |
| 2. Périmètre | Les **9 colonnes d'en-tête** (`MontantHT`, `MontantTVA`, `MontantTTC` de `CommandesClient`, `CommandesFournisseur`, `BonsReception`). Les taux, les lignes et les factures ne sont pas traités. |
| 3. Précision cible | **`decimal(18,3)`**, pour la base de dev uniquement. **Relecture comptable due avant le premier déploiement** : la décision pour une production reste ouverte (voir 4.1). |
| 4. Production | Sans objet : aucune production n'existe. |
| 5. Moment | Fait **avant** l'étape 6 (Détails réels). |

### 7.2 Ce qui a été fait [vérifié]
1. **Sauvegarde et export** (dossier hors dépôt `C:\Users\gachg\sauvegardes\GestionCommerciale\2026-11-19_avant_recreation_decimal`) : sauvegarde complète `COPY_ONLY` avec somme de contrôle (7 428 608 octets, SHA256 `cd2e6663...31e7`), et export en scripts `INSERT` des 25 tables (manifeste `_manifeste.csv`).
2. **Restauration d'essai réussie** dans une base jetable (comptes identiques au manifeste sur 25 tables), base jetable supprimée.
3. **Ancienne base conservée** sous le nom **`GestionCommerciale_OLD_2026-11-19`** (renommée, fichiers renommés en `GestionCommerciale_OLD_2026-11-19.mdf` et `..._log.ldf`). **Elle ne doit pas être supprimée** sans décision explicite.
4. **Recréation** de `GestionCommerciale` par `dotnet ef database update` jusqu'à la 19e migration (`20261115223951_AjoutCodeClientEtModeFacturation`) : **19 migrations**, et les 9 colonnes sont toutes en **`decimal(18,3)`** (0 autre).
5. **Réimport** des données de test (22 tables importées en une transaction, sans `NOCHECK` ; `Devises`, `TauxTva` et l'historique, déjà identiques à l'export, sautés). Contrôles : 25 tables sur 25 conformes au manifeste ; 23 sommes de colonnes `decimal` identiques entre l'ancienne et la nouvelle base (dont `CommandesFournisseur.MontantTTC` = 126) ; `DBCC CHECKCONSTRAINTS` vide ; 32 clés étrangères actives et approuvées.
6. **`UniciteCodeBarre` appliquée ensuite** (après sauvegarde `COPY_ONLY` de la nouvelle base, requêtes de contrôle du code-barres à 0) : historique de **19 puis 20 migrations**, `IX_Articles_CodeBarre` unique avec filtre `([CodeBarre] IS NOT NULL)`. Seule différence de schéma avant/après : cet index (empreinte du schéma identique pour tables, colonnes, colonnes d'index, clés étrangères et valeurs par défaut).

### 7.3 Compteurs d'identité : non reseedés
Aucun `RESEED` n'a été fait. Les compteurs `IDENTITY` de la nouvelle base valent le maximum importé, et sont cohérents (`DBCC CHECKIDENT ... NORESEED`). Trois diffèrent de l'ancienne base, dont le compteur était plus haut que le maximum de la colonne (lignes supprimées pendant des tests) : `ArticleFournisseurs` (ancienne 5, nouvelle 4), `Clients` (2 contre 1), `BonsReception` (11 contre 1, table vide). Conséquence : les prochains identifiants de ces tables peuvent réutiliser des numéros vus dans l'ancienne base ; aucun doublon n'est possible dans la nouvelle base.

### 7.4 Limites
- Décision et exécution valables **pour la base de dev**. Rien n'est établi pour une production (inexistante) ; la précision cible y reste à décider après **relecture comptable**.
- Les lignes de commande (`LignesCommandeClient`, `LignesCommandeFournisseur`) restent en `decimal(18,2)` (voir 1.4) : l'incohérence de précision entre en-têtes et lignes subsiste.
- Les autres décimaux sans précision explicite (section 5) ne sont pas traités.
- L'application n'a pas été démarrée sur la nouvelle base pour vérifier le fonctionnement ; les contrôles sont des requêtes.

## 8. À décider : stock « réservé », « en commande » et « disponible » (fiche article)

Statut : **décision métier en attente**. Décision du 2026-11-19 : on garde « N/A » sur la fiche article (onglet Stock), rien n'est défini ni calculé pour l'instant. Cette note n'a aucun rapport avec la précision decimal : elle est ici faute d'un autre document de décisions.

Définitions **candidates** (à confirmer, aucune n'est implémentée) :
- **En commande** : quantités des lignes de commande fournisseur **non encore reçues** (quantité commandée moins quantité reçue sur les bons de réception).
- **Réservé** : quantités des lignes de commande client **confirmées et non encore livrées** (reliquat de livraison).
- **Disponible** : stock actuel moins le stock réservé.

Points à trancher avant d'implémenter :
1. **Quels statuts** de commande fournisseur et de commande client comptent (brouillon, confirmée, partiellement livrée, annulée, clôturée...) ? Une commande annulée ou en brouillon ne doit probablement pas compter ; à valider.
2. Le stock ne baisse qu'à la **validation du bon de livraison** (décision déjà prise) : une commande client confirmée ne touche donc pas au stock, d'où l'intérêt d'un « réservé » distinct. À confirmer que c'est bien l'usage voulu.
3. Un **« disponible » négatif** est-il permis à l'écran (réservé supérieur au stock) ?
4. Les **devis** ne comptent pas (aucune réservation), sauf avis contraire.
5. La prise en compte dépend de la fiabilité de `QuantiteLivree` sur les lignes de commande client (le bon de livraison la met à jour ; le statut de la commande, lui, n'est pas mis à jour aujourd'hui : voir `ROADMAP.md`, S9).
