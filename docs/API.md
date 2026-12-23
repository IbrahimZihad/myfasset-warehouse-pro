# HTTP endpoints

- `POST /auth/login` — authenticate with email and password.
- `POST /auth/logout` — end the signed-in cookie session.
- Protected manager API (`/api`, WarehouseManager, DepartmentManager, or SuperAdmin):
  - `GET /departments`; `POST` and `PUT /departments` require warehouse-admin role.
  - `GET /employees`; `POST /employees`; `PUT /employees/{id}`; `POST /employees/{id}/deactivate`; `PUT /employees/{id}/qualifications`; `POST /employees/{id}/productivity`.
  - `GET /shifts`; `POST /shifts` requires warehouse-admin role; `POST /shifts/schedule`; `PUT /attendance/{id}`.
  - `GET /dashboard`; `POST /workloads`; `POST /workloads/{id}/progress`; `POST /workloads/{id}/additional`.
  - `GET /transfers/recommendations`; `POST /transfers/requests`; `POST /transfers/{id}/decision`.
  - CSV reports: `GET /reports/daily.csv`, `/reports/productivity.csv`, `/reports/attendance.csv`, `/reports/transfers.csv`, `/reports/progress.csv`, `/reports/overtime.csv`, and `/reports/performance.csv`.
- SuperAdmin API: `GET /api/admin/users`, `POST /api/admin/users`, and `POST /api/admin/users/{id}/deactivate`.
- Razor routes include `/`, `/operations`, `/planning`, `/forecast`, `/staffing`, `/employees`, `/transfers`, `/departments`, `/users`, and `/reports`.

API access requires the authenticated cookie. Department managers are scoped to their assigned department. Mutating workflow methods are implemented in `WarehouseService`; login form submissions use antiforgery validation and rate limiting.
