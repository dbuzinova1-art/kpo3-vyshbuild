FROM mcr.microsoft.com/dotnet/sdk:8.0 AS build
WORKDIR /src

COPY Directory.Build.props ./
COPY src/VyshBuild.Shared/VyshBuild.Shared.csproj src/VyshBuild.Shared/
COPY src/VyshBuild.ApiGateway/VyshBuild.ApiGateway.csproj src/VyshBuild.ApiGateway/
RUN dotnet restore src/VyshBuild.ApiGateway/VyshBuild.ApiGateway.csproj

COPY src/VyshBuild.Shared/ src/VyshBuild.Shared/
COPY src/VyshBuild.ApiGateway/ src/VyshBuild.ApiGateway/
RUN dotnet publish src/VyshBuild.ApiGateway/VyshBuild.ApiGateway.csproj -c Release -o /app/publish --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:8.0 AS runtime
WORKDIR /app
RUN apt-get update && apt-get install -y --no-install-recommends curl && rm -rf /var/lib/apt/lists/*
COPY --from=build /app/publish .
ENV ASPNETCORE_URLS=http://+:8080
EXPOSE 8080
ENTRYPOINT ["dotnet", "VyshBuild.ApiGateway.dll"]
