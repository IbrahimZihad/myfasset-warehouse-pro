using System.Security.Claims;
using System.Text;
using Microsoft.EntityFrameworkCore;
using WarehousePro.Web.Data;
using WarehousePro.Web.Models;
using WarehousePro.Web.Services;

namespace WarehousePro.Web.Api;

public sealed record EmployeeRequest(string EmployeeNumber, string FirstName, string LastName,
    string Email, string? Phone, Guid DefaultDepartmentId, decimal Productivity = 100);
public sealed record QualificationRequest(Guid DepartmentId, int Level, bool Approved);
public sealed record ProductivityRequest(Guid DepartmentId, decimal ColliPerHour, string Period);
public sealed record WorkloadRequest(Guid DepartmentId, DateTime WorkDate, int OriginalColli,
    DateTime Deadline, string Priority, string? Notes);
public sealed record ProgressRequest(int CompletedColli, string? Notes);
public sealed record AdditionalWorkloadRequest(int AdditionalColli, string? Notes);
public sealed record ShiftRequest(string Name, TimeOnly StartTime, TimeOnly EndTime, int BreakDurationMinutes);
public sealed record ScheduleRequest(Guid EmployeeId, Guid DepartmentId, Guid ShiftId, DateTime WorkDate);
public sealed record AttendanceRequest(EmployeeStatus Status, int BreakTakenMinutes);
public sealed record TransferRequestBody(Guid EmployeeId, Guid TargetDepartmentId, string Reason);
public sealed record TransferDecisionRequest(bool Approve, string? Reason);
public sealed record DepartmentRequest(string Name, string Code, string? Description, int MinimumStaffing, bool IsActive);
public sealed record UserRequest(string Name, string Email, string Password, UserRole Role, Guid? DepartmentId);
public sealed record ApiError(string Code, string Message);
public sealed record ReportDepartmentRow(string Department, int OriginalColli, int AdditionalColli,
    int CompletedColli, int RemainingColli, string Deadline, string ProjectedFinish,
    decimal ExtraEmployeeHours, string Status);

public static class WarehouseApi
{
    public static void MapWarehouseApi(this WebApplication app)
    {
        var api = app.MapGroup("/api").RequireAuthorization("WarehouseManagers");

        api.MapGet("/departments", async (ClaimsPrincipal user, WarehouseDbContext db, CancellationToken ct) =>
        {
            var query = db.Departments.Where(x => x.IsActive);
            if (GetDepartmentScope(user) is Guid scope) query = query.Where(x => x.Id == scope);
            return Results.Ok(await query.OrderBy(x => x.Name).ToListAsync(ct));
        });
        api.MapPost("/departments", async (DepartmentRequest request, WarehouseService service, CancellationToken ct) =>
            await Execute(async () =>
            {
                await service.SaveDepartmentAsync(null, request.Name, request.Code, request.Description,
                    request.MinimumStaffing, request.IsActive, ct);
                return Results.Created();
            })).RequireAuthorization("WarehouseAdmins");
        api.MapPut("/departments/{id:guid}", async (Guid id, DepartmentRequest request,
            WarehouseService service, CancellationToken ct) =>
            await Execute(async () =>
            {
                await service.SaveDepartmentAsync(id, request.Name, request.Code, request.Description,
                    request.MinimumStaffing, request.IsActive, ct);
                return Results.NoContent();
            })).RequireAuthorization("WarehouseAdmins");

        api.MapGet("/employees", async (ClaimsPrincipal user, WarehouseDbContext db, CancellationToken ct) =>
        {
            var query = db.Employees.Include(x => x.DefaultDepartment).Where(x => x.IsActive);
            if (GetDepartmentScope(user) is Guid scope) query = query.Where(x => x.DefaultDepartmentId == scope);
            return Results.Ok(await query.OrderBy(x => x.LastName).ToListAsync(ct));
        });

        api.MapPost("/employees", async (EmployeeRequest request, ClaimsPrincipal user, WarehouseService service, CancellationToken ct) =>
        {
            if (!CanAccessDepartment(user, request.DefaultDepartmentId)) return Results.Forbid();
            if (!ValidEmployee(request, out var error)) return Error(error!);
            return await Execute(async () =>
            {
                var id = await service.CreateEmployeeAsync(ToEdit(request), request.Productivity, ct);
                return Results.Created($"/api/employees/{id}", new { id });
            });
        });

        api.MapPut("/employees/{id:guid}", async (Guid id, EmployeeRequest request, ClaimsPrincipal user,
            WarehouseDbContext db, WarehouseService service, CancellationToken ct) =>
        {
            var currentDepartment = await db.Employees.Where(x => x.Id == id).Select(x => (Guid?)x.DefaultDepartmentId).FirstOrDefaultAsync(ct);
            if (!currentDepartment.HasValue) return Results.NotFound();
            if (!CanAccessDepartment(user, currentDepartment.Value) || !CanAccessDepartment(user, request.DefaultDepartmentId))
                return Results.Forbid();
            if (!ValidEmployee(request, out var error)) return Error(error!);
            return await Execute(async () =>
            {
                await service.UpdateEmployeeAsync(id, ToEdit(request), ct);
                return Results.NoContent();
            });
        });

        api.MapPost("/employees/{id:guid}/deactivate", async (Guid id, ClaimsPrincipal user,
            WarehouseDbContext db, WarehouseService service, CancellationToken ct) =>
            await Execute(async () =>
            {
                var departmentId = await db.Employees.Where(x => x.Id == id).Select(x => (Guid?)x.DefaultDepartmentId).FirstOrDefaultAsync(ct);
                if (!departmentId.HasValue) return Results.NotFound();
                if (!CanAccessDepartment(user, departmentId.Value)) return Results.Forbid();
                await service.DeactivateEmployeeAsync(id, ct);
                return Results.NoContent();
            }));

        api.MapPut("/employees/{id:guid}/qualifications", async (Guid id, QualificationRequest request,
            ClaimsPrincipal user, WarehouseService service, CancellationToken ct) =>
            await Execute(async () =>
            {
                if (!CanAccessDepartment(user, request.DepartmentId)) return Results.Forbid();
                await service.SetQualificationAsync(id, request.DepartmentId, request.Level, request.Approved, ct);
                return Results.NoContent();
            }));

        api.MapPost("/employees/{id:guid}/productivity", async (Guid id, ProductivityRequest request,
            ClaimsPrincipal user, WarehouseService service, CancellationToken ct) =>
            await Execute(async () =>
            {
                if (!CanAccessDepartment(user, request.DepartmentId)) return Results.Forbid();
                await service.AddProductivityRecordAsync(id, request.DepartmentId, request.ColliPerHour, request.Period, ct);
                return Results.Created();
            }));

        api.MapGet("/shifts", async (WarehouseDbContext db, CancellationToken ct) =>
            Results.Ok(await db.Shifts.Where(x => x.IsActive).OrderBy(x => x.StartTime).ToListAsync(ct)));
        api.MapPost("/shifts", async (ShiftRequest request, WarehouseService service, CancellationToken ct) =>
            await Execute(async () =>
            {
                var id = await service.CreateShiftAsync(request.Name, request.StartTime, request.EndTime,
                    request.BreakDurationMinutes, ct);
                return Results.Created($"/api/shifts/{id}", new { id });
            }));
        api.MapPost("/shifts/schedule", async (ScheduleRequest request, ClaimsPrincipal user,
            WarehouseService service, CancellationToken ct) =>
            await Execute(async () =>
            {
                if (!CanAccessDepartment(user, request.DepartmentId)) return Results.Forbid();
                await service.ScheduleEmployeeAsync(request.EmployeeId, request.DepartmentId, request.ShiftId, request.WorkDate, ct);
                return Results.NoContent();
            }));
        api.MapPut("/attendance/{id:guid}", async (Guid id, AttendanceRequest request,
            ClaimsPrincipal user, WarehouseDbContext db, WarehouseService service, CancellationToken ct) =>
            await Execute(async () =>
            {
                var departmentId = await db.EmployeeShifts.Where(x => x.Id == id)
                    .Select(x => (Guid?)x.DepartmentId).FirstOrDefaultAsync(ct);
                if (!departmentId.HasValue) return Results.NotFound();
                if (!CanAccessDepartment(user, departmentId.Value)) return Results.Forbid();
                await service.UpdateAttendanceAsync(id, request.Status, request.BreakTakenMinutes, ct);
                return Results.NoContent();
            }));

        api.MapGet("/dashboard", async (DateTime? workDate, ClaimsPrincipal user, WarehouseService service, CancellationToken ct) =>
        {
            var result = await service.GetDepartmentStatusesAsync(workDate, ct);
            var scope = GetDepartmentScope(user);
            return Results.Ok(scope.HasValue ? result.Where(x => x.Department.Id == scope.Value) : result);
        });

        api.MapPost("/workloads", async (WorkloadRequest request, ClaimsPrincipal user, WarehouseService service, CancellationToken ct) =>
            await Execute(async () =>
            {
                if (!CanAccessDepartment(user, request.DepartmentId)) return Results.Forbid();
                await service.SaveDailyWorkloadAsync(request.DepartmentId, request.WorkDate, request.OriginalColli,
                    request.Deadline, request.Priority, request.Notes, ct);
                return Results.Ok();
            }));

        api.MapPost("/workloads/{id:guid}/progress", async (Guid id, ProgressRequest request,
            ClaimsPrincipal user, WarehouseDbContext db, WarehouseService service, CancellationToken ct) =>
            await Execute(async () =>
            {
                var departmentId = await db.Workloads.Where(x => x.Id == id).Select(x => (Guid?)x.DepartmentId).FirstOrDefaultAsync(ct);
                if (!departmentId.HasValue) return Results.NotFound();
                if (!CanAccessDepartment(user, departmentId.Value)) return Results.Forbid();
                var completed = await service.RecordProgressAsync(id, request.CompletedColli, request.Notes, ct);
                return Results.Ok(new { completedColli = completed });
            }));

        api.MapPost("/workloads/{id:guid}/additional", async (Guid id, AdditionalWorkloadRequest request,
            ClaimsPrincipal user, WarehouseDbContext db, WarehouseService service, CancellationToken ct) =>
            await Execute(async () =>
            {
                var departmentId = await db.Workloads.Where(x => x.Id == id).Select(x => (Guid?)x.DepartmentId).FirstOrDefaultAsync(ct);
                if (!departmentId.HasValue) return Results.NotFound();
                if (!CanAccessDepartment(user, departmentId.Value)) return Results.Forbid();
                await service.AddAdditionalWorkloadAsync(id, request.AdditionalColli, request.Notes, ct);
                return Results.NoContent();
            }));

        api.MapGet("/transfers/recommendations", async (DateTime? workDate, ClaimsPrincipal user,
            WarehouseService service, CancellationToken ct) =>
        {
            var recommendations = await service.GetTransferRecommendationsAsync(workDate, GetDepartmentScope(user), ct);
            var scope = GetDepartmentScope(user);
            return Results.Ok(scope.HasValue
                ? recommendations.Where(x => x.TargetDepartmentId == scope.Value)
                : recommendations);
        });
        api.MapPost("/transfers/requests", async (TransferRequestBody request, HttpContext context,
            WarehouseDbContext db, WarehouseService service, CancellationToken ct) =>
            await Execute(async () =>
            {
                var employeeDepartment = await db.EmployeeShifts
                    .Where(x => x.EmployeeId == request.EmployeeId && x.WorkDate.Date == DateTime.Today)
                    .Select(x => (Guid?)x.DepartmentId).FirstOrDefaultAsync(ct);
                var sourceDepartment = employeeDepartment ??
                    await db.Employees.Where(x => x.Id == request.EmployeeId).Select(x => (Guid?)x.DefaultDepartmentId).FirstOrDefaultAsync(ct);
                if (!sourceDepartment.HasValue) return Results.NotFound();
                if (!CanAccessDepartment(context.User, sourceDepartment.Value) &&
                    !CanAccessDepartment(context.User, request.TargetDepartmentId)) return Results.Forbid();
                Guid.TryParse(context.User.FindFirstValue(ClaimTypes.NameIdentifier), out var requestedBy);
                await service.RequestTransferAsync(request.EmployeeId, request.TargetDepartmentId, request.Reason,
                    requestedBy == Guid.Empty ? null : requestedBy, ct);
                return Results.Ok();
            }));
        api.MapPost("/transfers/{id:guid}/decision", async (Guid id, TransferDecisionRequest request,
            HttpContext context, WarehouseDbContext db, WarehouseService service, CancellationToken ct) =>
            await Execute(async () =>
            {
                var transfer = await db.TransferRequests.FirstOrDefaultAsync(x => x.Id == id, ct);
                if (transfer == null) return Results.NotFound();
                if (!CanAccessDepartment(context.User, transfer.SourceDepartmentId) &&
                    !CanAccessDepartment(context.User, transfer.TargetDepartmentId)) return Results.Forbid();
                Guid.TryParse(context.User.FindFirstValue(ClaimTypes.NameIdentifier), out var approvedBy);
                await service.DecideTransferAsync(id, request.Approve, request.Reason,
                    approvedBy == Guid.Empty ? null : approvedBy, ct);
                return Results.NoContent();
            }));

        api.MapGet("/reports/daily.csv", async (DateTime? date, Guid? departmentId, ClaimsPrincipal user,
            WarehouseDbContext db, WarehouseService service, CancellationToken ct) =>
        {
            if (!ResolveReportDepartment(user, ref departmentId, out var scopeFailure)) return scopeFailure!;
            var reportDate = (date ?? DateTime.Today).Date;
            var workloads = await db.Workloads.Include(x => x.Department)
                .Where(x => x.WorkDate.Date == reportDate &&
                            (!departmentId.HasValue || x.DepartmentId == departmentId.Value))
                .OrderBy(x => x.Department!.Name).ToListAsync(ct);
            var forecasts = (await service.GetDepartmentStatusesAsync(reportDate, ct))
                .ToDictionary(x => x.Department.Id);
            var builder = new StringBuilder("Department,OriginalColli,AdditionalColli,CompletedColli,RemainingColli,Deadline,ProjectedFinish,ExtraEmployeeHours,Status\r\n");
            foreach (var workload in workloads)
            {
                var forecast = forecasts[workload.DepartmentId];
                var row = new ReportDepartmentRow(
                    workload.Department?.Name ?? "",
                    workload.OriginalColli,
                    workload.AdditionalColli,
                    workload.CompletedColli,
                    forecast.RemainingColli,
                    workload.Deadline.ToString("HH:mm"),
                    forecast.ProjectedCompletionAt?.ToString("HH:mm") ?? "Awaiting attendance",
                    forecast.ExtraEmployeeHours,
                    forecast.Status);
                builder.AppendLine(string.Join(",", new[]
                {
                    Csv(row.Department), row.OriginalColli.ToString(), row.AdditionalColli.ToString(),
                    row.CompletedColli.ToString(), row.RemainingColli.ToString(), Csv(row.Deadline),
                    Csv(row.ProjectedFinish), row.ExtraEmployeeHours.ToString("0.0"), Csv(row.Status)
                }));
            }
            return Results.File(Encoding.UTF8.GetBytes(builder.ToString()), "text/csv",
                $"warehouse-report-{reportDate:yyyy-MM-dd}.csv");
        });

        api.MapGet("/reports/productivity.csv", async (DateTime from, DateTime to, Guid? departmentId,
            ClaimsPrincipal user, WarehouseDbContext db, CancellationToken ct) =>
        {
            if (!ResolveReportDepartment(user, ref departmentId, out var scopeFailure)) return scopeFailure!;
            if (to.Date < from.Date) return Error("'to' must be on or after 'from'.");
            var measurements = await db.EmployeeProductivities.Include(x => x.Employee).Include(x => x.Department)
                .Where(x => x.EffectiveFrom >= from.Date && x.EffectiveFrom < to.Date.AddDays(1) &&
                            (!departmentId.HasValue || x.DepartmentId == departmentId.Value))
                .OrderBy(x => x.EffectiveFrom).ToListAsync(ct);
            var csv = new StringBuilder("EffectiveFrom,EmployeeNumber,Employee,Department,ColliPerHour,MeasurementPeriod\r\n");
            foreach (var measurement in measurements)
                csv.AppendLine(string.Join(",", new[]
                {
                    Csv(measurement.EffectiveFrom.ToString("yyyy-MM-dd HH:mm")),
                    Csv(measurement.Employee?.EmployeeNumber ?? ""),
                    Csv($"{measurement.Employee?.FirstName} {measurement.Employee?.LastName}"),
                    Csv(measurement.Department?.Name ?? ""),
                    measurement.AverageColliPerHour.ToString("0.##"),
                    Csv(measurement.MeasurementPeriod)
                }));
            return Results.File(Encoding.UTF8.GetBytes(csv.ToString()), "text/csv", "warehouse-productivity.csv");
        });

        api.MapGet("/reports/attendance.csv", async (DateTime from, DateTime to, Guid? departmentId,
            ClaimsPrincipal user, WarehouseDbContext db, CancellationToken ct) =>
        {
            if (!ResolveReportDepartment(user, ref departmentId, out var scopeFailure)) return scopeFailure!;
            if (to.Date < from.Date) return Error("'to' must be on or after 'from'.");
            var rows = await db.EmployeeShifts.Include(x => x.Employee).Include(x => x.Department).Include(x => x.Shift)
                .Where(x => x.WorkDate.Date >= from.Date && x.WorkDate.Date <= to.Date &&
                            (!departmentId.HasValue || x.DepartmentId == departmentId.Value))
                .OrderBy(x => x.WorkDate).ThenBy(x => x.Employee!.LastName).ToListAsync(ct);
            var csv = new StringBuilder("WorkDate,EmployeeNumber,Employee,Department,Shift,Status,BreakTakenMinutes,ActualStart,ActualEnd\r\n");
            foreach (var row in rows)
                csv.AppendLine(string.Join(",", new[]
                {
                    Csv(row.WorkDate.ToString("yyyy-MM-dd")),
                    Csv(row.Employee?.EmployeeNumber ?? ""),
                    Csv($"{row.Employee?.FirstName} {row.Employee?.LastName}"),
                    Csv(row.Department?.Name ?? ""),
                    Csv(row.Shift?.Name ?? ""),
                    Csv(row.Status),
                    row.BreakTakenMinutes.ToString(),
                    Csv(row.ActualStartTime?.ToString("HH:mm") ?? ""),
                    Csv(row.ActualEndTime?.ToString("HH:mm") ?? "")
                }));
            return Results.File(Encoding.UTF8.GetBytes(csv.ToString()), "text/csv", "warehouse-attendance.csv");
        });

        api.MapGet("/reports/transfers.csv", async (DateTime from, DateTime to, ClaimsPrincipal user,
            WarehouseDbContext db, CancellationToken ct) =>
        {
            if (to.Date < from.Date) return Error("'to' must be on or after 'from'.");
            if (GetDepartmentScope(user) is Guid scope)
            {
                var rowsForScope = await db.TransferRequests.Include(x => x.Employee).Include(x => x.SourceDepartment).Include(x => x.TargetDepartment)
                    .Where(x => x.RequestedAt.Date >= from.Date && x.RequestedAt.Date <= to.Date &&
                                (x.SourceDepartmentId == scope || x.TargetDepartmentId == scope))
                    .OrderBy(x => x.RequestedAt).ToListAsync(ct);
                return TransferCsv(rowsForScope);
            }
            if (to.Date < from.Date) return Error("'to' must be on or after 'from'.");
            var rows = await db.TransferRequests.Include(x => x.Employee).Include(x => x.SourceDepartment).Include(x => x.TargetDepartment)
                .Where(x => x.RequestedAt.Date >= from.Date && x.RequestedAt.Date <= to.Date)
                .OrderBy(x => x.RequestedAt).ToListAsync(ct);
            var csv = new StringBuilder("RequestedAt,EmployeeNumber,Employee,SourceDepartment,TargetDepartment,Status,Reason,RejectionReason\r\n");
            foreach (var row in rows)
                csv.AppendLine(string.Join(",", new[]
                {
                    Csv(row.RequestedAt.ToString("yyyy-MM-dd HH:mm")),
                    Csv(row.Employee?.EmployeeNumber ?? ""),
                    Csv($"{row.Employee?.FirstName} {row.Employee?.LastName}"),
                    Csv(row.SourceDepartment?.Name ?? ""),
                    Csv(row.TargetDepartment?.Name ?? ""),
                    Csv(row.Status.ToString()),
                    Csv(row.Reason ?? ""),
                    Csv(row.RejectionReason ?? "")
                }));
            return Results.File(Encoding.UTF8.GetBytes(csv.ToString()), "text/csv", "warehouse-transfers.csv");
        });

        api.MapGet("/reports/progress.csv", async (DateTime from, DateTime to, Guid? departmentId,
            ClaimsPrincipal user, WarehouseDbContext db, CancellationToken ct) =>
        {
            if (!ResolveReportDepartment(user, ref departmentId, out var scopeFailure)) return scopeFailure!;
            if (to.Date < from.Date) return Error("'to' must be on or after 'from'.");
            var rows = await db.WorkProgresses.Include(x => x.Workload).ThenInclude(x => x!.Department)
                .Where(x => x.RecordedAt.Date >= from.Date && x.RecordedAt.Date <= to.Date &&
                            (!departmentId.HasValue || x.Workload!.DepartmentId == departmentId.Value))
                .OrderBy(x => x.RecordedAt).ToListAsync(ct);
            var csv = new StringBuilder("RecordedAt,Department,ProgressColli,RecordedBy,Notes\r\n");
            foreach (var row in rows)
                csv.AppendLine(string.Join(",", new[]
                {
                    Csv(row.RecordedAt.ToString("yyyy-MM-dd HH:mm")),
                    Csv(row.Workload?.Department?.Name ?? ""),
                    row.CompletedColli.ToString(),
                    Csv(row.RecordedBy ?? ""),
                    Csv(row.Notes ?? "")
                }));
            return Results.File(Encoding.UTF8.GetBytes(csv.ToString()), "text/csv", "warehouse-progress.csv");
        });

        api.MapGet("/reports/overtime.csv", async (DateTime from, DateTime to, Guid? departmentId,
            ClaimsPrincipal user, WarehouseDbContext db, CancellationToken ct) =>
        {
            if (!ResolveReportDepartment(user, ref departmentId, out var scopeFailure)) return scopeFailure!;
            if (to.Date < from.Date) return Error("'to' must be on or after 'from'.");
            var shifts = await db.EmployeeShifts.Include(x => x.Employee).Include(x => x.Department).Include(x => x.Shift)
                .Where(x => x.WorkDate.Date >= from.Date && x.WorkDate.Date <= to.Date &&
                            (!departmentId.HasValue || x.DepartmentId == departmentId.Value))
                .OrderBy(x => x.WorkDate).ThenBy(x => x.Employee!.LastName).ToListAsync(ct);
            var csv = new StringBuilder("WorkDate,EmployeeNumber,Employee,Department,Shift,Status,PlannedEnd,ActualEnd,OvertimeMinutes\r\n");
            foreach (var row in shifts)
            {
                var plannedEnd = row.Shift == null
                    ? (DateTime?)null
                    : row.WorkDate.Date + row.Shift.EndTime.ToTimeSpan() +
                      (row.Shift.EndTime <= row.Shift.StartTime ? TimeSpan.FromDays(1) : TimeSpan.Zero);
                var overtime = row.Status == "Finished" && row.ActualEndTime.HasValue && plannedEnd.HasValue
                    ? Math.Max(0, (int)Math.Round((row.ActualEndTime.Value - plannedEnd.Value).TotalMinutes))
                    : 0;
                csv.AppendLine(string.Join(",", new[]
                {
                    Csv(row.WorkDate.ToString("yyyy-MM-dd")),
                    Csv(row.Employee?.EmployeeNumber ?? ""),
                    Csv($"{row.Employee?.FirstName} {row.Employee?.LastName}"),
                    Csv(row.Department?.Name ?? ""),
                    Csv(row.Shift?.Name ?? ""),
                    Csv(row.Status),
                    Csv(plannedEnd?.ToString("yyyy-MM-dd HH:mm") ?? ""),
                    Csv(row.ActualEndTime?.ToString("yyyy-MM-dd HH:mm") ?? ""),
                    overtime.ToString()
                }));
            }
            return Results.File(Encoding.UTF8.GetBytes(csv.ToString()), "text/csv", "warehouse-overtime.csv");
        });

        api.MapGet("/reports/performance.csv", async (DateTime from, DateTime to, Guid? departmentId,
            ClaimsPrincipal user, WarehouseDbContext db, CancellationToken ct) =>
        {
            if (!ResolveReportDepartment(user, ref departmentId, out var scopeFailure)) return scopeFailure!;
            if (to.Date < from.Date) return Error("'to' must be on or after 'from'.");
            var workloads = await db.Workloads.Include(x => x.Department)
                .Where(x => x.WorkDate.Date >= from.Date && x.WorkDate.Date <= to.Date &&
                            (!departmentId.HasValue || x.DepartmentId == departmentId.Value))
                .OrderBy(x => x.WorkDate).ThenBy(x => x.Department!.Name).ToListAsync(ct);
            var workloadIds = workloads.Select(x => x.Id).ToArray();
            var progress = await db.WorkProgresses.Where(x => workloadIds.Contains(x.WorkloadId))
                .OrderBy(x => x.RecordedAt).ToListAsync(ct);
            var finalProgress = progress.GroupBy(x => x.WorkloadId)
                .ToDictionary(x => x.Key, x => x.Last().RecordedAt);
            var csv = new StringBuilder("WorkDate,Department,PlannedDeadline,CompletedColli,TotalColli,ActualFinish,VarianceMinutes,Result\r\n");
            foreach (var workload in workloads)
            {
                var total = workload.OriginalColli + workload.AdditionalColli;
                var hasFinishTime = finalProgress.TryGetValue(workload.Id, out var actualFinish);
                var isComplete = workload.CompletedColli >= total && hasFinishTime;
                var variance = isComplete ? (int?)Math.Round((actualFinish - workload.Deadline).TotalMinutes) : null;
                csv.AppendLine(string.Join(",", new[]
                {
                    Csv(workload.WorkDate.ToString("yyyy-MM-dd")),
                    Csv(workload.Department?.Name ?? ""),
                    Csv(workload.Deadline.ToString("yyyy-MM-dd HH:mm")),
                    workload.CompletedColli.ToString(),
                    total.ToString(),
                    isComplete ? Csv(actualFinish.ToString("yyyy-MM-dd HH:mm")) : "",
                    variance?.ToString() ?? "",
                    isComplete ? (variance.GetValueOrDefault() <= 0 ? "On time" : "Late") : "Incomplete"
                }));
            }
            return Results.File(Encoding.UTF8.GetBytes(csv.ToString()), "text/csv", "warehouse-performance.csv");
        });

        var admin = app.MapGroup("/api/admin").RequireAuthorization("SuperAdmins");
        admin.MapGet("/users", async (WarehouseDbContext db, CancellationToken ct) =>
            Results.Ok(await db.Users.Include(x => x.Department)
                .OrderBy(x => x.Email)
                .Select(x => new { x.Id, x.Name, x.Email, x.Role, x.DepartmentId, Department = x.Department!.Name, x.IsActive })
                .ToListAsync(ct)));
        admin.MapPost("/users", async (UserRequest request, WarehouseService service, CancellationToken ct) =>
            await Execute(async () =>
            {
                var id = await service.CreateUserAsync(request.Name, request.Email, request.Password,
                    request.Role, request.DepartmentId, ct);
                return Results.Created($"/api/admin/users/{id}", new { id });
            }));
        admin.MapPost("/users/{id:guid}/deactivate", async (Guid id, WarehouseService service, CancellationToken ct) =>
            await Execute(async () =>
            {
                await service.DeactivateUserAsync(id, ct);
                return Results.NoContent();
            }));
    }

    private static Guid? GetDepartmentScope(ClaimsPrincipal user)
    {
        if (user.IsInRole(UserRole.SuperAdmin.ToString()) ||
            user.IsInRole(UserRole.WarehouseManager.ToString()))
            return null;
        return Guid.TryParse(user.FindFirstValue("department_id"), out var departmentId)
            ? departmentId
            : Guid.Empty;
    }

    private static bool CanAccessDepartment(ClaimsPrincipal user, Guid departmentId)
    {
        var scope = GetDepartmentScope(user);
        return scope == null || scope == departmentId;
    }

    private static bool ResolveReportDepartment(ClaimsPrincipal user, ref Guid? departmentId, out IResult? failure)
    {
        var scope = GetDepartmentScope(user);
        if (scope == Guid.Empty)
        {
            failure = Results.Forbid();
            return false;
        }
        if (scope.HasValue)
        {
            if (departmentId.HasValue && departmentId.Value != scope.Value)
            {
                failure = Results.Forbid();
                return false;
            }
            departmentId = scope;
        }
        failure = null;
        return true;
    }

    private static IResult TransferCsv(IEnumerable<TransferRequest> rows)
    {
        var csv = new StringBuilder("RequestedAt,EmployeeNumber,Employee,SourceDepartment,TargetDepartment,Status,Reason,RejectionReason\r\n");
        foreach (var row in rows)
            csv.AppendLine(string.Join(",", new[]
            {
                Csv(row.RequestedAt.ToString("yyyy-MM-dd HH:mm")),
                Csv(row.Employee?.EmployeeNumber ?? ""),
                Csv($"{row.Employee?.FirstName} {row.Employee?.LastName}"),
                Csv(row.SourceDepartment?.Name ?? ""),
                Csv(row.TargetDepartment?.Name ?? ""),
                Csv(row.Status.ToString()),
                Csv(row.Reason ?? ""),
                Csv(row.RejectionReason ?? "")
            }));
        return Results.File(Encoding.UTF8.GetBytes(csv.ToString()), "text/csv", "warehouse-transfers.csv");
    }

    private static EmployeeEdit ToEdit(EmployeeRequest request) =>
        new(request.EmployeeNumber, request.FirstName, request.LastName, request.Email, request.Phone, request.DefaultDepartmentId);

    private static bool ValidEmployee(EmployeeRequest request, out string? error)
    {
        error = null;
        if (string.IsNullOrWhiteSpace(request.EmployeeNumber) ||
            string.IsNullOrWhiteSpace(request.FirstName) ||
            string.IsNullOrWhiteSpace(request.LastName) ||
            string.IsNullOrWhiteSpace(request.Email))
            error = "Employee number, first name, last name, and email are required.";
        else if (request.Productivity <= 0)
            error = "Productivity must be greater than zero.";
        return error == null;
    }

    private static IResult Error(string message) =>
        Results.Json(new ApiError("validation_error", message), statusCode: StatusCodes.Status400BadRequest);

    private static async Task<IResult> Execute(Func<Task<IResult>> action)
    {
        try { return await action(); }
        catch (InvalidOperationException ex) { return Error(ex.Message); }
    }

    private static string Csv(string value)
    {
        var safe = value.Length > 0 && value[0] is '=' or '+' or '-' or '@' ? "'" + value : value;
        return "\"" + safe.Replace("\"", "\"\"") + "\"";
    }
}
