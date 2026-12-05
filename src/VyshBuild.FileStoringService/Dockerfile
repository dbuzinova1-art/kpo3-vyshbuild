FROM mcr.microsoft.com/dotnet/sdk:8.0 AS build
WORKDIR /src

COPY Directory.Build.props ./
COPY src/VyshBuild.Shared/VyshBuild.Shared.csproj src/VyshBuild.Shared/
COPY src/VyshBuild.FileStoringService/VyshBuild.FileStoringService.csproj src/VyshBuild.FileStoringService/
RUN dotnet restore src/VyshBuild.FileStoringService/VyshBuild.FileStoringService.csproj

COPY src/VyshBuild.Shared/ src/VyshBuild.Shared/
COPY src/VyshBuild.FileStoringService/ src/VyshBuild.FileStoringService/
RUN dotnet publish src/VyshBuild.FileStoringService/VyshBuild.FileStoringService.csproj -c Release -o /app/publish --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:8.0 AS runtime
WORKDIR /app
RUN apt-get update && apt-get install -y --no-install-recommends curl && rm -rf /var/lib/apt/lists/*
COPY --from=build /app/publish .
ENV ASPNETCORE_URLS=http://+:8081
EXPOSE 8081
ENTRYPOINT ["dotnet", "VyshBuild.FileStoringService.dll"]
