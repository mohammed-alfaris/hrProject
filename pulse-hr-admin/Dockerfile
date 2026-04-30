# syntax=docker/dockerfile:1.6
#
# Multi-stage build for the PulseHr admin web (Vite + React).
# nginx serves the static SPA AND reverse-proxies /api/* to the API container.
#
# Build context expected to be the repo root.
# Build: docker build -f pulse-hr-admin/Dockerfile -t pulsehr-web:dev .

# ─── Build stage ─────────────────────────────────────────────────────────────────────────────
FROM node:20-alpine AS build
WORKDIR /app

COPY pulse-hr-admin/package.json pulse-hr-admin/package-lock.json* ./
RUN npm ci

COPY pulse-hr-admin/ ./

# Vite picks up VITE_API_URL at build time. Default the API to a same-origin relative path so
# nginx (next stage) can reverse-proxy /api/* without CORS. Builders may override:
#   docker build --build-arg VITE_API_URL=https://api.example.com/api/v1 ...
ARG VITE_API_URL=/api/v1
ENV VITE_API_URL=${VITE_API_URL}

RUN npm run build:prod

# ─── Runtime stage ───────────────────────────────────────────────────────────────────────────
FROM nginx:1.27-alpine AS runtime

# Drop the stock default config and ship our SPA + reverse-proxy config.
RUN rm /etc/nginx/conf.d/default.conf
COPY pulse-hr-admin/nginx.conf /etc/nginx/conf.d/default.conf

COPY --from=build /app/dist /usr/share/nginx/html

EXPOSE 80
HEALTHCHECK --interval=30s --timeout=3s --start-period=10s --retries=3 \
  CMD wget --quiet --tries=1 --spider http://127.0.0.1/ || exit 1

# nginx already runs as root → drops to nginx user for worker processes; no override needed.
