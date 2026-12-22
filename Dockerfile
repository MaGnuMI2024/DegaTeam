FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

COPY src/Dega.Team.WebApp/Dega.Team.WebApp.csproj src/Dega.Team.WebApp/
RUN dotnet restore src/Dega.Team.WebApp/Dega.Team.WebApp.csproj

COPY . .
RUN dotnet publish src/Dega.Team.WebApp/Dega.Team.WebApp.csproj \
    --configuration Release \
    --no-restore \
    --output /app/publish
RUN test -s /app/publish/wwwroot/_framework/blazor.web.js

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS final
WORKDIR /app
COPY --from=build /app/publish .

RUN mkdir -p /app/Data /app/App_Data \
    && test -s /app/wwwroot/_framework/blazor.web.js \
    && chown -R $APP_UID:$APP_UID /app/Data /app/App_Data

ENV ASPNETCORE_ENVIRONMENT=Production
ENV ASPNETCORE_URLS=http://0.0.0.0:8080
EXPOSE 8080
USER $APP_UID

ENTRYPOINT ["sh", "-c", "export ASPNETCORE_URLS=http://0.0.0.0:${PORT:-8080}; exec dotnet Dega.Team.WebApp.dll"]
