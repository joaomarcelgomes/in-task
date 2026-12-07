FROM postgres:18-alpine
COPY src/InTask.Infra/Persistence/migrate.sql /schema/migrate.sql
COPY src/InTask.Infra/Persistence/grant-runtime.sql /schema/grant-runtime.sql
COPY src/InTask.Infra/Persistence/Migrations /schema/Migrations
COPY src/Hosts/InTask.Host.History/schema.sql /schema/history.sql
USER postgres
ENTRYPOINT ["psql", "-X", "-w", "-f", "/schema/migrate.sql"]
