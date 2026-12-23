# Build with the .NET 10 SDK; publish only the web application.
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

COPY src/Dega.Team.WebApp/Dega.Team.WebApp.csproj src/Dega.Team.WebApp/
RUN dotnet restore src/Dega.Team.WebApp/Dega.Team.WebApp.csproj

COPY . .
RUN dotnet publish src/Dega.Team.WebApp/Dega.Team.WebApp.csproj \
    --configuration Release \
    --no-restore \
    --output /app/publish \
    /p:UseAppHost=false
RUN test -s /app/publish/wwwroot/_framework/blazor.web.js \
    && test -s /app/publish/Data/dega_dstu.db

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
WORKDIR /app

# FFmpeg normalizes uploaded MP4s for broad mobile browser compatibility; gosu
# allows the entrypoint to fix permissions on Render's mounted disk, then drop privileges.
RUN apt-get update \
    && apt-get install -y --no-install-recommends ffmpeg gosu \
    && rm -rf /var/lib/apt/lists/*

COPY --from=build /app/publish .
# Keep a read-only seed outside the persistent disk; the entrypoint copies it
# only when the Render disk is new/empty. Existing deployed databases are never overwritten.
RUN mkdir -p /app/seed /var/data/event-media /var/data/data-protection-keys \
    && cp /app/Data/dega_dstu.db /app/seed/dega_dstu.db \
    && chown -R $APP_UID:$APP_UID /app/seed \
    && test -s /app/wwwroot/_framework/blazor.web.js

ENV ASPNETCORE_ENVIRONMENT=Production \
    ConnectionStrings__DefaultConnection="Data Source=/var/data/dega_dstu.db" \
    EventMedia__StoragePath=/var/data/event-media \
    DataProtection__KeysDirectory=/var/data/data-protection-keys \
    Push__KeyStorePath=/var/data/vapid-keys.json
EXPOSE 8080
USER root

ENTRYPOINT ["sh", "-c", "mkdir -p /var/data/event-media /var/data/data-protection-keys && chown $APP_UID:$APP_UID /var/data /var/data/event-media /var/data/data-protection-keys && if [ ! -s /var/data/dega_dstu.db ]; then cp /app/seed/dega_dstu.db /var/data/dega_dstu.db && chown $APP_UID:$APP_UID /var/data/dega_dstu.db && echo 'Initialized Render persistent disk with the bundled admin-preserving database seed.'; fi; export ASPNETCORE_URLS=http://+:${PORT:-8080}; exec gosu $APP_UID dotnet Dega.Team.WebApp.dll"]
