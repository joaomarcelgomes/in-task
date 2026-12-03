CREATE TABLE IF NOT EXISTS "TaskItems" (
    "Id" uuid PRIMARY KEY,
    "Title" text NOT NULL,
    "Description" text,
    "IsCompleted" boolean NOT NULL,
    "CompletedAt" timestamp with time zone,
    "UpdatedAt" timestamp with time zone NOT NULL
);

CREATE TABLE IF NOT EXISTS "OutboxMessages" (
    "Id" uuid PRIMARY KEY,
    "TaskId" uuid NOT NULL REFERENCES "TaskItems" ("Id"),
    "EventType" text NOT NULL,
    "Payload" jsonb NOT NULL,
    "OccurredAt" timestamptz NOT NULL,
    "NextAttemptAt" timestamptz NOT NULL,
    "Attempts" integer NOT NULL DEFAULT 0 CHECK ("Attempts" >= 0),
    "PublishedAt" timestamptz
);

CREATE INDEX IF NOT EXISTS "IX_OutboxMessages_Pending"
    ON "OutboxMessages" ("NextAttemptAt", "Id")
    WHERE "PublishedAt" IS NULL;
