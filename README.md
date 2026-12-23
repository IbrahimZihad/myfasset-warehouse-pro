# MYFASSET WarehousePro

ASP.NET Core 11 / Blazor Server warehouse workforce and workload platform.

## Run locally

```powershell
F:\dotnet\dotnet.exe run --project src/WarehousePro.Web/WarehousePro.Web.csproj
```

Development uses an EF Core in-memory database and automatically seeds six departments, employees, shifts, workloads, and an administrator.

- URL: `http://localhost:5080` (or the URL shown by Kestrel)
- Email: `admin@warehouse.local`
- Password: `Warehouse123!`

## Run with PostgreSQL

Set `ConnectionStrings:WarehousePro` to a PostgreSQL connection string, or use Docker Compose:

```powershell
docker compose up --build
```

The application listens on `http://localhost:8080`.

## Tests

```powershell
F:\dotnet\dotnet.exe test tests/WarehousePro.Tests/WarehousePro.Tests.csproj
```
