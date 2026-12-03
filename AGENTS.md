# Repository Guidelines

## Project Structure

`InTask.sln` contains three .NET 10 class libraries, a gRPC host, an independent Hangfire worker host, and two test projects. Place use cases in `src/InTask.Application/UseCases`. Each use case coordinates domain operations and repository contracts. For example, `CreateTaskUseCase` calls `TaskItemFactory.Create` to validate the input and build a task, then calls `ITaskItemRepository.AddAsync` to persist the task and its outbox event in one transaction. Only the worker host schedules outbox delivery and retention. Hangfire dispatches committed events to RabbitMQ. In `src/InTask.Domain`, keep data-only entities in `Entities/`, entity factories in `Factories/`, and repository contracts in `Repositories/`. Initialize entities with object initializers. Put persistence implementations in `src/InTask.Infra`. Application and Infra both depend on Domain.

## Build, Test, and Format

Run these commands from the repository root with the .NET 10 SDK.

- `dotnet build InTask.sln` restores dependencies and compiles the solution.
- `dotnet run --project tests/InTask.UnitTests` runs the unit suite directly with the xUnit runner.
- `dotnet run --project tests/InTask.IntegrationTests` runs the PostgreSQL integration suite using Docker.
- `dotnet format whitespace InTask.sln` applies the repository’s formatting rules.

## Coding Style and Naming

Write identifiers and documentation in English. Follow `.editorconfig` for C# files. Use four spaces, LF line endings, braces on separate lines, and a final newline. Match namespaces to folders. Use PascalCase for types and public members, camelCase for parameters, and an `I` prefix for interfaces. Name services after the operation they perform.

## Testing Guidelines

Use xUnit v3. Mirror application and domain folders under `tests/InTask.UnitTests`, and put tests that exercise infrastructure in `tests/InTask.IntegrationTests`. Name test classes after the subject, such as `TaskItemFactoryTests`. Name tests in English using `Method_ShouldExpectedBehavior_WhenCondition`, for example `ExecuteAsync_ShouldSaveTask_WhenInputIsValid`. Label each test’s setup, operation, and checks with `// Arrange`, `// Act`, and `// Assert`. Use theories for input variations. When testing use-case validation, assert both the exception and that the repository received no write.

## Commits and Pull Requests

The current branch has no commit history to establish a convention. Use a short imperative subject such as `Validate task titles before saving`. In pull requests, describe the behavior change, mention the tests you ran, and link a related issue when one exists.
