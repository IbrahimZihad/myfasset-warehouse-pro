using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.Identity;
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
    decimal RequiredLaborHours,
    string Status,
    string DeadlineLabel,
    IReadOnlyCollection<string> Warnings,
    decimal ExtraEmployeeHours,
    DateTime? ProjectedCompletionAt,
    int PresentEmployees,
    int ScheduledEmployees,
    int CapacityEmployees);

public sealed record EmployeeEdit(
    string EmployeeNumber,
    string FirstName,
    string LastName,
    string Email,
    string? Phone,
    Guid DefaultDepartmentId);

public sealed record TransferCandidate(
    Guid EmployeeId,
    string EmployeeName,
    Guid SourceDepartmentId,
    string SourceDepartment,
    Guid TargetDepartmentId,
    string TargetDepartment,
    decimal Productivity,
    decimal RemainingShiftHours,
    string Reason);

public class WarehouseService(WarehouseDbContext db, WarehouseUpdateNotifier? notifier = null)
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
            var capacityShifts = qualifiedShifts.Where(x =>
                x.Status is "Present" or "Working" or "OnBreak" ||
                x.Status == "Scheduled" && GetShiftStartTime(x) > now).ToList();

            if (workload == null)
            {
                result.Add(new DepartmentStatus(department, null, 0, department.MinimumStaffing,
                    0, presentShifts.Count, 0, 0, 0, "No workload", "No deadline",
                    Array.Empty<string>(), 0, null, presentShifts.Count, qualifiedShifts.Count,
                    capacityShifts.Count));
                continue;
            }

            var rateRows = await db.EmployeeProductivities
                .Where(x => x.DepartmentId == department.Id && scheduledIds.Contains(x.EmployeeId) &&
                            x.EffectiveFrom <= targetDate.AddDays(1))
                .OrderByDescending(x => x.EffectiveFrom)
                .ToListAsync(ct);
            var rates = rateRows.GroupBy(x => x.EmployeeId)
                .ToDictionary(x => x.Key, x => x.First().AverageColliPerHour);
            var capacities = capacityShifts.Select(x => new EmployeeCapacity(
                    $"{x.Employee?.FirstName} {x.Employee?.LastName}",
                    rates.GetValueOrDefault(x.EmployeeId, 100m),
                    GetRemainingProductiveHours(x, now),
                    (decimal)Math.Max(0, (GetShiftStartTime(x) - now).TotalHours)))
                .Where(x => x.RemainingProductiveHours > 0)
                .ToList();
            var remaining = Math.Max(0, workload.OriginalColli + workload.AdditionalColli - workload.CompletedColli);
            var forecast = WorkloadCalculator.Forecast(
                remaining, capacities, 100m, 7.5m, workload.Deadline, now);

            var total = Math.Max(1, workload.OriginalColli + workload.AdditionalColli);
            var progress = (decimal)Math.Min(100, workload.CompletedColli * 100.0 / total);
            var deadlineLabel = workload.Deadline.ToString("HH:mm");
            var minimumStaffingShortage = remaining == 0 ? 0 : Math.Max(0, department.MinimumStaffing - capacityShifts.Count);
            var requiredEmployees = remaining == 0
                ? 0
                : Math.Max(forecast.RequiredEmployees, department.MinimumStaffing);
            var status = remaining == 0 ? "Complete"
                : !forecast.CanMeetDeadline || forecast.ExtraEmployeeHours > 0 || minimumStaffingShortage > 0 ? "Shortage"
                : "On track";
            var warnings = forecast.Warnings.ToList();
            if (targetDate <= DateTime.Today && qualifiedShifts.Count > presentShifts.Count)
                warnings.Add($"{qualifiedShifts.Count - presentShifts.Count} scheduled employee(s) have not been marked present.");
            if (minimumStaffingShortage > 0)
                warnings.Add($"Department minimum staffing is short by {minimumStaffingShortage} employee(s).");
            if (targetDate > DateTime.Today && capacityShifts.Count > 0)
                warnings.Add("Forecast uses scheduled staffing; actual attendance will replace this assumption on the work date.");

            result.Add(new DepartmentStatus(department, workload, remaining,
                requiredEmployees, presentShifts.Count, presentShifts.Count,
                decimal.Round(progress, 1), forecast.ProjectedCompletionHours,
                decimal.Round(remaining / forecast.AverageProductivity, 1), status, deadlineLabel, warnings, forecast.ExtraEmployeeHours,
                forecast.ProjectedCompletionAt, presentShifts.Count, qualifiedShifts.Count,
                capacityShifts.Count));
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
        Notify();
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
        Notify();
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
        Notify();
    }

    public async Task<Guid> CreateEmployeeAsync(EmployeeEdit input, decimal productivity, CancellationToken ct = default)
    {
        ValidateEmployee(input);
        if (productivity <= 0) throw new InvalidOperationException("Productivity must be greater than zero.");
        if (!await db.Departments.AnyAsync(x => x.Id == input.DefaultDepartmentId && x.IsActive, ct))
            throw new InvalidOperationException("An active default department is required.");
        var employeeNumber = input.EmployeeNumber.Trim();
        var email = input.Email.Trim();
        if (await db.Employees.AnyAsync(x => x.EmployeeNumber == employeeNumber || x.Email == email, ct))
            throw new InvalidOperationException("Employee number and email must be unique.");

        var employee = new Employee
        {
            EmployeeNumber = employeeNumber,
            FirstName = input.FirstName.Trim(),
            LastName = input.LastName.Trim(),
            Email = email,
            Phone = input.Phone?.Trim(),
            DefaultDepartmentId = input.DefaultDepartmentId
        };
        db.Employees.Add(employee);
        db.EmployeeSkills.Add(new EmployeeSkill
        {
            Employee = employee,
            DepartmentId = input.DefaultDepartmentId,
            QualificationLevel = 1,
            IsApproved = true
        });
        db.EmployeeProductivities.Add(new EmployeeProductivity
        {
            Employee = employee,
            DepartmentId = input.DefaultDepartmentId,
            AverageColliPerHour = productivity,
            EffectiveFrom = DateTime.UtcNow
        });
        db.AuditLogs.Add(new AuditLog
        {
            Action = "Employee.Created",
            EntityType = "Employee",
            EntityId = employee.Id.ToString(),
            NewValues = $"{{\"employeeNumber\":\"{employeeNumber}\",\"email\":\"{email}\"}}"
        });
        await db.SaveChangesAsync(ct);
        Notify();
        return employee.Id;
    }

    public async Task SaveDepartmentAsync(Guid? departmentId, string name, string code, string? description,
        int minimumStaffing, bool isActive, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(name) || name.Length > 50)
            throw new InvalidOperationException("Department name is required and must be 50 characters or fewer.");
        if (string.IsNullOrWhiteSpace(code) || code.Length > 20)
            throw new InvalidOperationException("Department code is required and must be 20 characters or fewer.");
        if (minimumStaffing < 0)
            throw new InvalidOperationException("Minimum staffing cannot be negative.");
        if (description?.Length > 500)
            throw new InvalidOperationException("Description must be 500 characters or fewer.");

        var normalizedCode = code.Trim().ToUpperInvariant();
        if (await db.Departments.AnyAsync(x =>
                x.Code == normalizedCode && (!departmentId.HasValue || x.Id != departmentId.Value), ct))
            throw new InvalidOperationException("Department code is already in use.");

        Department department;
        if (departmentId.HasValue)
            department = await db.Departments.FirstOrDefaultAsync(x => x.Id == departmentId.Value, ct)
                ?? throw new InvalidOperationException("Department not found.");
        else
        {
            department = new Department();
            db.Departments.Add(department);
        }

        department.Name = name.Trim();
        department.Code = normalizedCode;
        department.Description = description?.Trim();
        department.MinimumStaffing = minimumStaffing;
        department.IsActive = isActive;
        db.AuditLogs.Add(new AuditLog
        {
            Action = departmentId.HasValue ? "Department.Updated" : "Department.Created",
            EntityType = "Department",
            EntityId = department.Id.ToString(),
            NewValues = $"{{\"name\":\"{department.Name}\",\"code\":\"{department.Code}\",\"minimumStaffing\":{minimumStaffing},\"isActive\":{isActive.ToString().ToLowerInvariant()}}}"
        });
        await db.SaveChangesAsync(ct);
        Notify();
    }

    public async Task<Guid> CreateUserAsync(string name, string email, string password, UserRole role,
        Guid? departmentId, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(name) || name.Length > 100)
            throw new InvalidOperationException("Name is required and must be 100 characters or fewer.");
        if (string.IsNullOrWhiteSpace(email) || email.Length > 200 ||
            !new System.ComponentModel.DataAnnotations.EmailAddressAttribute().IsValid(email))
            throw new InvalidOperationException("A valid email address is required.");
        if (password.Length < 12)
            throw new InvalidOperationException("Passwords must contain at least 12 characters.");
        if (await db.Users.AnyAsync(x => x.Email == email.Trim(), ct))
            throw new InvalidOperationException("Email is already registered.");
        if (role == UserRole.DepartmentManager)
        {
            if (!departmentId.HasValue || !await db.Departments.AnyAsync(x => x.Id == departmentId.Value && x.IsActive, ct))
                throw new InvalidOperationException("Department managers must be assigned to an active department.");
        }
        else departmentId = null;

        var user = new UserAccount
        {
            Name = name.Trim(),
            Email = email.Trim(),
            Role = role,
            DepartmentId = departmentId
        };
        user.PasswordHash = new PasswordHasher<UserAccount>().HashPassword(user, password);
        db.Users.Add(user);
        db.AuditLogs.Add(new AuditLog
        {
            Action = "User.Created",
            EntityType = "User",
            EntityId = user.Id.ToString(),
            NewValues = $"{{\"email\":\"{user.Email}\",\"role\":\"{role}\",\"departmentId\":\"{departmentId}\"}}"
        });
        await db.SaveChangesAsync(ct);
        Notify();
        return user.Id;
    }

    public async Task DeactivateUserAsync(Guid userId, CancellationToken ct = default)
    {
        var user = await db.Users.FirstOrDefaultAsync(x => x.Id == userId, ct)
            ?? throw new InvalidOperationException("User not found.");
        if (user.Role == UserRole.SuperAdmin &&
            await db.Users.CountAsync(x => x.Role == UserRole.SuperAdmin && x.IsActive, ct) <= 1)
            throw new InvalidOperationException("The final active super administrator cannot be deactivated.");
        user.IsActive = false;
        db.AuditLogs.Add(new AuditLog
        {
            Action = "User.Deactivated",
            EntityType = "User",
            EntityId = userId.ToString()
        });
        await db.SaveChangesAsync(ct);
        Notify();
    }

    public async Task UpdateEmployeeAsync(Guid employeeId, EmployeeEdit input, CancellationToken ct = default)
    {
        ValidateEmployee(input);
        var employee = await db.Employees.FirstOrDefaultAsync(x => x.Id == employeeId, ct)
            ?? throw new InvalidOperationException("Employee not found.");
        var number = input.EmployeeNumber.Trim();
        var email = input.Email.Trim();
        if (await db.Employees.AnyAsync(x => x.Id != employeeId && (x.EmployeeNumber == number || x.Email == email), ct))
            throw new InvalidOperationException("Employee number and email must be unique.");
        if (!await db.Departments.AnyAsync(x => x.Id == input.DefaultDepartmentId && x.IsActive, ct))
            throw new InvalidOperationException("An active default department is required.");

        employee.EmployeeNumber = number;
        employee.FirstName = input.FirstName.Trim();
        employee.LastName = input.LastName.Trim();
        employee.Email = email;
        employee.Phone = input.Phone?.Trim();
        employee.DefaultDepartmentId = input.DefaultDepartmentId;
        await EnsureDefaultQualificationAsync(employeeId, input.DefaultDepartmentId, ct);
        db.AuditLogs.Add(new AuditLog
        {
            Action = "Employee.Updated",
            EntityType = "Employee",
            EntityId = employeeId.ToString(),
            NewValues = $"{{\"employeeNumber\":\"{number}\",\"email\":\"{email}\"}}"
        });
        await db.SaveChangesAsync(ct);
        Notify();
    }

    public async Task DeactivateEmployeeAsync(Guid employeeId, CancellationToken ct = default)
    {
        var employee = await db.Employees.FirstOrDefaultAsync(x => x.Id == employeeId, ct)
            ?? throw new InvalidOperationException("Employee not found.");
        if (await db.EmployeeAssignments.AnyAsync(x => x.EmployeeId == employeeId && x.Status != "Ended", ct))
            throw new InvalidOperationException("End the employee's active assignment before deactivation.");
        employee.IsActive = false;
        employee.Status = EmployeeStatus.FinishedShift;
        db.AuditLogs.Add(new AuditLog
        {
            Action = "Employee.Deactivated",
            EntityType = "Employee",
            EntityId = employeeId.ToString()
        });
        await db.SaveChangesAsync(ct);
        Notify();
    }

    public async Task SetQualificationAsync(Guid employeeId, Guid departmentId, int level, bool approved,
        CancellationToken ct = default)
    {
        if (level is < 1 or > 5) throw new InvalidOperationException("Qualification level must be between 1 and 5.");
        var skill = await db.EmployeeSkills.FirstOrDefaultAsync(
            x => x.EmployeeId == employeeId && x.DepartmentId == departmentId, ct);
        if (skill == null)
            db.EmployeeSkills.Add(new EmployeeSkill
            {
                EmployeeId = employeeId,
                DepartmentId = departmentId,
                QualificationLevel = level,
                IsApproved = approved
            });
        else
        {
            skill.QualificationLevel = level;
            skill.IsApproved = approved;
        }
        db.AuditLogs.Add(new AuditLog
        {
            Action = "EmployeeSkill.Saved",
            EntityType = "Employee",
            EntityId = employeeId.ToString(),
            NewValues = $"{{\"departmentId\":\"{departmentId}\",\"level\":{level},\"approved\":{approved.ToString().ToLowerInvariant()}}}"
        });
        await db.SaveChangesAsync(ct);
        Notify();
    }

    public async Task AddProductivityRecordAsync(Guid employeeId, Guid departmentId, decimal colliPerHour,
        string measurementPeriod, CancellationToken ct = default)
    {
        if (colliPerHour <= 0) throw new InvalidOperationException("Productivity must be greater than zero.");
        if (!await db.EmployeeSkills.AnyAsync(x =>
                x.EmployeeId == employeeId && x.DepartmentId == departmentId && x.IsApproved, ct))
            throw new InvalidOperationException("Approve the employee's department qualification first.");
        db.EmployeeProductivities.Add(new EmployeeProductivity
        {
            EmployeeId = employeeId,
            DepartmentId = departmentId,
            AverageColliPerHour = colliPerHour,
            MeasurementPeriod = string.IsNullOrWhiteSpace(measurementPeriod) ? "Manager entered" : measurementPeriod.Trim(),
            EffectiveFrom = DateTime.UtcNow,
            UpdatedAt = DateTime.UtcNow
        });
        db.AuditLogs.Add(new AuditLog
        {
            Action = "EmployeeProductivity.Recorded",
            EntityType = "Employee",
            EntityId = employeeId.ToString(),
            NewValues = $"{{\"departmentId\":\"{departmentId}\",\"colliPerHour\":{colliPerHour}}}"
        });
        await db.SaveChangesAsync(ct);
        Notify();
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
        Notify();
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
        Notify();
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
        Notify();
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
        Notify();
    }

    public async Task<IReadOnlyCollection<TransferRequest>> GetPendingTransfersAsync(
        Guid? departmentScope = null, CancellationToken ct = default)
    {
        var query = db.TransferRequests.Include(x => x.Employee).Include(x => x.SourceDepartment).Include(x => x.TargetDepartment)
            .Where(x => x.Status == TransferStatus.Pending);
        if (departmentScope.HasValue)
            query = query.Where(x => x.SourceDepartmentId == departmentScope.Value || x.TargetDepartmentId == departmentScope.Value);
        return await query.OrderByDescending(x => x.RequestedAt).ToListAsync(ct);
    }

    public async Task<IReadOnlyCollection<TransferCandidate>> GetTransferRecommendationsAsync(
        DateTime? workDate = null, Guid? targetDepartmentScope = null, CancellationToken ct = default)
    {
        var date = workDate?.Date ?? DateTime.Today;
        var status = (await GetDepartmentStatusesAsync(date, ct)).ToDictionary(x => x.Department.Id);
        var departments = await db.Departments.Where(x => x.IsActive).ToDictionaryAsync(x => x.Id, ct);
        var dayShifts = await db.EmployeeShifts.Include(x => x.Employee).Include(x => x.Shift)
            .Where(x => x.WorkDate.Date == date && x.Employee!.IsActive &&
                        (x.Status == "Present" || x.Status == "Working"))
            .ToListAsync(ct);
        var pendingIds = await db.TransferRequests.Where(x => x.Status == TransferStatus.Pending)
            .Select(x => x.EmployeeId).ToListAsync(ct);
        var qualifications = await db.EmployeeSkills.Where(x => x.IsApproved)
            .ToListAsync(ct);
        var productivity = await db.EmployeeProductivities
            .Where(x => x.EffectiveFrom <= date.AddDays(1))
            .OrderByDescending(x => x.EffectiveFrom)
            .ToListAsync(ct);
        var latestRates = productivity.GroupBy(x => new { x.EmployeeId, x.DepartmentId })
            .ToDictionary(x => (x.Key.EmployeeId, x.Key.DepartmentId), x => x.First().AverageColliPerHour);
        var recommendations = new List<TransferCandidate>();
        var selectedEmployees = new HashSet<Guid>(pendingIds);
        var now = DateTime.SpecifyKind(DateTime.Now, DateTimeKind.Unspecified);

        foreach (var target in status.Values.OrderByDescending(x => x.RequiredEmployees - x.CapacityEmployees))
        {
            if (targetDepartmentScope.HasValue && target.Department.Id != targetDepartmentScope.Value)
                continue;
            var needed = target.Workload == null
                ? 0
                : Math.Max(0, target.RequiredEmployees - target.CapacityEmployees);
            while (needed > 0)
            {
                var candidate = dayShifts
                    .Where(x => x.DepartmentId != target.Department.Id && !selectedEmployees.Contains(x.EmployeeId))
                    .Where(x => status.TryGetValue(x.DepartmentId, out var source) &&
                                source.CapacityEmployees - 1 >= Math.Max(source.RequiredEmployees, source.Department.MinimumStaffing))
                    .Where(x => qualifications.Any(q => q.EmployeeId == x.EmployeeId && q.DepartmentId == target.Department.Id))
                    .Select(x => new
                    {
                        Shift = x,
                        Source = status[x.DepartmentId],
                        Productivity = latestRates.GetValueOrDefault((x.EmployeeId, target.Department.Id), 100m),
                        RemainingHours = GetRemainingProductiveHours(x, now)
                    })
                    .Where(x => x.RemainingHours > 0)
                    .OrderByDescending(x => x.Productivity)
                    .ThenBy(x => x.Source.Department.Name)
                    .FirstOrDefault();

                if (candidate == null) break;
                var employee = candidate.Shift.Employee!;
                recommendations.Add(new TransferCandidate(
                    employee.Id,
                    $"{employee.FirstName} {employee.LastName}",
                    candidate.Source.Department.Id,
                    candidate.Source.Department.Name,
                    target.Department.Id,
                    target.Department.Name,
                    candidate.Productivity,
                    decimal.Round(candidate.RemainingHours, 1),
                    $"Qualified for {target.Department.Name}; source department remains above its forecast requirement and minimum staffing."));
                selectedEmployees.Add(employee.Id);
                needed--;
            }
        }

        return recommendations;
    }

    public async Task RequestTransferAsync(Guid employeeId, Guid targetDepartmentId, string reason,
        Guid? requestedBy = null, CancellationToken ct = default)
    {
        var employee = await db.Employees.FirstOrDefaultAsync(x => x.Id == employeeId && x.IsActive, ct)
            ?? throw new InvalidOperationException("Active employee not found.");
        if (employee.DefaultDepartmentId == targetDepartmentId)
            throw new InvalidOperationException("Employee is already in the target department.");
        var qualified = await db.EmployeeSkills.AnyAsync(x =>
            x.EmployeeId == employeeId && x.DepartmentId == targetDepartmentId && x.IsApproved, ct);
        if (!qualified) throw new InvalidOperationException("The employee is not qualified for the target department.");
        if (await db.TransferRequests.AnyAsync(x => x.EmployeeId == employeeId && x.Status == TransferStatus.Pending, ct))
            throw new InvalidOperationException("This employee already has a pending transfer request.");
        var shift = await db.EmployeeShifts.FirstOrDefaultAsync(x =>
            x.EmployeeId == employeeId && x.WorkDate.Date == DateTime.Today, ct);
        var sourceDepartmentId = shift?.DepartmentId ?? employee.DefaultDepartmentId;

        db.TransferRequests.Add(new TransferRequest
        {
            EmployeeId = employeeId,
            SourceDepartmentId = sourceDepartmentId,
            TargetDepartmentId = targetDepartmentId,
            Reason = reason,
            RequestedBy = requestedBy
        });
        db.AuditLogs.Add(new AuditLog
        {
            Action = "Transfer.Requested",
            EntityType = "Employee",
            EntityId = employeeId.ToString(),
            NewValues = $"{{\"targetDepartmentId\":\"{targetDepartmentId}\"}}"
        });
        await db.SaveChangesAsync(ct);
        Notify();
    }

    public async Task DecideTransferAsync(Guid transferId, bool approve, string? reason,
        Guid? approvedBy = null, CancellationToken ct = default)
    {
        await using var transaction = db.Database.IsRelational()
            ? await db.Database.BeginTransactionAsync(ct)
            : null;
        var transfer = await db.TransferRequests.FirstOrDefaultAsync(x => x.Id == transferId, ct)
            ?? throw new InvalidOperationException("Transfer request not found.");
        if (transfer.Status != TransferStatus.Pending)
            throw new InvalidOperationException("This transfer request has already been decided.");
        var employee = await db.Employees.FirstAsync(x => x.Id == transfer.EmployeeId, ct);
        transfer.Status = approve ? TransferStatus.Approved : TransferStatus.Rejected;
        transfer.ApprovedAt = DateTime.UtcNow;
        transfer.RejectionReason = reason;
        if (approve)
        {
            if (!employee.IsActive || employee.Status is EmployeeStatus.Absent or EmployeeStatus.Sick or EmployeeStatus.OnLeave or EmployeeStatus.FinishedShift)
                throw new InvalidOperationException("Unavailable employees cannot be transferred.");
            if (!await db.EmployeeSkills.AnyAsync(x =>
                    x.EmployeeId == employee.Id && x.DepartmentId == transfer.TargetDepartmentId && x.IsApproved, ct))
                throw new InvalidOperationException("Employee qualification is no longer approved.");

            employee.DefaultDepartmentId = transfer.TargetDepartmentId;
            var date = DateTime.Today;
            var currentShift = await db.EmployeeShifts.FirstOrDefaultAsync(x =>
                x.EmployeeId == employee.Id && x.WorkDate.Date == date &&
                (x.Status == "Present" || x.Status == "Working" || x.Status == "OnBreak"), ct);
            if (currentShift != null)
                currentShift.DepartmentId = transfer.TargetDepartmentId;
            var activeAssignments = await db.EmployeeAssignments.Where(x =>
                x.EmployeeId == employee.Id && x.Status != "Ended").ToListAsync(ct);
            foreach (var assignment in activeAssignments)
                assignment.DepartmentId = transfer.TargetDepartmentId;
        }
        transfer.ApprovedBy = approvedBy;
        db.AuditLogs.Add(new AuditLog
        {
            Action = approve ? "Transfer.Approved" : "Transfer.Rejected",
            EntityType = "TransferRequest",
            EntityId = transferId.ToString(),
            NewValues = reason
        });
        await db.SaveChangesAsync(ct);
        if (transaction != null) await transaction.CommitAsync(ct);
        Notify();
    }

    private static decimal GetRemainingProductiveHours(EmployeeShift shift, DateTime now)
    {
        if (shift.Shift == null || shift.Status is not ("Present" or "Working" or "OnBreak" or "Scheduled"))
            return 0;

        var start = GetShiftStartTime(shift);
        var end = GetShiftEndTime(shift);
        if (shift.ActualStartTime.HasValue) start = shift.ActualStartTime.Value;
        if (shift.ActualEndTime.HasValue) end = shift.ActualEndTime.Value;
        var remainingMinutes = Math.Max(0, (end - (now > start ? now : start)).TotalMinutes);
        var remainingBreak = Math.Max(0, shift.Shift.BreakDurationMinutes - shift.BreakTakenMinutes);
        return (decimal)Math.Max(0, remainingMinutes - remainingBreak) / 60m;
    }

    private static DateTime GetShiftStartTime(EmployeeShift shift) =>
        shift.WorkDate.Date + (shift.Shift?.StartTime ?? TimeOnly.MinValue).ToTimeSpan();

    private static DateTime GetShiftEndTime(EmployeeShift shift)
    {
        var start = GetShiftStartTime(shift);
        var end = shift.WorkDate.Date + (shift.Shift?.EndTime ?? TimeOnly.MinValue).ToTimeSpan();
        return shift.Shift != null && shift.Shift.EndTime <= shift.Shift.StartTime
            ? end.AddDays(1)
            : end;
    }

    private static void ValidateEmployee(EmployeeEdit input)
    {
        if (string.IsNullOrWhiteSpace(input.EmployeeNumber) || input.EmployeeNumber.Length > 30)
            throw new InvalidOperationException("Employee number is required and must be 30 characters or fewer.");
        if (string.IsNullOrWhiteSpace(input.FirstName) || input.FirstName.Length > 100)
            throw new InvalidOperationException("First name is required and must be 100 characters or fewer.");
        if (string.IsNullOrWhiteSpace(input.LastName) || input.LastName.Length > 100)
            throw new InvalidOperationException("Last name is required and must be 100 characters or fewer.");
        if (string.IsNullOrWhiteSpace(input.Email) || input.Email.Length > 200 ||
            !new System.ComponentModel.DataAnnotations.EmailAddressAttribute().IsValid(input.Email))
            throw new InvalidOperationException("A valid email address is required.");
        if (input.Phone?.Length > 30)
            throw new InvalidOperationException("Phone number must be 30 characters or fewer.");
    }

    private void Notify() => notifier?.Publish();

    private async Task EnsureDefaultQualificationAsync(Guid employeeId, Guid departmentId, CancellationToken ct)
    {
        var qualification = await db.EmployeeSkills.FirstOrDefaultAsync(
            x => x.EmployeeId == employeeId && x.DepartmentId == departmentId, ct);
        if (qualification == null)
            db.EmployeeSkills.Add(new EmployeeSkill
            {
                EmployeeId = employeeId,
                DepartmentId = departmentId,
                QualificationLevel = 1,
                IsApproved = true
            });
        else
            qualification.QualificationLevel = Math.Max(1, qualification.QualificationLevel);
    }
}
