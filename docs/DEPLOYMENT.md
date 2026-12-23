# Deployment

## Docker Compose

Set `WAREHOUSEPRO_DB_PASSWORD`, `WAREHOUSEPRO_INITIAL_ADMIN_EMAIL`, and `WAREHOUSEPRO_INITIAL_ADMIN_PASSWORD` in the environment or a local, untracked Compose `.env` file, then run:

```powershell
docker compose up --build
```

Compose fails startup when a required secret is missing. Do not commit the secrets or use the Development demo credentials in production.

## Production requirements

Configure `ConnectionStrings__WarehousePro`, `WarehousePro__InitialAdminEmail`, and `WarehousePro__InitialAdminPassword` through a secret manager. Startup applies database migrations and only creates the initial administrator when no users exist. The application requires PostgreSQL outside Development and does not silently fall back to an in-memory database.

Terminate TLS at a trusted reverse proxy and forward HTTPS correctly; production auth cookies are marked Secure. Keep PostgreSQL data on persistent storage, restrict database network access, rotate credentials, and take regular encrypted backups. This repository does not run or verify automatic backups: use your database provider's backup tooling, and periodically test restore to a separate database. A single-instance deployment is needed for process-local live update notifications; multi-instance deployments need a shared event mechanism.
