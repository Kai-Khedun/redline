# Build context: repository root (see docker-compose.yml).
# Built on the machine at hand, for the processor it will run on. "ReadyToRun" compiles the code now instead of while the
# first visitor waits.
FROM --platform=$BUILDPLATFORM mcr.microsoft.com/dotnet/sdk:10.0 AS build
ARG TARGETARCH
WORKDIR /src
COPY global.json Directory.Build.props Directory.Packages.props ./
COPY src/Redline.Domain/Redline.Domain.csproj src/Redline.Domain/
COPY src/Redline.Analytics/Redline.Analytics.csproj src/Redline.Analytics/
COPY src/Redline.Infrastructure/Redline.Infrastructure.csproj src/Redline.Infrastructure/
COPY src/Redline.Api/Redline.Api.csproj src/Redline.Api/
RUN dotnet restore src/Redline.Api/Redline.Api.csproj -a $TARGETARCH -p:PublishReadyToRun=true
COPY src/ src/
RUN dotnet publish src/Redline.Api/Redline.Api.csproj -c Release -a $TARGETARCH --self-contained false -p:PublishReadyToRun=true -o /app --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS final
WORKDIR /app
COPY --from=build /app .
# Normalised open tracking data for The Pulse (registered by the seeder, streamed by the API).
COPY data/tracking/ /data/tracking/
ENV Tracking__Directory=/data/tracking
USER $APP_UID
EXPOSE 8080
ENTRYPOINT ["dotnet", "Redline.Api.dll"]
