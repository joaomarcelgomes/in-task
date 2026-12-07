-- Run from an independent PostgreSQL monitoring connection. A NULL heartbeat means no registered server.
SELECT
    extract(epoch FROM now() - max(lastheartbeat) FILTER (WHERE data->'Queues' ? 'default')) AS scheduler_heartbeat_age_seconds,
    extract(epoch FROM now() - max(lastheartbeat) FILTER (WHERE data->'Queues' ? 'outbox')) AS dispatcher_heartbeat_age_seconds,
    (SELECT coalesce(extract(epoch FROM now() - min("OccurredAt")), 0)
     FROM "OutboxMessages" WHERE "PublishedAt" IS NULL AND "FailedAt" IS NULL) AS oldest_pending_age_seconds
FROM hangfire.server;
