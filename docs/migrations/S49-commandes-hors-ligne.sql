START TRANSACTION;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261223223250_S49CommandesHorsLigne') THEN
    ALTER TABLE "CommandesClient" ADD "CleHorsLigne" citext COLLATE francais;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261223223250_S49CommandesHorsLigne') THEN
    ALTER TABLE "CommandesClient" ADD "DateSaisieHorsLigne" timestamp without time zone;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261223223250_S49CommandesHorsLigne') THEN
    CREATE UNIQUE INDEX "IX_CommandesClient_CleHorsLigne" ON "CommandesClient" ("CleHorsLigne") WHERE "CleHorsLigne" IS NOT NULL;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261223223250_S49CommandesHorsLigne') THEN
    INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion")
    VALUES ('20261223223250_S49CommandesHorsLigne', '9.0.7');
    END IF;
END $EF$;
COMMIT;

