# Web app (Blazor UI + REST API) in a container. Image tags checked on mcr.microsoft.com on 2026-12-10.
# Build:  docker build -t audit-analytics .
# Run:    docker run --rm -p 127.0.0.1:8080:8080 audit-analytics   then open http://localhost:8080
# The app has no sign-in (docs/LIMITATIONS.md): publish the port on 127.0.0.1 only.

FROM mcr.microsoft.com/dotnet/sdk:10.0.405 AS build
WORKDIR /src
COPY . .
RUN dotnet publish src/AuditAnalytics.Web -c Release -o /app

FROM mcr.microsoft.com/dotnet/aspnet:10.0.16
WORKDIR /app
COPY --from=build /app .
# The .NET images listen on port 8080 and provide a non-root "app" user.
USER $APP_UID
EXPOSE 8080
ENTRYPOINT ["dotnet", "AuditAnalytics.Web.dll"]
