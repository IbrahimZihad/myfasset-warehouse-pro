# Deployment

Build the container:

```powershell
docker compose up --build
```

In production, configure `ConnectionStrings__WarehousePro`, HTTPS termination, persistent PostgreSQL storage, secret rotation, and database backups. Cookie authentication requires a stable application host and HTTPS.
