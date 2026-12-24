# MYFASSET WarehousePro

Warehouse workforce and workload application built with ASP.NET Core 11 and Blazor Server.

## Run locally

```powershell
dotnet run --project src/WarehousePro.Web/WarehousePro.Web.csproj
```

Development uses an EF Core in-memory database and automatically seeds six departments, employees, shifts, workloads, and a demo administrator. This in-memory data is discarded when the process restarts.

- URL: `http://localhost:5080` (or the URL shown by Kestrel)
- Email: `admin@warehouse.local`
- Password: `Warehouse123!`

These demo credentials are for local Development only. Never use them in a deployed environment.

## Run with PostgreSQL

Set `ConnectionStrings:WarehousePro` to a PostgreSQL connection string and, for a fresh database, set `WarehousePro:InitialAdminEmail` and `WarehousePro:InitialAdminPassword` through a secret manager. For Docker Compose, provide the following environment variables before starting:

```powershell
$env:WAREHOUSEPRO_DB_PASSWORD = "<strong database password>"
$env:WAREHOUSEPRO_INITIAL_ADMIN_EMAIL = "admin@example.com"
$env:WAREHOUSEPRO_INITIAL_ADMIN_PASSWORD = "<strong administrator password>"
docker compose up --build
```

The application listens on `http://localhost:8080`.

Outside Development, PostgreSQL is mandatory. Startup runs EF Core migrations and provisions the configured administrator only if no users exist. The app does not fall back to in-memory storage outside Development. Compose secrets are supplied via the environment; do not commit them to the repository.

## Tests

```powershell
dotnet test tests/WarehousePro.Tests/WarehousePro.Tests.csproj
```

## Install on Windows

Run PowerShell as Administrator:

```powershell
Set-ExecutionPolicy -Scope Process Bypass
.\scripts\Install-Windows.ps1
```

The installer creates a self-contained desktop application, stores data in SQLite under `%ProgramData%\MYFASSET`, adds a Start Menu shortcut, and opens the app at `http://localhost:5080`.
