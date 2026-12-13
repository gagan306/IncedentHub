# Build stage: compile and publish the API with the .NET SDK.
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

COPY src/IncidentHub.Api/IncidentHub.Api.csproj src/IncidentHub.Api/
RUN dotnet restore src/IncidentHub.Api/IncidentHub.Api.csproj

COPY src/ src/
RUN dotnet publish src/IncidentHub.Api/IncidentHub.Api.csproj -c Release -o /app/publish --no-restore

# Runtime stage: small ASP.NET image without the SDK.
FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
WORKDIR /app
COPY --from=build /app/publish .

# curl is used by the Docker healthcheck below.
RUN apt-get update \
    && apt-get install -y --no-install-recommends curl \
    && rm -rf /var/lib/apt/lists/*

ENV ASPNETCORE_URLS=http://+:8080
EXPOSE 8080

ENTRYPOINT ["dotnet", "IncidentHub.Api.dll"]
