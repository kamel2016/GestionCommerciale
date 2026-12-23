START TRANSACTION;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261223175653_S44CodesBarres') THEN
    ALTER TABLE "Articles" ADD "CodeBarreCarton" citext COLLATE francais;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261223175653_S44CodesBarres') THEN
    CREATE UNIQUE INDEX "IX_Articles_CodeBarreCarton" ON "Articles" ("CodeBarreCarton") WHERE "CodeBarreCarton" IS NOT NULL;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261223175653_S44CodesBarres') THEN
    INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion")
    VALUES ('20261223175653_S44CodesBarres', '9.0.7');
    END IF;
END $EF$;
COMMIT;

