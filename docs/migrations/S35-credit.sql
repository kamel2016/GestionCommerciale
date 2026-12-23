START TRANSACTION;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261223102322_S35Credit') THEN
    ALTER TABLE "Reglements" ADD "BanqueRemise" citext COLLATE francais;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261223102322_S35Credit') THEN
    ALTER TABLE "Reglements" ADD "DateEcheance" timestamp without time zone;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261223102322_S35Credit') THEN
    ALTER TABLE "Reglements" ADD "DateEncaissement" timestamp without time zone;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261223102322_S35Credit') THEN
    ALTER TABLE "Reglements" ADD "DateRemise" timestamp without time zone;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261223102322_S35Credit') THEN
    ALTER TABLE "Reglements" ADD "Etat" integer;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261223102322_S35Credit') THEN
    ALTER TABLE "Reglements" ADD "NumeroRemise" citext COLLATE francais;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261223102322_S35Credit') THEN
    ALTER TABLE "ParametresSociete" ADD "ControlePlafondCredit" integer NOT NULL DEFAULT 1;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261223102322_S35Credit') THEN
    ALTER TABLE "ParametresSociete" ADD "EncoursInclutCommandes" boolean NOT NULL DEFAULT TRUE;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261223102322_S35Credit') THEN
    ALTER TABLE "ParametresSociete" ADD "EncoursInclutEffets" boolean NOT NULL DEFAULT TRUE;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261223102322_S35Credit') THEN
    CREATE INDEX "IX_Reglements_Etat_DateEcheance" ON "Reglements" ("Etat", "DateEcheance");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261223102322_S35Credit') THEN
    CREATE INDEX "IX_Reglements_NumeroRemise" ON "Reglements" ("NumeroRemise");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261223102322_S35Credit') THEN
    INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion")
    VALUES ('20261223102322_S35Credit', '9.0.7');
    END IF;
END $EF$;
COMMIT;

