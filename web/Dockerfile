# Build the static app once, on whatever machine is building: the result is the same for every kind of server.
FROM --platform=$BUILDPLATFORM node:24-alpine AS build
WORKDIR /app
COPY package.json package-lock.json ./
RUN npm ci --no-audit --no-fund
COPY . .
RUN npm run build

# The public demo (docker-compose.public.yml): Caddy, which looks after its own https certificate.
FROM caddy:2-alpine AS public
COPY Caddyfile /etc/caddy/Caddyfile
COPY --from=build /app/dist /srv
# WhatsApp, LinkedIn and the rest need whole addresses for the link's card: Caddy fills in the site's name per request.
RUN sed -i -E 's#(property="og:(url|image)" content=")/#\1https://{{.Req.Host}}/#' /srv/index.html
EXPOSE 80 443

# The local demo (docker-compose.yml): nginx, which also proxies /api to the API container.
FROM nginx:1.29-alpine AS final
RUN apk add --no-cache openssl
COPY nginx.conf /etc/nginx/conf.d/default.conf
COPY docker-https.sh /docker-entrypoint.d/05-https.sh
RUN chmod +x /docker-entrypoint.d/05-https.sh
COPY --from=build /app/dist /usr/share/nginx/html
EXPOSE 80 443
