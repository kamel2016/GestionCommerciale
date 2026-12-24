START TRANSACTION;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261224092156_S55AlerteMatin') THEN
    ALTER TABLE "ParametresSociete" ADD "AlerteMatinActive" boolean NOT NULL DEFAULT TRUE;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261224092156_S55AlerteMatin') THEN
    ALTER TABLE "ParametresSociete" ADD "AlerteMatinDimanche" boolean NOT NULL DEFAULT FALSE;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261224092156_S55AlerteMatin') THEN
    ALTER TABLE "ParametresSociete" ADD "AlerteMatinHeure" integer NOT NULL DEFAULT 7;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261224092156_S55AlerteMatin') THEN
    ALTER TABLE "ParametresSociete" ADD "TacheJoursDevis" integer NOT NULL DEFAULT 3;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261224092156_S55AlerteMatin') THEN
    ALTER TABLE "ParametresSociete" ADD "TacheJoursPaiementFournisseur" integer NOT NULL DEFAULT 7;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261224092156_S55AlerteMatin') THEN
    ALTER TABLE "ParametresSociete" ADD "TacheJoursRelanceUrgente" integer NOT NULL DEFAULT 30;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261224092156_S55AlerteMatin') THEN
    ALTER TABLE "ParametresSociete" ADD "TacheJoursRemise" integer NOT NULL DEFAULT 2;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261224092156_S55AlerteMatin') THEN
    CREATE TABLE "AbonnementsAlerte" (
        "UtilisateurId" citext COLLATE francais NOT NULL,
        "DernierEnvoi" timestamp without time zone,
        CONSTRAINT "PK_AbonnementsAlerte" PRIMARY KEY ("UtilisateurId")
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261224092156_S55AlerteMatin') THEN
    INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion")
    VALUES ('20261224092156_S55AlerteMatin', '9.0.7');
    END IF;
END $EF$;
COMMIT;

