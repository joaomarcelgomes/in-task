FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /source
COPY src/InTask.Observability/*.csproj src/InTask.Observability/
COPY src/Hosts/InTask.Host.History/*.csproj src/Hosts/InTask.Host.History/
RUN dotnet restore src/Hosts/InTask.Host.History/InTask.Host.History.csproj

COPY src/InTask.Observability/ src/InTask.Observability/
COPY src/Hosts/InTask.Host.History/ src/Hosts/InTask.Host.History/
RUN dotnet publish src/Hosts/InTask.Host.History -c Release --no-restore -p:UseAppHost=false -o /publish

FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app
USER $APP_UID
COPY --from=build /publish/ ./
ENTRYPOINT ["dotnet", "InTask.Host.History.dll"]
