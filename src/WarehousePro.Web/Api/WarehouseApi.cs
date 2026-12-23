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
public sealed record ApiError(string Code, string Message);
public sealed record ReportDepartmentRow(string Department, int OriginalColli, int AdditionalColli,
    int CompletedColli, int RemainingColli, string Deadline, string ProjectedFinish,
    decimal ExtraEmployeeHours, string Status);

public static class WarehouseApi
{
    public static void MapWarehouseApi(this WebApplication app)
    {
        var api = app.MapGroup("/api").RequireAuthorization("WarehouseManagers");

        api.MapGet("/departments", async (WarehouseDbContext db, CancellationToken ct) =>
            Results.Ok(await db.Departments.Where(x => x.IsActive).OrderBy(x => x.Name).ToListAsync(ct)));

        api.MapGet("/employees", async (WarehouseDbContext db, CancellationToken ct) =>
            Results.Ok(await db.Employees.Include(x => x.DefaultDepartment).Where(x => x.IsActive)
                .OrderBy(x => x.LastName).ToListAsync(ct)));

        api.MapPost("/employees", async (EmployeeRequest request, WarehouseService service, CancellationToken ct) =>
        {
            if (!ValidEmployee(request, out var error)) return Error(error!);
            return await Execute(async () =>
            {
                var id = await service.CreateEmployeeAsync(ToEdit(request), request.Productivity, ct);
                return Results.Created($"/api/employees/{id}", new { id });
            });
        });

        api.MapPut("/employees/{id:guid}", async (Guid id, EmployeeRequest request, WarehouseService service, CancellationToken ct) =>
        {
            if (!ValidEmployee(request, out var error)) return Error(error!);
            return await Execute(async () =>
            {
                await service.UpdateEmployeeAsync(id, ToEdit(request), ct);
                return Results.NoContent();
            });
        });

        api.MapPost("/employees/{id:guid}/deactivate", async (Guid id, WarehouseService service, CancellationToken ct) =>
            await Execute(async () =>
            {
                await service.DeactivateEmployeeAsync(id, ct);
                return Results.NoContent();
            }));

        api.MapPut("/employees/{id:guid}/qualifications", async (Guid id, QualificationRequest request,
            WarehouseService service, CancellationToken ct) =>
            await Execute(async () =>
            {
                await service.SetQualificationAsync(id, request.DepartmentId, request.Level, request.Approved, ct);
                return Results.NoContent();
            }));

        api.MapPost("/employees/{id:guid}/productivity", async (Guid id, ProductivityRequest request,
            WarehouseService service, CancellationToken ct) =>
            await Execute(async () =>
            {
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
        api.MapPost("/shifts/schedule", async (ScheduleRequest request, WarehouseService service, CancellationToken ct) =>
            await Execute(async () =>
            {
                await service.ScheduleEmployeeAsync(request.EmployeeId, request.DepartmentId, request.ShiftId, request.WorkDate, ct);
                return Results.NoContent();
            }));
        api.MapPut("/attendance/{id:guid}", async (Guid id, AttendanceRequest request,
            WarehouseService service, CancellationToken ct) =>
            await Execute(async () =>
            {
                await service.UpdateAttendanceAsync(id, request.Status, request.BreakTakenMinutes, ct);
                return Results.NoContent();
            }));

        api.MapGet("/dashboard", async (DateTime? workDate, WarehouseService service, CancellationToken ct) =>
            Results.Ok(await service.GetDepartmentStatusesAsync(workDate, ct)));

        api.MapPost("/workloads", async (WorkloadRequest request, WarehouseService service, CancellationToken ct) =>
            await Execute(async () =>
            {
                await service.SaveDailyWorkloadAsync(request.DepartmentId, request.WorkDate, request.OriginalColli,
                    request.Deadline, request.Priority, request.Notes, ct);
                return Results.Ok();
            }));

        api.MapPost("/workloads/{id:guid}/progress", async (Guid id, ProgressRequest request,
            WarehouseService service, CancellationToken ct) =>
            await Execute(async () =>
            {
                var completed = await service.RecordProgressAsync(id, request.CompletedColli, request.Notes, ct);
                return Results.Ok(new { completedColli = completed });
            }));

        api.MapPost("/workloads/{id:guid}/additional", async (Guid id, AdditionalWorkloadRequest request,
            WarehouseService service, CancellationToken ct) =>
            await Execute(async () =>
            {
                await service.AddAdditionalWorkloadAsync(id, request.AdditionalColli, request.Notes, ct);
                return Results.NoContent();
            }));

        api.MapGet("/transfers/recommendations", async (DateTime? workDate, WarehouseService service, CancellationToken ct) =>
            Results.Ok(await service.GetTransferRecommendationsAsync(workDate, ct)));
        api.MapPost("/transfers/requests", async (TransferRequestBody request, HttpContext context,
            WarehouseService service, CancellationToken ct) =>
            await Execute(async () =>
            {
                Guid.TryParse(context.User.FindFirstValue(ClaimTypes.NameIdentifier), out var requestedBy);
                await service.RequestTransferAsync(request.EmployeeId, request.TargetDepartmentId, request.Reason,
                    requestedBy == Guid.Empty ? null : requestedBy, ct);
                return Results.Ok();
            }));
        api.MapPost("/transfers/{id:guid}/decision", async (Guid id, TransferDecisionRequest request,
            HttpContext context, WarehouseService service, CancellationToken ct) =>
            await Execute(async () =>
            {
                Guid.TryParse(context.User.FindFirstValue(ClaimTypes.NameIdentifier), out var approvedBy);
                await service.DecideTransferAsync(id, request.Approve, request.Reason,
                    approvedBy == Guid.Empty ? null : approvedBy, ct);
                return Results.NoContent();
            }));

        api.MapGet("/reports/daily.csv", async (DateTime? date, WarehouseDbContext db, WarehouseService service, CancellationToken ct) =>
        {
            var reportDate = (date ?? DateTime.Today).Date;
            var workloads = await db.Workloads.Include(x => x.Department)
                .Where(x => x.WorkDate.Date == reportDate)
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
