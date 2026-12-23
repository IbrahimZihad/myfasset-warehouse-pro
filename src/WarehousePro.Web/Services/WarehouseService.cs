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
    IReadOnlyCollection<string> Warnings,
    decimal ExtraEmployeeHours,
    DateTime? ProjectedCompletionAt,
    int PresentEmployees,
    int ScheduledEmployees);

public class WarehouseService(WarehouseDbContext db)
{
    public async Task<IReadOnlyCollection<DepartmentStatus>> GetDepartmentStatusesAsync(DateTime? workDate = null, CancellationToken ct = default)
    {
        var departments = await db.Departments.Where(x => x.IsActive).OrderBy(x => x.Name).ToListAsync(ct);
        var result = new List<DepartmentStatus>();
        var targetDate = workDate?.Date ?? DateTime.Today;
        var now = DateTime.SpecifyKind(DateTime.Now, DateTimeKind.Unspecified);

        foreach (var department in departments)
        {
            var workload = await db.Workloads
                .Where(x => x.DepartmentId == department.Id && x.WorkDate.Date == targetDate)
                .OrderByDescending(x => x.WorkDate)
                .FirstOrDefaultAsync(ct);
            var scheduled = await db.EmployeeShifts
                .Include(x => x.Employee)
                .Include(x => x.Shift)
                .Where(x => x.DepartmentId == department.Id && x.WorkDate.Date == targetDate && x.Employee!.IsActive)
                .ToListAsync(ct);
            var scheduledIds = scheduled.Select(x => x.EmployeeId).ToArray();
            var skills = await db.EmployeeSkills
                .Where(x => scheduledIds.Contains(x.EmployeeId) && x.DepartmentId == department.Id && x.IsApproved)
                .Select(x => x.EmployeeId)
                .ToListAsync(ct);
            var qualifiedShifts = scheduled.Where(x => skills.Contains(x.EmployeeId)).ToList();
            var presentShifts = qualifiedShifts.Where(x =>
                x.Status is "Present" or "Working" or "OnBreak").ToList();

            if (workload == null)
            {
                result.Add(new DepartmentStatus(department, null, 0, department.MinimumStaffing,
                    0, presentShifts.Count, 0, 0, "No workload", "No deadline",
                    Array.Empty<string>(), 0, null, presentShifts.Count, qualifiedShifts.Count));
                continue;
            }

            var rates = await db.EmployeeProductivities
                .Where(x => x.DepartmentId == department.Id && scheduledIds.Contains(x.EmployeeId))
                .ToDictionaryAsync(x => x.EmployeeId, x => x.AverageColliPerHour, ct);
            var capacities = presentShifts.Select(x => new EmployeeCapacity(
                    $"{x.Employee?.FirstName} {x.Employee?.LastName}",
                    rates.GetValueOrDefault(x.EmployeeId, 100m),
                    GetRemainingProductiveHours(x, now)))
                .Where(x => x.RemainingProductiveHours > 0)
                .ToList();
            var remaining = Math.Max(0, workload.OriginalColli + workload.AdditionalColli - workload.CompletedColli);
            var forecast = WorkloadCalculator.Forecast(
                remaining, capacities, 100m, 7.5m, workload.Deadline, now);

            var total = Math.Max(1, workload.OriginalColli + workload.AdditionalColli);
            var progress = (decimal)Math.Min(100, workload.CompletedColli * 100.0 / total);
            var deadlineLabel = workload.Deadline.ToString("HH:mm");
            var status = remaining == 0 ? "Complete"
                : !forecast.CanMeetDeadline || forecast.ExtraEmployeeHours > 0 ? "Shortage"
                : "On track";
            var warnings = forecast.Warnings.ToList();
            if (qualifiedShifts.Count > presentShifts.Count)
                warnings.Add($"{qualifiedShifts.Count - presentShifts.Count} scheduled employee(s) have not been marked present.");

            result.Add(new DepartmentStatus(department, workload, remaining,
                forecast.RequiredEmployees, presentShifts.Count, presentShifts.Count,
                decimal.Round(progress, 1), forecast.ProjectedCompletionHours,
                status, deadlineLabel, warnings, forecast.ExtraEmployeeHours,
                forecast.ProjectedCompletionAt, presentShifts.Count, qualifiedShifts.Count));
        }

        return result;
    }

    public async Task<int> RecordProgressAsync(Guid workloadId, int completedColli, string? notes, CancellationToken ct = default)
    {
        await using var transaction = db.Database.IsRelational()
            ? await db.Database.BeginTransactionAsync(ct)
            : null;
        var workload = await db.Workloads.FirstOrDefaultAsync(x => x.Id == workloadId, ct)
            ?? throw new InvalidOperationException("Workload not found.");

        var total = workload.OriginalColli + workload.AdditionalColli;
        var newCompleted = workload.CompletedColli + completedColli;
        if (completedColli <= 0)
            throw new InvalidOperationException("Progress must be greater than zero.");
        if (newCompleted > total)
            throw new InvalidOperationException("Completed colli cannot exceed the workload total.");

        workload.CompletedColli = newCompleted;
        workload.Revision++;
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
        try
        {
            await db.SaveChangesAsync(ct);
            if (transaction != null) await transaction.CommitAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            throw new InvalidOperationException("Another manager updated this workload. Refresh the page and submit progress again.");
        }
        return newCompleted;
    }

    public async Task SaveDailyWorkloadAsync(Guid departmentId, DateTime workDate, int originalColli,
        DateTime deadline, string priority, string? notes, CancellationToken ct = default)
    {
        if (originalColli < 0) throw new InvalidOperationException("Workload cannot be negative.");
        if (deadline <= DateTime.Now) throw new InvalidOperationException("The deadline must be in the future.");
        var date = workDate.Date;
        var workload = await db.Workloads.FirstOrDefaultAsync(
            x => x.DepartmentId == departmentId && x.WorkDate.Date == date, ct);
        if (workload == null)
        {
            workload = new Workload
            {
                DepartmentId = departmentId,
                WorkDate = date,
                OriginalColli = originalColli,
                Deadline = deadline,
                Priority = priority,
                Notes = notes,
                Status = WorkloadStatus.Planned
            };
            db.Workloads.Add(workload);
        }
        else
        {
            var newTotal = originalColli + workload.AdditionalColli;
            if (workload.CompletedColli > newTotal)
                throw new InvalidOperationException("The new workload total cannot be below the amount already completed.");
            workload.OriginalColli = originalColli;
            workload.Deadline = deadline;
            workload.Priority = priority;
            workload.Notes = notes;
            workload.UpdatedAt = DateTime.UtcNow;
            workload.Revision++;
        }
        db.AuditLogs.Add(new AuditLog
        {
            Action = "Workload.DailyPlanSaved",
            EntityType = "Department",
            EntityId = departmentId.ToString(),
            NewValues = $"{{\"date\":\"{date:yyyy-MM-dd}\",\"originalColli\":{originalColli},\"deadline\":\"{deadline:O}\"}}"
        });
        await db.SaveChangesAsync(ct);
    }

    public async Task AddAdditionalWorkloadAsync(Guid workloadId, int additionalColli, string? notes, CancellationToken ct = default)
    {
        if (additionalColli <= 0) throw new InvalidOperationException("Additional workload must be greater than zero.");
        var workload = await db.Workloads.FirstOrDefaultAsync(x => x.Id == workloadId, ct)
            ?? throw new InvalidOperationException("Workload not found.");
        workload.AdditionalColli += additionalColli;
        workload.Notes = string.IsNullOrWhiteSpace(notes) ? workload.Notes : notes;
        workload.UpdatedAt = DateTime.UtcNow;
        workload.Revision++;
        db.AuditLogs.Add(new AuditLog
        {
            Action = "Workload.AdditionalColliAdded",
            EntityType = "Workload",
            EntityId = workloadId.ToString(),
            NewValues = $"{{\"additionalColli\":{additionalColli}}}"
        });
        await db.SaveChangesAsync(ct);
    }

    public async Task ScheduleEmployeeAsync(Guid employeeId, Guid departmentId, Guid shiftId, DateTime workDate,
        CancellationToken ct = default)
    {
        var employee = await db.Employees.FirstOrDefaultAsync(x => x.Id == employeeId && x.IsActive, ct)
            ?? throw new InvalidOperationException("Active employee not found.");
        var qualified = await db.EmployeeSkills.AnyAsync(x =>
            x.EmployeeId == employeeId && x.DepartmentId == departmentId && x.IsApproved, ct);
        if (!qualified) throw new InvalidOperationException("Employee is not qualified for this department.");
        if (!await db.Shifts.AnyAsync(x => x.Id == shiftId && x.IsActive, ct))
            throw new InvalidOperationException("Active shift not found.");

        var date = workDate.Date;
        var existing = await db.EmployeeShifts.FirstOrDefaultAsync(
            x => x.EmployeeId == employeeId && x.WorkDate.Date == date, ct);
        if (existing == null)
        {
            db.EmployeeShifts.Add(new EmployeeShift
            {
                EmployeeId = employeeId,
                DepartmentId = departmentId,
                ShiftId = shiftId,
                WorkDate = date,
                Status = "Scheduled"
            });
        }
        else
        {
            existing.DepartmentId = departmentId;
            existing.ShiftId = shiftId;
            existing.Status = "Scheduled";
            existing.ActualStartTime = null;
            existing.ActualEndTime = null;
            existing.BreakTakenMinutes = 0;
        }
        employee.Status = EmployeeStatus.Available;
        db.AuditLogs.Add(new AuditLog
        {
            Action = "EmployeeShift.Scheduled",
            EntityType = "Employee",
            EntityId = employeeId.ToString(),
            NewValues = $"{{\"departmentId\":\"{departmentId}\",\"shiftId\":\"{shiftId}\",\"workDate\":\"{date:yyyy-MM-dd}\"}}"
        });
        await db.SaveChangesAsync(ct);
    }

    public async Task<Guid> CreateShiftAsync(string name, TimeOnly startTime, TimeOnly endTime, int breakDurationMinutes,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(name)) throw new InvalidOperationException("Shift name is required.");
        if (startTime == endTime) throw new InvalidOperationException("Shift start and end times cannot be the same.");
        var durationMinutes = (endTime - startTime).TotalMinutes;
        if (durationMinutes <= 0) durationMinutes += TimeSpan.FromDays(1).TotalMinutes;
        if (breakDurationMinutes < 0 || breakDurationMinutes >= durationMinutes)
            throw new InvalidOperationException("Break duration must be shorter than the shift.");

        var shift = new Shift
        {
            Name = name.Trim(),
            StartTime = startTime,
            EndTime = endTime,
            BreakDurationMinutes = breakDurationMinutes
        };
        db.Shifts.Add(shift);
        db.AuditLogs.Add(new AuditLog
        {
            Action = "Shift.Created",
            EntityType = "Shift",
            EntityId = name.Trim(),
            NewValues = $"{{\"start\":\"{startTime:HH:mm}\",\"end\":\"{endTime:HH:mm}\",\"breakMinutes\":{breakDurationMinutes}}}"
        });
        await db.SaveChangesAsync(ct);
        return shift.Id;
    }

    public async Task UpdateAttendanceAsync(Guid employeeShiftId, EmployeeStatus status, int breakTakenMinutes,
        CancellationToken ct = default)
    {
        var employeeShift = await db.EmployeeShifts.Include(x => x.Employee)
            .FirstOrDefaultAsync(x => x.Id == employeeShiftId, ct)
            ?? throw new InvalidOperationException("Employee shift not found.");
        if (breakTakenMinutes < 0) throw new InvalidOperationException("Break duration cannot be negative.");

        var now = DateTime.Now;
        employeeShift.Status = status switch
        {
            EmployeeStatus.Available or EmployeeStatus.Working => "Present",
            EmployeeStatus.OnBreak => "OnBreak",
            EmployeeStatus.Absent => "Absent",
            EmployeeStatus.Sick => "Sick",
            EmployeeStatus.OnLeave => "OnLeave",
            EmployeeStatus.FinishedShift => "Finished",
            _ => throw new InvalidOperationException("Unsupported attendance status.")
        };
        employeeShift.BreakTakenMinutes = breakTakenMinutes;
        if (employeeShift.Status == "Present" && employeeShift.ActualStartTime == null)
            employeeShift.ActualStartTime = now;
        if (employeeShift.Status == "Present")
            employeeShift.ActualEndTime = null;
        if (employeeShift.Status is "Absent" or "Sick" or "OnLeave" or "Finished")
            employeeShift.ActualEndTime = now;
        employeeShift.Employee!.Status = status == EmployeeStatus.Available
            ? EmployeeStatus.Working
            : status;
        db.AuditLogs.Add(new AuditLog
        {
            Action = "Attendance.Updated",
            EntityType = "EmployeeShift",
            EntityId = employeeShiftId.ToString(),
            NewValues = $"{{\"status\":\"{employeeShift.Status}\",\"breakTakenMinutes\":{breakTakenMinutes}}}"
        });
        await db.SaveChangesAsync(ct);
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
            existing.Revision++;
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

    private static decimal GetRemainingProductiveHours(EmployeeShift shift, DateTime now)
    {
        if (shift.Shift == null || shift.Status is not ("Present" or "Working" or "OnBreak"))
            return 0;

        var start = shift.WorkDate.Date + shift.Shift.StartTime.ToTimeSpan();
        var end = shift.WorkDate.Date + shift.Shift.EndTime.ToTimeSpan();
        if (shift.Shift.EndTime <= shift.Shift.StartTime) end = end.AddDays(1);
        if (shift.ActualStartTime.HasValue) start = shift.ActualStartTime.Value;
        if (shift.ActualEndTime.HasValue) end = shift.ActualEndTime.Value;
        var remainingMinutes = Math.Max(0, (end - (now > start ? now : start)).TotalMinutes);
        var remainingBreak = Math.Max(0, shift.Shift.BreakDurationMinutes - shift.BreakTakenMinutes);
        return (decimal)Math.Max(0, remainingMinutes - remainingBreak) / 60m;
    }
}
