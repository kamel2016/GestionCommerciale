START TRANSACTION;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261224143103_S56Demarrage') THEN
    ALTER TABLE "ParametresSociete" ADD "DemarrageMasque" boolean NOT NULL DEFAULT FALSE;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261224143103_S56Demarrage') THEN
    ALTER TABLE "ParametresSociete" ADD "DemarrageTvaVerifiee" boolean NOT NULL DEFAULT FALSE;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261224143103_S56Demarrage') THEN
    INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion")
    VALUES ('20261224143103_S56Demarrage', '9.0.7');
    END IF;
END $EF$;
COMMIT;

