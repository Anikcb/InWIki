# Build stage
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY src/InWiki.Core/InWiki.Core.csproj src/InWiki.Core/
COPY src/InWiki.Web/InWiki.Web.csproj src/InWiki.Web/
RUN dotnet restore src/InWiki.Web/InWiki.Web.csproj
COPY src/ src/
# Restore again with the full source: Blazor's framework script (blazor.web.js)
# is only picked up when the components are present.
RUN dotnet publish src/InWiki.Web/InWiki.Web.csproj -c Release -o /app

# Runtime stage
FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app
COPY --from=build /app .
RUN mkdir -p /app/data && chown $APP_UID /app/data
USER $APP_UID
ENV ASPNETCORE_HTTP_PORTS=8080 \
    InWiki__DataPath=/app/data
EXPOSE 8080
VOLUME /app/data
ENTRYPOINT ["dotnet", "InWiki.Web.dll"]
