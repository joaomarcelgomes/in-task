CREATE TABLE IF NOT EXISTS "CreateTaskRequests" (
    "RequestId" uuid PRIMARY KEY,
    "Fingerprint" bytea NOT NULL,
    "TaskId" uuid NOT NULL REFERENCES "TaskItems" ("Id") DEFERRABLE INITIALLY DEFERRED
);
ALTER TABLE "OutboxMessages" ADD COLUMN IF NOT EXISTS "FailedAt" timestamptz;
ALTER TABLE "OutboxMessages" ADD COLUMN IF NOT EXISTS "FailureReason" text;
CREATE INDEX IF NOT EXISTS "IX_OutboxMessages_Eligible" ON "OutboxMessages" ("NextAttemptAt", "Id")
    WHERE "PublishedAt" IS NULL AND "FailedAt" IS NULL;
DROP INDEX IF EXISTS "IX_OutboxMessages_Pending";
CREATE INDEX IF NOT EXISTS "IX_OutboxMessages_Published" ON "OutboxMessages" ("PublishedAt")
    WHERE "PublishedAt" IS NOT NULL;
CREATE INDEX IF NOT EXISTS "IX_OutboxMessages_Oldest" ON "OutboxMessages" ("OccurredAt")
    WHERE "PublishedAt" IS NULL AND "FailedAt" IS NULL;
