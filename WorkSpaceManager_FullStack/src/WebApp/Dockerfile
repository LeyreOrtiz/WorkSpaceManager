# Imagen de la WebApp (React): build estático servido con nginx sin root
#   docker build -f WebApp/Dockerfile -t wsm-webapp WorkSpaceManager_FullStack/src

# --- Etapa 1: build con Node ------------------------------------------------
FROM node:22-alpine AS build
WORKDIR /app
COPY WebApp/package.json WebApp/package-lock.json ./
# react-scripts 5 declara TypeScript 4 como peer; el proyecto usa TS 5
RUN npm ci --legacy-peer-deps --no-audit --no-fund
COPY WebApp/ ./
# Las variables REACT_APP_* se incrustan en el build
ARG REACT_APP_API_URL=http://localhost:5000
ARG REACT_APP_KEYCLOAK_URL=http://localhost:8180
ENV REACT_APP_API_URL=$REACT_APP_API_URL \
    REACT_APP_KEYCLOAK_URL=$REACT_APP_KEYCLOAK_URL \
    CI=false \
    GENERATE_SOURCEMAP=false
RUN npm run build

# --- Etapa 2: nginx sin privilegios ----------------------------------------
FROM nginxinc/nginx-unprivileged:1.27-alpine AS runtime
ARG VERSION=dev
ARG REVISION=unknown
LABEL org.opencontainers.image.title="wsm-webapp" \
      org.opencontainers.image.source="https://github.com/LeyreOrtiz/WorkSpaceManager" \
      org.opencontainers.image.version="${VERSION}" \
      org.opencontainers.image.revision="${REVISION}"
COPY WebApp/nginx.conf /etc/nginx/conf.d/default.conf
COPY --from=build /app/build /usr/share/nginx/html
EXPOSE 8080
