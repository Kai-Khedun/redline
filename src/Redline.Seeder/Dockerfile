# Build context: repository root (see docker-compose.yml).
# .NET code runs on any processor, so it is always built on the machine at hand.
FROM --platform=$BUILDPLATFORM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY global.json Directory.Build.props Directory.Packages.props ./
COPY src/Redline.Domain/Redline.Domain.csproj src/Redline.Domain/
COPY src/Redline.Analytics/Redline.Analytics.csproj src/Redline.Analytics/
COPY src/Redline.Infrastructure/Redline.Infrastructure.csproj src/Redline.Infrastructure/
COPY src/Redline.Seeder/Redline.Seeder.csproj src/Redline.Seeder/
RUN dotnet restore src/Redline.Seeder/Redline.Seeder.csproj
COPY src/ src/
RUN dotnet publish src/Redline.Seeder/Redline.Seeder.csproj -c Release -o /app --no-restore

FROM mcr.microsoft.com/dotnet/runtime:10.0 AS final
WORKDIR /app
COPY --from=build /app .
# Normalised open tracking data for The Pulse (registered by the seeder, streamed by the API).
COPY data/tracking/ /data/tracking/
ENV Tracking__Directory=/data/tracking
USER $APP_UID
ENTRYPOINT ["dotnet", "Redline.Seeder.dll"]
