FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

COPY ["src/Hosts/InTask.Host.ApiGateway/InTask.Host.ApiGateway.csproj", "src/Hosts/InTask.Host.ApiGateway/"]
RUN dotnet restore "src/Hosts/InTask.Host.ApiGateway/InTask.Host.ApiGateway.csproj"

COPY . .

RUN dotnet build "src/Hosts/InTask.Host.ApiGateway/InTask.Host.ApiGateway.csproj" -c Release -o /app/build
RUN dotnet publish "src/Hosts/InTask.Host.ApiGateway/InTask.Host.ApiGateway.csproj" -c Release -o /app/publish /p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS final
WORKDIR /app
COPY --from=build /app/publish .
ENTRYPOINT ["dotnet", "InTask.Host.ApiGateway.dll"]