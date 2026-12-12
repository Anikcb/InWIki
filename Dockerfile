# 1. Build the Angular frontend
FROM node:22-alpine AS client
WORKDIR /client
COPY src/inwiki-client/package.json src/inwiki-client/package-lock.json ./
RUN npm ci
COPY src/inwiki-client/ ./
RUN npx ng build

# 2. Build the .NET API
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS api
WORKDIR /src
COPY src/InWiki.Core/InWiki.Core.csproj src/InWiki.Core/
COPY src/InWiki.Application/InWiki.Application.csproj src/InWiki.Application/
COPY src/InWiki.Api/InWiki.Api.csproj src/InWiki.Api/
RUN dotnet restore src/InWiki.Api/InWiki.Api.csproj
COPY src/InWiki.Core/ src/InWiki.Core/
COPY src/InWiki.Application/ src/InWiki.Application/
COPY src/InWiki.Api/ src/InWiki.Api/
RUN dotnet publish src/InWiki.Api/InWiki.Api.csproj -c Release -o /app --no-restore

# 3. Runtime: the API serves the Angular files from wwwroot
FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app
COPY --from=api /app .
COPY --from=client /client/dist/inwiki-client/browser ./wwwroot
RUN mkdir -p /app/data && chown $APP_UID /app/data
USER $APP_UID
ENV ASPNETCORE_HTTP_PORTS=8080 \
    InWiki__DataPath=/app/data
EXPOSE 8080
VOLUME /app/data
ENTRYPOINT ["dotnet", "InWiki.Api.dll"]
