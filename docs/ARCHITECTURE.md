# Architecture

WarehousePro is a modular monolith built with ASP.NET Core 11, Blazor Server, Entity Framework Core, and cookie authentication.

- Presentation: Razor components in `Components/`
- Application: `Services/WarehouseService.cs`
- Domain: `Domain/WorkloadCalculator.cs`
- Infrastructure: `Data/WarehouseDbContext.cs`
- Data models: `Models/WarehouseModels.cs`

The workload and allocation logic is isolated from Razor components. PostgreSQL is the production provider; EF Core in-memory is used for local development when no connection string is configured.
