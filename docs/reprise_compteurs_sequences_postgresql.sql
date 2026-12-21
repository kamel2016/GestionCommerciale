-- Reprise des compteurs de numerotation (table "SequencesDocument") - version PostgreSQL.
-- Meme regle que l'ancienne version SQL Server (docs/archives/tests-sqlserver/reprise_compteurs_sequences_sqlserver.sql).
-- A REJOUER AVANT TOUT DEPLOIEMENT sur une base existante (voir la section "Procedures" de docs/ROADMAP.md).
--
-- Pour chaque type de document et chaque exercice :
--     DernierNumero = max(valeur actuelle du compteur, plus grand numero deja emis)
-- Ne DIMINUE jamais un compteur ; sans effet si les compteurs sont a jour (idempotent) ; ne touche a aucun document.
--
-- Types couverts (format TYPE-AAAA-NNNNN) :
--     BL  = "BonsLivraison"."Numero"      FAC = "Factures"."Numero"
--     DEV = "Devis"."Numero"              CC  = "CommandesClient"."NumeroCommande" (format CC-AAAA-NNNNN uniquement)
-- Les autres numeros (CC-AAAAMM-NNNN de la page de commande, CF..., BR-...) n'utilisent pas cette table : ils sont ignores.
-- Les numeros qui ne respectent pas le format (anciens formats, saisies libres) sont ignores.
-- Difference avec la version SQL Server : le rang est limite a 9 chiffres (au-dela, il ne tient pas dans un entier ; ignore).
--
-- Sauvegarde (pg_dump) obligatoire avant execution :  psql -d <base> -f docs/reprise_compteurs_sequences_postgresql.sql
-- La requete affiche les compteurs crees ou releves.

WITH numeros AS (
    SELECT 'BL' AS "TypeDocument", "Numero"::text AS valeur FROM "BonsLivraison"
    UNION ALL SELECT 'FAC', "Numero"::text FROM "Factures" WHERE "Numero" IS NOT NULL
    UNION ALL SELECT 'DEV', "Numero"::text FROM "Devis"
    UNION ALL SELECT 'CC', "NumeroCommande"::text FROM "CommandesClient"
),
analyses AS (
    SELECT n."TypeDocument",
           (regexp_match(n.valeur, '^' || n."TypeDocument" || '-([0-9][0-9][0-9][0-9])-([0-9]+)$')) AS parties
    FROM numeros n
),
maxima AS (
    SELECT "TypeDocument", parties[1]::int AS "Exercice", MAX(parties[2]::int) AS "Maximum"
    FROM analyses
    WHERE parties IS NOT NULL AND length(parties[2]) <= 9
    GROUP BY "TypeDocument", parties[1]::int
)
INSERT INTO "SequencesDocument" ("TypeDocument", "Exercice", "DernierNumero")
SELECT "TypeDocument", "Exercice", "Maximum" FROM maxima
ON CONFLICT ("TypeDocument", "Exercice") DO UPDATE
    SET "DernierNumero" = EXCLUDED."DernierNumero"
    WHERE "SequencesDocument"."DernierNumero" < EXCLUDED."DernierNumero"
RETURNING "TypeDocument", "Exercice", "DernierNumero";
