START TRANSACTION;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261223145901_S42WhatsApp') THEN
    ALTER TABLE "ParametresSociete" ADD "IndicatifPays" citext COLLATE francais NOT NULL DEFAULT '216';
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261223145901_S42WhatsApp') THEN
    ALTER TABLE "ParametresSociete" ADD "WhatsAppActif" boolean NOT NULL DEFAULT TRUE;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261223145901_S42WhatsApp') THEN
    ALTER TABLE "ParametresSociete" ADD "WhatsAppDureeLienJours" integer NOT NULL DEFAULT 30;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261223145901_S42WhatsApp') THEN
    ALTER TABLE "ParametresSociete" ADD "WhatsAppLienDocument" boolean NOT NULL DEFAULT TRUE;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261223145901_S42WhatsApp') THEN
    INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion")
    VALUES ('20261223145901_S42WhatsApp', '9.0.7');
    END IF;
END $EF$;
COMMIT;

