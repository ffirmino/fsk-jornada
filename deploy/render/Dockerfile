# FSK Jornada num serviço só: a API também serve o portal (Portal__Pasta). Feito para o Render gratuito,
# onde cada serviço web é um contêiner e o disco é efêmero. Contexto de build = raiz do repositório:
#   docker build -f deploy/render/Dockerfile -t fsk-jornada-render .
# No servidor próprio use docker-compose.prod.yml (API + Caddy), não este arquivo.

FROM node:22-alpine AS portal
WORKDIR /portal
COPY web/portal/package.json web/portal/package-lock.json ./
RUN npm ci --no-audit --no-fund
COPY web/portal/ ./
RUN npm run build

FROM mcr.microsoft.com/dotnet/sdk:10.0 AS api
WORKDIR /src
COPY global.json Directory.Build.props Directory.Packages.props ./
COPY src/FskJornada.Domain/FskJornada.Domain.csproj src/FskJornada.Domain/
COPY src/FskJornada.Calculo/FskJornada.Calculo.csproj src/FskJornada.Calculo/
COPY src/FskJornada.Application/FskJornada.Application.csproj src/FskJornada.Application/
COPY src/FskJornada.Infrastructure/FskJornada.Infrastructure.csproj src/FskJornada.Infrastructure/
COPY src/FskJornada.Api/FskJornada.Api.csproj src/FskJornada.Api/
RUN dotnet restore src/FskJornada.Api/FskJornada.Api.csproj
COPY src/ src/
RUN dotnet publish src/FskJornada.Api/FskJornada.Api.csproj -c Release --no-restore -o /app /p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS final
RUN apt-get update && apt-get install -y --no-install-recommends tzdata libgssapi-krb5-2 \
    && rm -rf /var/lib/apt/lists/*
WORKDIR /app
COPY --from=api /app .
COPY --from=portal /portal/dist/portal/browser ./portal
# PORT: o Render encaminha o tráfego para esta porta.
# Rotinas sem Hangfire: nada consulta o banco em segundo plano e o Neon pode desligar quando ninguém usa.
# Limite de heap: a instância gratuita tem 512 MB.
ENV ASPNETCORE_URLS=http://+:8080 \
    PORT=8080 \
    ASPNETCORE_ENVIRONMENT=Production \
    Portal__Pasta=/app/portal \
    Proxy__Encaminhado=true \
    Banco__AplicarMigrationsNaInicializacao=true \
    Rotinas__Habilitadas=false \
    Armazenamento__Tipo=S3 \
    DOTNET_gcServer=0 \
    DOTNET_GCHeapHardLimitPercent=0x4B
EXPOSE 8080
USER $APP_UID
ENTRYPOINT ["dotnet", "FskJornada.Api.dll"]
