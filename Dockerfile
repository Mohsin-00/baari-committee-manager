# The whole site in one image: the React app becomes static files, and the API serves them.

FROM node:26-slim AS web
WORKDIR /src/frontend
COPY frontend/package.json frontend/package-lock.json ./
RUN npm ci --no-audit --no-fund
COPY shared ../shared
COPY frontend ./
RUN npm run build

FROM mcr.microsoft.com/dotnet/sdk:10.0 AS api
WORKDIR /src
# Packages first: they change less often than the code, so most builds can skip this part.
COPY backend/global.json backend/Directory.Build.props backend/Directory.Packages.props ./
COPY backend/src/Baari.Domain/Baari.Domain.csproj src/Baari.Domain/
COPY backend/src/Baari.Infrastructure/Baari.Infrastructure.csproj src/Baari.Infrastructure/
COPY backend/src/Baari.Api/Baari.Api.csproj src/Baari.Api/
RUN dotnet restore src/Baari.Api
COPY backend/src src
RUN dotnet publish src/Baari.Api --configuration Release --no-restore --output /site

FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /site
COPY --from=api /site ./
COPY --from=web /src/frontend/dist wwwroot
# Payment proofs and the key that signs logins live in /data. The app's user can't write anywhere else.
RUN mkdir /data && chown $APP_UID /data
ENV Storage__Path=/data
VOLUME /data
USER $APP_UID
EXPOSE 8080
# The image has no curl, so bash asks for /healthz itself. That also checks the database.
HEALTHCHECK --interval=10s --timeout=5s --start-period=30s CMD ["bash", "-c", "exec 3<>/dev/tcp/127.0.0.1/8080 && printf 'GET /healthz HTTP/1.1\\r\\nHost: localhost\\r\\nConnection: close\\r\\n\\r\\n' >&3 && grep -q '200 OK' <&3"]
ENTRYPOINT ["dotnet", "Baari.Api.dll"]
