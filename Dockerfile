FROM node:22-bookworm-slim
WORKDIR /app/service
COPY service/package*.json ./
RUN npm ci --omit=dev --no-audit --no-fund
COPY service/server.mjs service/database.mjs service/security.mjs service/downloads.mjs service/passkey.mjs service/google-identity.mjs service/passkey.html service/passkey-client.js service/passkey-client.css ./
COPY site/release/dist/ /app/site/release/dist/
ENV GLASS_BIND=0.0.0.0 GLASS_REQUIRE_POSTGRES=1 GLASS_ORIGIN=https://glass-browser.host67.com
USER node
EXPOSE 8461
CMD ["node","server.mjs"]
