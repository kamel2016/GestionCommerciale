# Tests SQL Server archivés

Ces 63 tests tournaient sur un vrai SQL Server (LocalDB) avec `GC_TESTS_SQLSERVER=1`. Ils ont été déplacés ici au lot 6 du
passage à PostgreSQL (`docs/ETUDE-POSTGRESQL.md`) : ils ne sont plus compilés.

- **51 ont été portés** sur PostgreSQL dans `GestionCommerciale.Tests/Postgres*Tests.cs` (même scénario, mêmes assertions ;
  seuls les codes d'erreur changent : 2601/2627 → 23505, 547 → 23503, 1205 → 40P01).
- **12 n'ont pas été portés**, car ils n'ont plus d'objet :
  - 10 vérifiaient la montée de version (et le retour arrière) des anciennes migrations SQL Server, archivées dans
    `docs/archives/migrations-sqlserver/` (avoirs, facture mensuelle, S10Facturation, trois migrations des règlements,
    quatre cas de la migration du lot 2) ;
  - 1 relevait l'empreinte du schéma SQL Server (`S0b`) : remplacé par `PostgresMigrationTests` ;
  - 1 vérifiait que `CommandesFournisseur.NumeroCommande` était en `nvarchar(30)` : avec `citext`, la longueur est
    contrôlée par l'application et non par la base (décision D1 de l'étude).
- Une différence de comportement est documentée par un test : SQL Server ignorait les espaces de fin dans les index uniques,
  PostgreSQL les compte. Sans conséquence, car le service retire ces espaces (`PostgresCodeBarreTests.S6e`).
- `reprise_compteurs_sequences_sqlserver.sql` est l'ancienne version SQL Server du script de reprise des compteurs ; la version
  en service est `docs/reprise_compteurs_sequences_postgresql.sql`.
