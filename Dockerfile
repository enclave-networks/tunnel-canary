FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build

# Tailwind CSS standalone CLI
ADD https://github.com/tailwindlabs/tailwindcss/releases/latest/download/tailwindcss-linux-x64 /usr/local/bin/tailwindcss
RUN chmod +x /usr/local/bin/tailwindcss

WORKDIR /src
COPY src/tunnel-canary.csproj .
RUN dotnet restore

ARG VERSION=0.0.0-dev
COPY src/ ./
RUN tailwindcss -i wwwroot/css/input.css -o wwwroot/css/site.css --minify
RUN dotnet publish -c Release -o /out -p:InformationalVersion=$VERSION

# ===================

FROM mcr.microsoft.com/dotnet/aspnet:10.0

ENV DOTNET_EnableDiagnostics=0

RUN apt-get update && apt-get install -y --no-install-recommends curl libcap2-bin && rm -rf /var/lib/apt/lists/* \
    && setcap cap_net_bind_service=+ep /usr/share/dotnet/dotnet
WORKDIR /app
COPY --from=build /out .
RUN mkdir -p /app/data && chown -R ubuntu:ubuntu /app

# Run as non-root so that the group_add in docker-compose.yml can grant
# Docker socket access as a supplementary group. The aspnet:10.0 base
# image ships 'ubuntu' at UID/GID 1000.
USER ubuntu

EXPOSE 80

HEALTHCHECK --timeout=5s --start-period=30s \
    CMD curl -f --silent http://localhost:80/health || exit 1

ENTRYPOINT ["dotnet", "tunnel-canary.dll"]
