BEGIN;
GRANT USAGE ON SCHEMA public TO :"task_role", :"worker_role";
GRANT SELECT, INSERT, UPDATE ON "TaskItems" TO :"task_role";
GRANT INSERT ON "OutboxMessages" TO :"task_role";
GRANT SELECT, INSERT ON "CreateTaskRequests" TO :"task_role";
GRANT SELECT, UPDATE, DELETE ON "OutboxMessages" TO :"worker_role";
CREATE SCHEMA IF NOT EXISTS hangfire AUTHORIZATION :"worker_role";
COMMIT;
