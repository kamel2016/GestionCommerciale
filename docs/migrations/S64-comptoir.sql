START TRANSACTION;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261224162423_S64Comptoir') THEN
    ALTER TABLE "ParametresSociete" ADD "ClientComptoirId" integer;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261224162423_S64Comptoir') THEN
    ALTER TABLE "Factures" ADD "EspecesRecues" numeric(18,3);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261224162423_S64Comptoir') THEN
    ALTER TABLE "Factures" ADD "VenteComptoir" boolean NOT NULL DEFAULT FALSE;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261224162423_S64Comptoir') THEN
    INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion")
    VALUES ('20261224162423_S64Comptoir', '9.0.7');
    END IF;
END $EF$;
COMMIT;

