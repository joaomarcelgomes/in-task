# InTask observability

## Docker Compose

Run from the repository root. The overlay starts Grafana, Prometheus, Loki, Tempo and the OpenTelemetry Collector alongside the application.

```sh
export COMPOSE_FILE=compose.yaml:compose.observability.yaml
export GRAFANA_ADMIN_PASSWORD=intask-local
docker compose up -d --build
```

Open Grafana at [localhost:3000](http://localhost:3000) and sign in as `admin`. Set `GRAFANA_PORT` to choose a different port. The admin password initializes a new Grafana volume. Only Grafana is published on loopback. The data services use volumes so their data survives container restarts.

## Dashboards

- **InTask • Service health and resources** shows dependency readiness per host, gateway request rate by status, p50/p95/p99 latency, CPU cores, resident memory, managed heap size and application logs. CPU and memory reflect application processes, summed across their replicas. A missing readiness sample for 75 seconds gives no data. A reported failed check gives an unhealthy status. The gateway checks the gRPC service, the gRPC host checks PostgreSQL, the worker checks its Hangfire heartbeats, and history checks its active subscription.
- **InTask • Queue and event delivery** shows ready and unacknowledged messages, connected consumers by queue, outbox publication, deferrals, failures, oldest pending age, delivery latency and history processing outcomes. A stored delivery and a deduplicated delivery are counted separately. Rates need at least two samples. Error counters appear after the first failure.

In Explore, open a history acknowledgement log and follow its Trace field to Tempo. From a span, use the logs link to filter Loki by service and trace ID. The creation trace includes gateway HTTP, gRPC, the task/outbox transaction, worker dispatch, RabbitMQ send, history processing and PostgreSQL operations. The worker restores W3C trace context from the outbox for each retry. The consumer reads that context from AMQP headers. Events written before migration 006 start a new dispatch trace. The JSON contract stays compatible with existing consumers.

## Kubernetes

Apply the stack in the application namespace before deploying the application hosts. It uses internal Services, one replica per component and a default StorageClass for the four data volumes. Set the RabbitMQ target in `prometheus.yaml` if your broker is external. The RabbitMQ Prometheus plugin must expose its detailed metrics on port 15692.

```sh
kubectl -n "$INTASK_NAMESPACE" create secret generic intask-grafana \
  --from-literal=admin-password="$GRAFANA_ADMIN_PASSWORD"
kubectl -n "$INTASK_NAMESPACE" apply -k deploy/observability
```

On an existing deployment, apply the updated application manifests and migration through the normal deploy script. If the application Pods already run the instrumented images, restart their Deployments to load the new `intask-telemetry` ConfigMap.

```sh
kubectl -n "$INTASK_NAMESPACE" rollout restart deployment/api-gateway deployment/grpc-tasks deployment/worker deployment/history
kubectl -n "$INTASK_NAMESPACE" port-forward service/grafana 3000:3000
```

The bundled stack uses internal plaintext transport and local single-replica storage. Prometheus and Loki retain seven days of data and Tempo retains 48 hours. Adjust PVC capacities and retention for your ingestion rate. With an existing observability platform, supply its collector endpoint via `OTEL_EXPORTER_OTLP_ENDPOINT` in the application environment. The four hosts export telemetry only when that endpoint is set. Sampling follows the OpenTelemetry SDK configuration, including `OTEL_TRACES_SAMPLER` and `OTEL_TRACES_SAMPLER_ARG`.

## End-to-end check

Run this against a disposable deployment. The check creates a task, follows parent span IDs from the history database operation back through the producer and gateway, finds the correlated acknowledgement in Loki, reads the metrics from Prometheus and verifies both dashboards through Grafana. It deletes the test task afterwards. Its history event persists.

```sh
GATEWAY_URL=http://localhost:5080 GRAFANA_URL=http://localhost:3000 \
  python3 scripts/observability/check.py
```

Export `GRAFANA_ADMIN_PASSWORD` beforehand. For kind, also forward `service/api-gateway` from local port 5080 to port 8080.
