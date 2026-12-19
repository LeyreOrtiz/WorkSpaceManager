# infra/

Toda la infraestructura de la POC como código (IaC). Cada carpeta es un
stack de Docker Compose independiente:

| Carpeta | Qué levanta | Dónde corre |
|---|---|---|
| `app/` | Entorno **production**: SQL Server, inicialización de la BD, booking, space, identity, audit, gateway Ocelot (:5000) y WebApp (:3000). Keycloak opcional (`--profile auth`). | Self-hosted runner `wsm-prod` (portátil). Lo despliega `.github/workflows/deploy.yml` en cada push a `master`. |
| `monitor/` | Monitor de `/health` cada 30 s. Abre un issue **Incident** en Jira (proyecto WSM) tras 2 fallos seguidos y lo pasa a *Done* cuando se recupera. | El mismo portátil, separado de la app para que sobreviva a un despliegue roto. |
| `devlake/` | Apache DevLake v1.0.3 + Grafana + MySQL: panel DORA a partir de GitHub (PR, deployments) y Jira (incidentes). | El mismo portátil. Config UI en http://localhost:4000. |
| `db/` | Scripts SQL (esquema unificado y datos de ejemplo). Los usa `app/db-init.sh`. | — |
| `keycloak/` | Configuración y ejemplos de Keycloak. | — |

Los secretos no están en el repo: cada stack trae un `.env.example` que se
copia a `.env` (ignorado por git). En el despliegue con Actions, las
contraseñas salen de los secretos del entorno `production`.

Prueba rápida en local:

```bash
cp infra/app/.env.example infra/app/.env   # cambia las contraseñas
docker compose -f infra/app/docker-compose.yml --env-file infra/app/.env up -d --build --wait
infra/app/smoke-test.sh
```
