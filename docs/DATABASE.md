# Database

Production data is stored in PostgreSQL through EF Core. Core entities include users, departments, employees, skills, productivity records, shifts, workloads, assignments, progress, transfers, and audit logs.

Set `ConnectionStrings:WarehousePro` for production. EF Core migrations are applied at application startup outside Development; Development creates an in-memory schema and seed data instead. Use `Npgsql.EntityFrameworkCore.PostgreSQL`.

Back up the PostgreSQL database or persistent volume using provider tooling, encrypt backups, and verify recovery by restoring to a separate database. Backup scheduling and restore automation are deployment responsibilities, not application features.
