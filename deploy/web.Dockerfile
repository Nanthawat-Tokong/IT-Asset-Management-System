# Web front end for production: the built React app served by Caddy, which also terminates HTTPS and passes
# /api/* to the API. Build from the repository root: docker build -f deploy/web.Dockerfile .
FROM node:22-alpine AS build
WORKDIR /src
COPY frontend/package.json frontend/package-lock.json ./
RUN npm ci
COPY frontend/ ./
RUN npm run build

FROM caddy:2-alpine
# Security fixes for the Alpine packages published since the base image was built.
RUN apk upgrade --no-cache
COPY deploy/Caddyfile /etc/caddy/Caddyfile
COPY --from=build /src/dist /srv
