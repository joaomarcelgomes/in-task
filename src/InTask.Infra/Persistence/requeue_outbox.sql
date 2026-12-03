\set ON_ERROR_STOP on
UPDATE "OutboxMessages"
SET "NextAttemptAt" = now(), "NackCount" = 0, "FailedAt" = NULL, "FailureReason" = NULL
WHERE "Id" = :'event_id'::uuid AND "FailedAt" IS NOT NULL AND "PublishedAt" IS NULL;
