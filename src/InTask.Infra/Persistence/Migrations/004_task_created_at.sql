ALTER TABLE "TaskItems" ADD COLUMN "CreatedAt" timestamptz;
UPDATE "TaskItems" SET "CreatedAt" = "UpdatedAt";
ALTER TABLE "TaskItems" ALTER COLUMN "CreatedAt" SET NOT NULL;
ALTER TABLE "TaskItems" ALTER COLUMN "CreatedAt" SET DEFAULT now();
