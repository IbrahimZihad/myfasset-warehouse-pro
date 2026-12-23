# Database

Production data is stored in PostgreSQL through EF Core. Core entities include users, departments, employees, skills, productivity records, shifts, workloads, assignments, progress, transfers, and audit logs.

Set `ConnectionStrings:WarehousePro` for production. Ensure database backups include the PostgreSQL volume or managed database. Use `Npgsql.EntityFrameworkCore.PostgreSQL`.
