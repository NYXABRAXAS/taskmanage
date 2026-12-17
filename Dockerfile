# ProHorizon Task Portal - container image (used by Render; works on any Docker host).
# The React UI is already built into api/wwwroot, so only the .NET SDK is needed to build.

# ---------- build ----------
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY api/ProHorizon.TaskPortal.csproj api/
RUN dotnet restore api/ProHorizon.TaskPortal.csproj
COPY api/ api/
RUN dotnet publish api/ProHorizon.TaskPortal.csproj -c Release -o /out --no-restore

# ---------- runtime ----------
FROM mcr.microsoft.com/dotnet/aspnet:10.0
# fonts-liberation: Arial-compatible fonts for PDF exports; tzdata: Asia/Kolkata time zone
RUN apt-get update \
 && DEBIAN_FRONTEND=noninteractive apt-get install -y --no-install-recommends fonts-liberation tzdata \
 && rm -rf /var/lib/apt/lists/*
WORKDIR /app
COPY --from=build /out .
# App_Data holds logs (and the session key if Auth__JwtSecret is not set); attachments are stored in the database
RUN mkdir -p /app/App_Data && chown -R $APP_UID /app/App_Data
USER $APP_UID
ENV ASPNETCORE_ENVIRONMENT=Production \
    TZ=Asia/Kolkata
EXPOSE 10000
# Render provides the port in $PORT (default 10000)
CMD ["sh", "-c", "ASPNETCORE_URLS=http://0.0.0.0:${PORT:-10000} exec dotnet ProHorizon.TaskPortal.dll"]
