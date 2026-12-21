FROM node:22-bookworm-slim
WORKDIR /app/service
COPY service/package*.json ./
RUN npm ci --omit=dev --no-audit --no-fund
COPY service/server.mjs service/database.mjs service/downloads.mjs service/release-download.json ./
COPY site/release/dist/ /app/site/release/dist/
ENV GLASS_BIND=0.0.0.0 GLASS_REQUIRE_POSTGRES=1
USER node
EXPOSE 8461
CMD ["node","server.mjs"]
