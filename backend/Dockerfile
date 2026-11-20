# API image for production. Build from the repository root (global.json pins the SDK):
#   docker build -f backend/Dockerfile .
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY global.json ./
COPY backend/ItAsset.Api/ItAsset.Api.csproj backend/ItAsset.Api/
RUN dotnet restore backend/ItAsset.Api/ItAsset.Api.csproj
COPY backend/ItAsset.Api/ backend/ItAsset.Api/
RUN dotnet publish backend/ItAsset.Api/ItAsset.Api.csproj -c Release -o /app --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app
COPY --from=build /app .
# Attachments volume: created here so a new named volume starts out writable by the non-root user.
RUN mkdir -p /data/attachments && chown "$APP_UID" /data/attachments
# The image's built-in non-root user.
USER $APP_UID
ENV ASPNETCORE_URLS=http://+:8080 \
    ASPNETCORE_ENVIRONMENT=Production
EXPOSE 8080
ENTRYPOINT ["dotnet", "ItAsset.Api.dll"]
