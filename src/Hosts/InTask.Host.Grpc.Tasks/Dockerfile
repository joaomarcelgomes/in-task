FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /source
COPY src/InTask.Observability/*.csproj src/InTask.Observability/
COPY src/InTask.Domain/*.csproj src/InTask.Domain/
COPY src/InTask.Application/*.csproj src/InTask.Application/
COPY src/InTask.Infra/*.csproj src/InTask.Infra/
COPY src/Hosts/InTask.Host.Grpc.Tasks/*.csproj src/Hosts/InTask.Host.Grpc.Tasks/
RUN dotnet restore src/Hosts/InTask.Host.Grpc.Tasks/InTask.Host.Grpc.Tasks.csproj

COPY src/InTask.Observability/ src/InTask.Observability/
COPY src/InTask.Domain/ src/InTask.Domain/
COPY src/InTask.Application/ src/InTask.Application/
COPY src/InTask.Infra/ src/InTask.Infra/
COPY src/Hosts/InTask.Host.Grpc.Tasks/ src/Hosts/InTask.Host.Grpc.Tasks/
RUN dotnet publish src/Hosts/InTask.Host.Grpc.Tasks -c Release --no-restore -p:UseAppHost=false -o /publish

FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app
USER $APP_UID
COPY --from=build /publish/ ./
EXPOSE 8080
ENTRYPOINT ["dotnet", "InTask.Host.Grpc.Tasks.dll"]
