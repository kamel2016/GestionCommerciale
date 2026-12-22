START TRANSACTION;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261222164102_S20CycleAchat') THEN
    ALTER TABLE "LignesCommandeFournisseur" ADD "QuantiteRecue" integer NOT NULL DEFAULT 0;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261222164102_S20CycleAchat') THEN
    ALTER TABLE "LignesCommandeFournisseur" ADD "TauxTVA" numeric(5,2) NOT NULL DEFAULT 0.0;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261222164102_S20CycleAchat') THEN
    ALTER TABLE "LignesBonReception" ADD "LigneCommandeFournisseurId" integer;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261222164102_S20CycleAchat') THEN
    UPDATE "LignesCommandeFournisseur" AS l SET "TauxTVA" = a."TauxTVA"
    FROM "Articles" AS a WHERE a."ID" = l."ArticleId";
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261222164102_S20CycleAchat') THEN
    CREATE INDEX "IX_LignesBonReception_LigneCommandeFournisseurId" ON "LignesBonReception" ("LigneCommandeFournisseurId");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261222164102_S20CycleAchat') THEN
    ALTER TABLE "LignesBonReception" ADD CONSTRAINT "FK_LignesBonReception_LignesCommandeFournisseur_LigneCommandeF~" FOREIGN KEY ("LigneCommandeFournisseurId") REFERENCES "LignesCommandeFournisseur" ("Id") ON DELETE RESTRICT;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261222164102_S20CycleAchat') THEN
    INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion")
    VALUES ('20261222164102_S20CycleAchat', '9.0.7');
    END IF;
END $EF$;
COMMIT;

