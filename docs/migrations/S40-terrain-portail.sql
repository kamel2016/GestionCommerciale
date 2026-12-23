START TRANSACTION;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261223123904_S40TerrainPortail') THEN
    ALTER TABLE "ParametresSociete" ADD "PortailClientsActif" boolean NOT NULL DEFAULT FALSE;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261223123904_S40TerrainPortail') THEN
    ALTER TABLE "CommandesClient" ADD "Origine" integer NOT NULL DEFAULT 0;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261223123904_S40TerrainPortail') THEN
    ALTER TABLE "Clients" ADD "UtilisateurPortailId" citext COLLATE francais;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261223123904_S40TerrainPortail') THEN
    CREATE INDEX "IX_CommandesClient_Origine_Statut" ON "CommandesClient" ("Origine", "Statut");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261223123904_S40TerrainPortail') THEN
    CREATE UNIQUE INDEX "IX_Clients_UtilisateurPortailId" ON "Clients" ("UtilisateurPortailId");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261223123904_S40TerrainPortail') THEN
    INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion")
    VALUES ('20261223123904_S40TerrainPortail', '9.0.7');
    END IF;
END $EF$;
COMMIT;

