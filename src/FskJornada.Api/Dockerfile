# API do FSK Jornada. Contexto de build = raiz do repositório:
#   docker build -f src/FskJornada.Api/Dockerfile -t fsk-jornada-api .
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
# Restore em camada separada: só refaz quando algum .csproj ou o controle central de pacotes muda.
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
# tzdata: as rotinas agendam no fuso America/Sao_Paulo. libgssapi: o Npgsql procura na partida (evita erro no log).
RUN apt-get update && apt-get install -y --no-install-recommends tzdata libgssapi-krb5-2 \
    && rm -rf /var/lib/apt/lists/* \
    && mkdir -p /dados/anexos && chown -R $APP_UID /dados
WORKDIR /app
COPY --from=build /app .
ENV ASPNETCORE_URLS=http://+:8080 \
    ASPNETCORE_ENVIRONMENT=Production \
    Armazenamento__Pasta=/dados/anexos \
    DOTNET_gcServer=0
EXPOSE 8080
VOLUME ["/dados"]
# Usuário sem privilégios que já vem na imagem oficial (UID 1654).
USER $APP_UID
HEALTHCHECK --interval=30s --timeout=5s --start-period=60s --retries=3 \
  CMD bash -c 'exec 3<>/dev/tcp/127.0.0.1/8080 && printf "GET /health HTTP/1.0\r\nHost: localhost\r\n\r\n" >&3 && head -1 <&3 | grep -q " 200 "'
ENTRYPOINT ["dotnet", "FskJornada.Api.dll"]
