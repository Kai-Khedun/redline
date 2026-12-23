# Build the static app, then serve it with nginx, which also proxies /api to the API container.
FROM node:24-alpine AS build
WORKDIR /app
COPY package.json package-lock.json ./
RUN npm ci --no-audit --no-fund
COPY . .
RUN npm run build

FROM nginx:1.29-alpine AS final
RUN apk add --no-cache openssl
COPY nginx.conf /etc/nginx/conf.d/default.conf
COPY docker-https.sh /docker-entrypoint.d/05-https.sh
RUN chmod +x /docker-entrypoint.d/05-https.sh
COPY --from=build /app/dist /usr/share/nginx/html
EXPOSE 80 443
