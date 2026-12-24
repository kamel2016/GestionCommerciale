START TRANSACTION;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261224145606_S58FicheClient') THEN
    ALTER TABLE "Clients" ADD "Notes" citext COLLATE francais;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261224145606_S58FicheClient') THEN
    INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion")
    VALUES ('20261224145606_S58FicheClient', '9.0.7');
    END IF;
END $EF$;
COMMIT;

