\set ON_ERROR_STOP on
BEGIN;
SELECT pg_advisory_xact_lock(190413, 1);
CREATE TABLE IF NOT EXISTS "InTaskMigrations" ("Version" integer PRIMARY KEY, "AppliedAt" timestamptz NOT NULL DEFAULT now());
SELECT NOT EXISTS (SELECT FROM "InTaskMigrations" WHERE "Version" = 1) AS apply_first \gset
\if :apply_first
\ir Migrations/001_task_outbox.sql
INSERT INTO "InTaskMigrations" ("Version") VALUES (1);
\endif
SELECT NOT EXISTS (SELECT FROM "InTaskMigrations" WHERE "Version" = 2) AS apply_second \gset
\if :apply_second
\ir Migrations/002_delivery_and_requests.sql
INSERT INTO "InTaskMigrations" ("Version") VALUES (2);
\endif
SELECT NOT EXISTS (SELECT FROM "InTaskMigrations" WHERE "Version" = 3) AS apply_third \gset
\if :apply_third
\ir Migrations/003_outbox_nack_count.sql
INSERT INTO "InTaskMigrations" ("Version") VALUES (3);
\endif
SELECT NOT EXISTS (SELECT FROM "InTaskMigrations" WHERE "Version" = 4) AS apply_fourth \gset
\if :apply_fourth
\ir Migrations/004_task_created_at.sql
INSERT INTO "InTaskMigrations" ("Version") VALUES (4);
\endif
SELECT NOT EXISTS (SELECT FROM "InTaskMigrations" WHERE "Version" = 5) AS apply_fifth \gset
\if :apply_fifth
\ir Migrations/005_task_deleted_at.sql
INSERT INTO "InTaskMigrations" ("Version") VALUES (5);
\endif
SELECT NOT EXISTS (SELECT FROM "InTaskMigrations" WHERE "Version" = 6) AS apply_sixth \gset
\if :apply_sixth
\ir Migrations/006_outbox_trace.sql
INSERT INTO "InTaskMigrations" ("Version") VALUES (6);
\endif
COMMIT;
