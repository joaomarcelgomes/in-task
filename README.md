# InTask

InTask creates tasks over gRPC and stores each task and its creation event in one PostgreSQL transaction. A Hangfire worker delivers the event to RabbitMQ.

## Run locally

From the repository root, start the stack with Docker Compose. Database migrations run during startup.

```sh
docker compose up --build -d
docker compose logs -f grpc-tasks worker
```

The API serves `intask.v1.TaskService/CreateTask` over plaintext HTTP/2 at `127.0.0.1:8080`. Set `GRPC_TASKS_PORT` to use another port. With `grpcurl` installed, create a task:

```sh
grpcurl -plaintext -import-path src/Hosts/InTask.Host.Grpc.Tasks/Protos -proto tasks.proto \
  -d '{"title":"Review","description":"Review the changes"}' \
  "127.0.0.1:${GRPC_TASKS_PORT:-8080}" intask.v1.TaskService/CreateTask
```

Use `docker compose down` to stop the stack and keep local data.

## Build and test

Use the .NET 10 SDK. Integration tests start their own PostgreSQL and RabbitMQ containers and require Docker.

```sh
dotnet build InTask.sln -c Release
dotnet run --project tests/InTask.UnitTests -c Release --no-build
dotnet run --project tests/InTask.IntegrationTests -c Release --no-build
```
