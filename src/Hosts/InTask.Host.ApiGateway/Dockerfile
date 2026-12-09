FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /source
COPY src/InTask.Observability/*.csproj src/InTask.Observability/
COPY src/Hosts/InTask.Host.ApiGateway/*.csproj src/Hosts/InTask.Host.ApiGateway/
RUN dotnet restore src/Hosts/InTask.Host.ApiGateway/InTask.Host.ApiGateway.csproj

COPY src/InTask.Observability/ src/InTask.Observability/
COPY src/Hosts/InTask.Host.Grpc.Tasks/Protos/ src/Hosts/InTask.Host.Grpc.Tasks/Protos/
COPY src/Hosts/InTask.Host.ApiGateway/ src/Hosts/InTask.Host.ApiGateway/
RUN dotnet publish src/Hosts/InTask.Host.ApiGateway -c Release --no-restore -p:UseAppHost=false -o /publish

FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app
USER $APP_UID
COPY --from=build /publish/ ./
EXPOSE 8080
ENTRYPOINT ["dotnet", "InTask.Host.ApiGateway.dll"]
