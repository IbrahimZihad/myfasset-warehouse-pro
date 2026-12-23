using Microsoft.EntityFrameworkCore;
using WarehousePro.Web.Data;
using WarehousePro.Web.Domain;
using WarehousePro.Web.Models;

namespace WarehousePro.Web.Services;

public sealed record DepartmentStatus(
    Department Department,
    Workload? Workload,
    int RemainingColli,
    int RequiredEmployees,
    int AssignedEmployees,
    int AvailableEmployees,
    decimal Progress,
    decimal CompletionHours,
    string Status,
    string DeadlineLabel,
    IReadOnlyCollection<string> Warnings);

public class WarehouseService(WarehouseDbContext db)
{
    public async Task<IReadOnlyCollection<DepartmentStatus>> GetDepartmentStatusesAsync(CancellationToken ct = default)
    {
        var departments = await db.Departments.Where(x => x.IsActive).OrderBy(x => x.Name).ToListAsync(ct);
        var result = new List<DepartmentStatus>();

        foreach (var department in departments)
        {
            var workload = await db.Workloads
                .Where(x => x.DepartmentId == department.Id)
                .OrderByDescending(x => x.WorkDate)
                .FirstOrDefaultAsync(ct);
            var assignments = workload == null
                ? new List<EmployeeAssignment>()
                : await db.EmployeeAssignments
                    .Include(x => x.Employee)
                    .Where(x => x.WorkloadId == workload.Id && x.Status != "Ended")
                    .ToListAsync(ct);
            var qualified = await db.EmployeeSkills
                .Include(x => x.Employee)
                .Include(x => x.Department)
                .Where(x => x.DepartmentId == department.Id && x.IsApproved && x.Employee!.IsActive)
                .Select(x => x.Employee!)
                .ToListAsync(ct);
            var available = qualified.Count(x =>
                x.Status is EmployeeStatus.Available or EmployeeStatus.Working);

            if (workload == null)
            {
                result.Add(new DepartmentStatus(department, null, 0, department.MinimumStaffing,
                    0, available, 0, 0, "No workload", "No deadline", Array.Empty<string>()));
                continue;
            }

            var productivities = await db.EmployeeProductivities
                .Where(x => x.DepartmentId == department.Id &&
                            assignments.Select(a => a.EmployeeId).Contains(x.EmployeeId))
                .Select(x => x.AverageColliPerHour)
                .ToListAsync(ct);

            var remainingHours = GetRemainingProductiveHours();
            var calculation = WorkloadCalculator.Calculate(
                workload.OriginalColli,
                workload.AdditionalColli,
                workload.CompletedColli,
                productivities,
                remainingHours,
                assignments.Count,
                workload.Deadline,
                DateTime.UtcNow);

            var total = Math.Max(1, workload.OriginalColli + workload.AdditionalColli);
            var progress = (decimal)Math.Min(100, workload.CompletedColli * 100.0 / total);
            var deadlineLabel = workload.Deadline.ToLocalTime().ToString("HH:mm");

            result.Add(new DepartmentStatus(department, workload, calculation.RemainingColli,
                calculation.RequiredEmployees, assignments.Count, available,
                decimal.Round(progress, 1), calculation.ExpectedCompletionHours,
                calculation.Status, deadlineLabel, calculation.Warnings));
        }

        return result;
    }

    public async Task<int> RecordProgressAsync(Guid workloadId, int completedColli, string? notes, CancellationToken ct = default)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var workload = await db.Workloads.FirstOrDefaultAsync(x => x.Id == workloadId, ct)
            ?? throw new InvalidOperationException("Workload not found.");

        var total = workload.OriginalColli + workload.AdditionalColli;
        var newCompleted = workload.CompletedColli + completedColli;
        if (completedColli <= 0)
            throw new InvalidOperationException("Progress must be greater than zero.");
        if (newCompleted > total)
            throw new InvalidOperationException("Completed colli cannot exceed the workload total.");

        workload.CompletedColli = newCompleted;
        workload.Status = newCompleted >= total ? WorkloadStatus.Completed : WorkloadStatus.InProgress;
        workload.UpdatedAt = DateTime.UtcNow;
        db.WorkProgresses.Add(new WorkProgress
        {
            WorkloadId = workloadId,
            CompletedColli = completedColli,
            RecordedBy = "Manager",
            Notes = notes
        });
        db.AuditLogs.Add(new AuditLog
        {
            Action = "WorkProgress.Recorded",
            EntityType = "Workload",
            EntityId = workloadId.ToString(),
            NewValues = $"{{\"completedColliDelta\":{completedColli},\"totalCompleted\":{newCompleted}}}"
        });
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return newCompleted;
    }

    public async Task AddOrUpdateWorkloadAsync(Workload workload, CancellationToken ct = default)
    {
        if (workload.OriginalColli < 0 || workload.CompletedColli < 0)
            throw new InvalidOperationException("Colli values cannot be negative.");
        if (workload.CompletedColli > workload.OriginalColli + workload.AdditionalColli)
            throw new InvalidOperationException("Completed colli cannot exceed the workload total.");

        var existing = await db.Workloads.FirstOrDefaultAsync(x => x.Id == workload.Id, ct);
        if (existing == null)
        {
            workload.CreatedAt = DateTime.UtcNow;
            workload.UpdatedAt = DateTime.UtcNow;
            db.Workloads.Add(workload);
        }
        else
        {
            existing.OriginalColli = workload.OriginalColli;
            existing.AdditionalColli = workload.AdditionalColli;
            existing.CompletedColli = workload.CompletedColli;
            existing.Deadline = workload.Deadline;
            existing.Priority = workload.Priority;
            existing.Notes = workload.Notes;
            existing.Status = workload.CompletedColli >= workload.OriginalColli + workload.AdditionalColli
                ? WorkloadStatus.Completed : WorkloadStatus.Planned;
            existing.UpdatedAt = DateTime.UtcNow;
        }

        db.AuditLogs.Add(new AuditLog
        {
            Action = "Workload.Saved",
            EntityType = "Workload",
            EntityId = workload.Id.ToString(),
            NewValues = $"{{\"departmentId\":\"{workload.DepartmentId}\",\"original\":{workload.OriginalColli},\"additional\":{workload.AdditionalColli}}}"
        });
        await db.SaveChangesAsync(ct);
    }

    public async Task<IReadOnlyCollection<TransferRequest>> GetPendingTransfersAsync(CancellationToken ct = default) =>
        await db.TransferRequests.Include(x => x.Employee).Include(x => x.SourceDepartment).Include(x => x.TargetDepartment)
            .Where(x => x.Status == TransferStatus.Pending).OrderByDescending(x => x.RequestedAt).ToListAsync(ct);

    public async Task RequestTransferAsync(Guid employeeId, Guid targetDepartmentId, string reason, CancellationToken ct = default)
    {
        var employee = await db.Employees.Include(x => x.DefaultDepartment).FirstAsync(x => x.Id == employeeId, ct);
        var qualified = await db.EmployeeSkills.AnyAsync(x =>
            x.EmployeeId == employeeId && x.DepartmentId == targetDepartmentId && x.IsApproved, ct);
        if (!qualified) throw new InvalidOperationException("The employee is not qualified for the target department.");

        db.TransferRequests.Add(new TransferRequest
        {
            EmployeeId = employeeId,
            SourceDepartmentId = employee.DefaultDepartmentId,
            TargetDepartmentId = targetDepartmentId,
            Reason = reason
        });
        db.AuditLogs.Add(new AuditLog
        {
            Action = "Transfer.Requested",
            EntityType = "Employee",
            EntityId = employeeId.ToString(),
            NewValues = $"{{\"targetDepartmentId\":\"{targetDepartmentId}\"}}"
        });
        await db.SaveChangesAsync(ct);
    }

    public async Task DecideTransferAsync(Guid transferId, bool approve, string? reason, CancellationToken ct = default)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var transfer = await db.TransferRequests.FirstOrDefaultAsync(x => x.Id == transferId, ct)
            ?? throw new InvalidOperationException("Transfer request not found.");
        var employee = await db.Employees.FirstAsync(x => x.Id == transfer.EmployeeId, ct);
        transfer.Status = approve ? TransferStatus.Approved : TransferStatus.Rejected;
        transfer.ApprovedAt = DateTime.UtcNow;
        transfer.RejectionReason = reason;
        if (approve)
        {
            employee.DefaultDepartmentId = transfer.TargetDepartmentId;
            employee.Status = EmployeeStatus.Available;
        }
        db.AuditLogs.Add(new AuditLog
        {
            Action = approve ? "Transfer.Approved" : "Transfer.Rejected",
            EntityType = "TransferRequest",
            EntityId = transferId.ToString(),
            NewValues = reason
        });
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
    }

    private static decimal GetRemainingProductiveHours() => 7.5m;
}
