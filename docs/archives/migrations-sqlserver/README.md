# Migrations SQL Server archivées

Ces 32 migrations (65 fichiers, de `InitialCreate` du 2026-10-10 à `S15Journal` du 2026-12-16) ont construit le schéma **SQL Server** de l'application.
Elles ont été déplacées ici au lot 5 du passage à PostgreSQL (`docs/ETUDE-POSTGRESQL.md`, décision D2) :
elles ne sont plus compilées ni appliquées.

- Le nouveau point de départ est la migration `GestionCommerciale/Migrations/*_PostgreSqlInitiale.cs`.
  Son script SQL complet est dans `docs/migration-postgresql-initiale.sql`.
- Ces fichiers servent d'historique : ils expliquent pourquoi telle colonne ou tel index existe.
- Ne pas les remettre dans `GestionCommerciale/Migrations/` : EF Core les reprendrait et le modèle ne compilerait plus
  (types `nvarchar`, `rowversion`, filtres entre crochets propres à SQL Server).
- Les données d'une base SQL Server existante ne sont **pas** reprises par la nouvelle migration. L'étude part du principe
  qu'aucune donnée réelle n'est à transférer (base locale de développement) ; si des données réelles existaient, il faudrait
  un transfert à part, qui n'est pas prévu.
