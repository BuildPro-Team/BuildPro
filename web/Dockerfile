FROM node:24-alpine AS build
WORKDIR /src/web
COPY web/package.json web/package-lock.json ./
RUN npm ci
COPY web/ ./
# Public path only, never a credential. Prevent inherited HTTP health fallback.
ENV VITE_API_BASE_URL=/
RUN npm run build

FROM nginx:stable-alpine
# Apply available security fixes within the selected Alpine release.
RUN apk upgrade --no-cache
COPY docker/nginx/default.conf.template /etc/nginx/templates/default.conf.template
COPY docker/nginx/nginx.conf /etc/nginx/nginx.conf
COPY --from=build /src/web/dist/ /usr/share/nginx/html/
EXPOSE 8443
