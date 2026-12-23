# MYFASSET WarehousePro

ASP.NET Core 11 / Blazor Server warehouse workforce and workload platform.

## Run locally

```powershell
F:\dotnet\dotnet.exe run --project src/WarehousePro.Web/WarehousePro.Web.csproj
```

Development uses an EF Core in-memory database and automatically seeds six departments, employees, shifts, workloads, and a demo administrator. This in-memory data is discarded when the process restarts.

- URL: `http://localhost:5080` (or the URL shown by Kestrel)
- Email: `admin@warehouse.local`
- Password: `Warehouse123!`

These demo credentials are for local Development only. Never use them in a deployed environment.

## Run with PostgreSQL

Set `ConnectionStrings:WarehousePro` to a PostgreSQL connection string, or use Docker Compose:

```powershell
docker compose up --build
```

The application listens on `http://localhost:8080`.

Outside Development, PostgreSQL is mandatory. Configure `ConnectionStrings__WarehousePro`; for a fresh database, also configure `WarehousePro__InitialAdminEmail` and `WarehousePro__InitialAdminPassword` through a secret manager. Startup runs EF Core migrations and provisions that administrator only if no users exist. The app does not fall back to in-memory storage outside Development.

## Tests

```powershell
F:\dotnet\dotnet.exe test tests/WarehousePro.Tests/WarehousePro.Tests.csproj
```
