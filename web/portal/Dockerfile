# Portal + proxy de entrada (Caddy com HTTPS automático). Contexto de build = raiz do repositório:
#   docker build -f web/portal/Dockerfile -t fsk-jornada-web .
FROM node:22-alpine AS build
WORKDIR /portal
COPY web/portal/package.json web/portal/package-lock.json ./
RUN npm ci --no-audit --no-fund
COPY web/portal/ ./
RUN npm run build

FROM caddy:2-alpine
COPY deploy/caddy/Caddyfile /etc/caddy/Caddyfile
COPY --from=build /portal/dist/portal/browser /srv
