START TRANSACTION;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261223233426_S51ReapproVentes') THEN
    ALTER TABLE "ParametresSociete" ADD "ReapproArrondiCarton" boolean NOT NULL DEFAULT TRUE;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261223233426_S51ReapproVentes') THEN
    ALTER TABLE "ParametresSociete" ADD "ReapproJoursCouverture" integer NOT NULL DEFAULT 30;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261223233426_S51ReapproVentes') THEN
    ALTER TABLE "ParametresSociete" ADD "ReapproJoursHistorique" integer NOT NULL DEFAULT 60;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261223233426_S51ReapproVentes') THEN
    ALTER TABLE "ParametresSociete" ADD "ReapproJoursSecurite" integer NOT NULL DEFAULT 7;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261223233426_S51ReapproVentes') THEN
    ALTER TABLE "ParametresSociete" ADD "ReapproSelonVentes" boolean NOT NULL DEFAULT TRUE;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261223233426_S51ReapproVentes') THEN
    INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion")
    VALUES ('20261223233426_S51ReapproVentes', '9.0.7');
    END IF;
END $EF$;
COMMIT;

