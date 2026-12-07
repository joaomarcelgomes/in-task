FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /source
COPY src/InTask.Observability/*.csproj src/InTask.Observability/
COPY src/InTask.Domain/*.csproj src/InTask.Domain/
COPY src/InTask.Infra/*.csproj src/InTask.Infra/
COPY src/Hosts/InTask.Host.Worker/*.csproj src/Hosts/InTask.Host.Worker/
RUN dotnet restore src/Hosts/InTask.Host.Worker/InTask.Host.Worker.csproj

COPY src/InTask.Observability/ src/InTask.Observability/
COPY src/InTask.Domain/ src/InTask.Domain/
COPY src/InTask.Infra/ src/InTask.Infra/
COPY src/Hosts/InTask.Host.Worker/ src/Hosts/InTask.Host.Worker/
RUN dotnet publish src/Hosts/InTask.Host.Worker -c Release --no-restore -p:UseAppHost=false -o /publish

FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app
USER $APP_UID
COPY --from=build /publish/ ./
ENTRYPOINT ["dotnet", "InTask.Host.Worker.dll"]
