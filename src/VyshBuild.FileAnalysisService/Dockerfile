FROM mcr.microsoft.com/dotnet/sdk:8.0 AS build
WORKDIR /src

COPY Directory.Build.props ./
COPY src/VyshBuild.Shared/VyshBuild.Shared.csproj src/VyshBuild.Shared/
COPY src/VyshBuild.FileAnalysisService/VyshBuild.FileAnalysisService.csproj src/VyshBuild.FileAnalysisService/
RUN dotnet restore src/VyshBuild.FileAnalysisService/VyshBuild.FileAnalysisService.csproj

COPY src/VyshBuild.Shared/ src/VyshBuild.Shared/
COPY src/VyshBuild.FileAnalysisService/ src/VyshBuild.FileAnalysisService/
RUN dotnet publish src/VyshBuild.FileAnalysisService/VyshBuild.FileAnalysisService.csproj -c Release -o /app/publish --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:8.0 AS runtime
WORKDIR /app
RUN apt-get update && apt-get install -y --no-install-recommends curl && rm -rf /var/lib/apt/lists/*
COPY --from=build /app/publish .
ENV ASPNETCORE_URLS=http://+:8082
EXPOSE 8082
ENTRYPOINT ["dotnet", "VyshBuild.FileAnalysisService.dll"]
