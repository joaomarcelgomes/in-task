# InTask

InTask creates tasks over gRPC and stores each task and its creation event in one PostgreSQL transaction. A Hangfire worker delivers the event to RabbitMQ. The history host consumes `intask.task-created.v2` and saves each creation payload in its own PostgreSQL database before acknowledging delivery.

For Grafana dashboards, distributed traces, correlated logs and runtime metrics, see the [observability guide](deploy/observability/README.md).

## Run locally

From the repository root, start the stack with Docker Compose. Database migrations run during startup.

```sh
docker compose up --build -d
docker compose logs -f grpc-tasks worker history
```

To also serve the React frontend from Docker (nginx on `http://localhost:5173`, proxying `/api` to the gateway), check out `in-task-web` as a sibling directory and start the `full` profile:

```sh
# expected layout:
#   trabalho-sd/in-task
#   trabalho-sd/in-task-web
docker compose --profile full up --build -d
```

Set `WEB_PORT` to publish the UI on another port.

To inspect the most recently recorded events in the local history database, run:

```sh
docker compose exec history-postgres psql -U history -d intask_history \
  -c 'SELECT event_id, recorded_at, payload FROM task_created_history ORDER BY recorded_at DESC LIMIT 10'
```

The API serves `intask.v1.TaskService/CreateTask` over plaintext HTTP/2 at `127.0.0.1:8080`. Set `GRPC_TASKS_PORT` to use another port. With `grpcurl` installed, create a task:

```sh
grpcurl -plaintext -import-path src/Hosts/InTask.Host.Grpc.Tasks/Protos -proto tasks.proto \
  -d '{"title":"Review","description":"Review the changes"}' \
  "127.0.0.1:${GRPC_TASKS_PORT:-8080}" intask.v1.TaskService/CreateTask
```

The API gateway serves REST at `http://127.0.0.1:5080/api` and calls the Task Service over gRPC using the same `tasks.proto`. Set `GATEWAY_PORT` to use another port and `FRONTEND_ORIGIN` to allow a different browser origin than `http://localhost:5173`.

| Method | Route | Body | Response |
| --- | --- | --- | --- |
| `POST` | `/api/tasks` | `{ "title", "description" }` | `202`, or `400` when validation fails |
| `GET` | `/api/tasks?status=pending\|completed` | — | `501` until the Task Service exposes `ListTasks` |
| `PUT` | `/api/tasks/{id}` | `{ "title", "description", "status" }` | `501` until the Task Service exposes `UpdateTask` |
| `DELETE` | `/api/tasks/{id}` | — | `501` until the Task Service exposes `DeleteTask` |

An optional `Idempotency-Key` header with a UUID is forwarded as `request_id`, so a retried `POST` does not create a second task.

```sh
curl -i -X POST http://127.0.0.1:5080/api/tasks \
  -H 'Content-Type: application/json' \
  -d '{"title":"Review","description":"Review the changes"}'
```

Use `docker compose down` to stop the stack and keep local data.

## Build and test

Use the .NET 10 SDK. Integration tests start their own PostgreSQL and RabbitMQ containers and require Docker.

```sh
dotnet build InTask.sln -c Release
dotnet run --project tests/InTask.UnitTests -c Release --no-build
dotnet run --project tests/InTask.IntegrationTests -c Release --no-build
```
