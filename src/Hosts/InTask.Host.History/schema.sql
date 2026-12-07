BEGIN;
CREATE TABLE IF NOT EXISTS task_created_history (
    event_id uuid PRIMARY KEY,
    payload jsonb NOT NULL,
    recorded_at timestamptz NOT NULL DEFAULT now()
);
GRANT SELECT, INSERT ON task_created_history TO :"history_role";
COMMIT;
