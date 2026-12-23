using Microsoft.EntityFrameworkCore;
using WarehousePro.Web.Data;
using WarehousePro.Web.Models;
using WarehousePro.Web.Services;

namespace WarehousePro.Tests;

public class WarehouseServiceTests
{
    [Fact]
    public async Task ScheduleAndAttendanceUpdatesPersistForManagerForecasting()
    {
        await using var db = CreateContext();
        var department = new Department { Name = "Frys", Code = "FRYS" };
        var employee = new Employee
        {
            EmployeeNumber = "EMP-1",
            FirstName = "Ada",
            LastName = "Lind",
            Email = "ada@example.test",
            DefaultDepartment = department
        };
        var shift = new Shift
        {
            Name = "Day",
            StartTime = new TimeOnly(6, 0),
            EndTime = new TimeOnly(14, 0),
            BreakDurationMinutes = 30
        };
        db.AddRange(department, employee, shift);
        db.EmployeeSkills.Add(new EmployeeSkill { Employee = employee, Department = department, IsApproved = true });
        await db.SaveChangesAsync();

        var service = new WarehouseService(db);
        await service.ScheduleEmployeeAsync(employee.Id, department.Id, shift.Id, DateTime.Today);
        var scheduled = await db.EmployeeShifts.SingleAsync();
        await service.UpdateAttendanceAsync(scheduled.Id, EmployeeStatus.Available, 30);

        Assert.Equal("Present", scheduled.Status);
        Assert.Equal(30, scheduled.BreakTakenMinutes);
        Assert.NotNull(scheduled.ActualStartTime);
        Assert.Equal(EmployeeStatus.Working, employee.Status);

        await service.UpdateAttendanceAsync(scheduled.Id, EmployeeStatus.FinishedShift, 30);

        Assert.Equal("Finished", scheduled.Status);
        Assert.NotNull(scheduled.ActualEndTime);
        Assert.Equal(EmployeeStatus.FinishedShift, employee.Status);
    }

    [Fact]
    public async Task ProgressIsAddedToExistingCompletedWorkWithoutExceedingTotal()
    {
        await using var db = CreateContext();
        var department = new Department { Name = "Torr", Code = "TORR" };
        var workload = new Workload
        {
            Department = department,
            OriginalColli = 1000,
            AdditionalColli = 300,
            CompletedColli = 800,
            Deadline = DateTime.Now.AddHours(4)
        };
        db.Add(workload);
        await db.SaveChangesAsync();

        var service = new WarehouseService(db);
        var totalCompleted = await service.RecordProgressAsync(workload.Id, 200, "Live update");

        Assert.Equal(1000, totalCompleted);
        Assert.Equal(1000, workload.CompletedColli);
        Assert.Equal(200, await db.WorkProgresses.SumAsync(x => x.CompletedColli));
    }

    [Fact]
    public async Task SchedulingRejectsEmployeeWithoutDepartmentQualification()
    {
        await using var db = CreateContext();
        var department = new Department { Name = "Kyl", Code = "KYL" };
        var employee = new Employee
        {
            EmployeeNumber = "EMP-2",
            FirstName = "Bo",
            LastName = "Sund",
            Email = "bo@example.test",
            DefaultDepartment = department
        };
        var otherDepartment = new Department { Name = "Frys", Code = "FRYS" };
        var shift = new Shift { Name = "Day", StartTime = new TimeOnly(6, 0), EndTime = new TimeOnly(14, 0) };
        db.AddRange(department, otherDepartment, employee, shift);
        db.EmployeeSkills.Add(new EmployeeSkill { Employee = employee, Department = otherDepartment, IsApproved = true });
        await db.SaveChangesAsync();

        var service = new WarehouseService(db);
        var error = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            service.ScheduleEmployeeAsync(employee.Id, department.Id, shift.Id, DateTime.Today));

        Assert.Contains("not qualified", error.Message);
        Assert.Empty(await db.EmployeeShifts.ToListAsync());
    }

    [Fact]
    public async Task ApprovedTransferUpdatesEmployeeAndCurrentShiftDepartment()
    {
        await using var db = CreateContext();
        var source = new Department { Name = "Source", Code = "SRC" };
        var target = new Department { Name = "Target", Code = "TGT" };
        var employee = new Employee
        {
            EmployeeNumber = "EMP-3",
            FirstName = "Cy",
            LastName = "Sund",
            Email = "cy@example.test",
            DefaultDepartment = source,
            Status = EmployeeStatus.Working
        };
        var shift = new Shift
        {
            Name = "Day",
            StartTime = new TimeOnly(6, 0),
            EndTime = new TimeOnly(14, 0)
        };
        db.AddRange(source, target, employee, shift);
        db.EmployeeSkills.Add(new EmployeeSkill { Employee = employee, Department = target, IsApproved = true });
        db.EmployeeShifts.Add(new EmployeeShift
        {
            Employee = employee,
            Department = source,
            Shift = shift,
            WorkDate = DateTime.Today,
            Status = "Working"
        });
        await db.SaveChangesAsync();

        var service = new WarehouseService(db);
        await service.RequestTransferAsync(employee.Id, target.Id, "Cover workload");
        var transfer = await db.TransferRequests.SingleAsync();
        await service.DecideTransferAsync(transfer.Id, true, null);

        Assert.Equal(TransferStatus.Approved, transfer.Status);
        Assert.Equal(target.Id, employee.DefaultDepartmentId);
        Assert.Equal(target.Id, (await db.EmployeeShifts.SingleAsync()).DepartmentId);
    }

    [Fact]
    public async Task DepartmentForecastIncludesRequiredEmployeeCountAndLaborHours()
    {
        await using var db = CreateContext();
        var workDate = DateTime.Today.AddDays(1);
        var department = new Department { Name = "Forecast", Code = "FCST", MinimumStaffing = 1 };
        var employee = new Employee
        {
            EmployeeNumber = "EMP-4",
            FirstName = "Dee",
            LastName = "Sund",
            Email = "dee@example.test",
            DefaultDepartment = department
        };
        var shift = new Shift
        {
            Name = "Day",
            StartTime = new TimeOnly(6, 0),
            EndTime = new TimeOnly(14, 0),
            BreakDurationMinutes = 30
        };
        db.AddRange(department, employee, shift);
        db.EmployeeSkills.Add(new EmployeeSkill { Employee = employee, Department = department, IsApproved = true });
        db.EmployeeProductivities.Add(new EmployeeProductivity
        {
            Employee = employee,
            Department = department,
            AverageColliPerHour = 100
        });
        db.EmployeeShifts.Add(new EmployeeShift
        {
            Employee = employee,
            Department = department,
            Shift = shift,
            WorkDate = workDate,
            Status = "Scheduled"
        });
        db.Workloads.Add(new Workload
        {
            Department = department,
            WorkDate = workDate,
            OriginalColli = 500,
            Deadline = workDate.AddHours(18)
        });
        await db.SaveChangesAsync();

        var forecast = Assert.Single(await new WarehouseService(db).GetDepartmentStatusesAsync(workDate));

        Assert.Equal(5m, forecast.RequiredLaborHours);
        Assert.Equal(1, forecast.RequiredEmployees);
        Assert.Equal(1, forecast.CapacityEmployees);
    }

    private static WarehouseDbContext CreateContext()
    {
        var options = new DbContextOptionsBuilder<WarehouseDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        return new WarehouseDbContext(options);
    }
}
