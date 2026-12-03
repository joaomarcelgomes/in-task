ALTER TABLE "OutboxMessages"
    ADD COLUMN "NackCount" integer NOT NULL DEFAULT 0 CHECK ("NackCount" >= 0);
