# One Dockerfile for both Next.js apps. Build context is the repository root:
#   docker build -f apps/Dockerfile --build-arg APP=web \
#     --build-arg NEXT_PUBLIC_GATEWAY_URL=https://api.example.com \
#     --build-arg NEXT_PUBLIC_STORAGE_URL=https://files.example.com \
#     --build-arg NEXT_PUBLIC_SITE_URL=https://example.com -t shipforme/web .
# NEXT_PUBLIC_* values are inlined at build time, so they must be passed here. GATEWAY_URL is read at runtime.

# Install and build on the build machine's own architecture (the output is plain JavaScript), so multi-arch images
# (amd64 + arm64) do not emulate the compiler. Only the small runtime stage is built per target platform.
FROM --platform=$BUILDPLATFORM node:22-alpine AS base
RUN corepack enable
WORKDIR /repo

FROM base AS deps
COPY package.json pnpm-lock.yaml pnpm-workspace.yaml .npmrc ./
COPY apps/web/package.json apps/web/package.json
COPY apps/admin/package.json apps/admin/package.json
COPY packages/ui/package.json packages/ui/package.json
COPY packages/api-client/package.json packages/api-client/package.json
RUN --mount=type=cache,id=pnpm,target=/root/.local/share/pnpm/store \
    pnpm install --frozen-lockfile

FROM deps AS build
ARG APP
ARG NEXT_PUBLIC_GATEWAY_URL
ARG NEXT_PUBLIC_STORAGE_URL
ARG NEXT_PUBLIC_SITE_URL
ENV NEXT_TELEMETRY_DISABLED=1 \
    NEXT_PUBLIC_GATEWAY_URL=${NEXT_PUBLIC_GATEWAY_URL} \
    NEXT_PUBLIC_STORAGE_URL=${NEXT_PUBLIC_STORAGE_URL} \
    NEXT_PUBLIC_SITE_URL=${NEXT_PUBLIC_SITE_URL}
COPY tsconfig.base.json ./
COPY packages ./packages
COPY apps ./apps
RUN pnpm --filter "@shipforme/${APP}" build

FROM node:22-alpine AS runtime
ARG APP
ARG PORT=3000
ENV NODE_ENV=production \
    NEXT_TELEMETRY_DISABLED=1 \
    HOSTNAME=0.0.0.0 \
    PORT=${PORT} \
    APP=${APP}
WORKDIR /srv
# Standalone output keeps the monorepo layout: server.js lives under apps/<app>.
COPY --from=build --chown=node:node /repo/apps/${APP}/.next/standalone ./
COPY --from=build --chown=node:node /repo/apps/${APP}/.next/static ./apps/${APP}/.next/static
COPY --from=build --chown=node:node /repo/apps/${APP}/public ./apps/${APP}/public
USER node
EXPOSE ${PORT}
HEALTHCHECK --interval=15s --timeout=3s --start-period=20s --retries=5 \
  CMD wget -qO- "http://127.0.0.1:${PORT}/api/health" || exit 1
CMD ["sh", "-c", "exec node apps/${APP}/server.js"]
