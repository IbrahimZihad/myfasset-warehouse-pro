# Architecture

WarehousePro is a modular monolith built with ASP.NET Core 11, Blazor Server, Entity Framework Core, and cookie authentication.

- Presentation: Razor components in `Components/`
- Application: `Services/WarehouseService.cs`
- Domain: `Domain/WorkloadCalculator.cs`
- Infrastructure: `Data/WarehouseDbContext.cs`
- Data models: `Models/WarehouseModels.cs`

The workload and allocation logic is isolated from Razor components. PostgreSQL is the production provider; EF Core in-memory is used for local development when no connection string is configured. Production startup applies EF Core migrations; development startup creates and seeds an in-memory database.

`WarehouseUpdateNotifier` publishes successful service mutations to connected Blazor pages in the current app process. This supports live refresh across manager circuits on a single instance. It is not a distributed event bus; multi-instance deployments need shared SignalR backplane or a message broker before expecting cross-instance updates.
