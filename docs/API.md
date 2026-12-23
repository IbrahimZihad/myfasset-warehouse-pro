# HTTP endpoints

- `POST /auth/login` — authenticate with email and password.
- `POST /auth/logout` — end the signed-in cookie session.
- Razor routes: `/`, `/operations`, `/employees`, `/transfers`.
- Manager workflows: `/planning` for daily and additional workload entry; `/staffing` for employee schedules and attendance.

Mutating workflow methods are implemented in `WarehouseService` and protected by application authorization rules.
