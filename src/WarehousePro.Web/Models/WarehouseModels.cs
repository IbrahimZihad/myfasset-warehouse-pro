using System.ComponentModel.DataAnnotations;

namespace WarehousePro.Web.Models;

public enum EmployeeStatus { Available, Working, OnBreak, Absent, Sick, OnLeave, FinishedShift }
public enum WorkloadStatus { Planned, InProgress, Completed, OnHold }
public enum TransferStatus { Pending, Approved, Rejected }
public enum UserRole { SuperAdmin, WarehouseManager, DepartmentManager, Employee }

public class UserAccount
{
    public Guid Id { get; set; } = Guid.NewGuid();
    [MaxLength(100)] public string Name { get; set; } = "";
    [MaxLength(200)] public string Email { get; set; } = "";
    [MaxLength(256)] public string PasswordHash { get; set; } = "";
    public UserRole Role { get; set; }
    public Guid? DepartmentId { get; set; }
    public Department? Department { get; set; }
    public bool IsActive { get; set; } = true;
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

public class Department
{
    public Guid Id { get; set; } = Guid.NewGuid();
    [MaxLength(50)] public string Name { get; set; } = "";
    [MaxLength(20)] public string Code { get; set; } = "";
    [MaxLength(500)] public string? Description { get; set; }
    public bool IsActive { get; set; } = true;
    public int MinimumStaffing { get; set; } = 1;
}

public class Employee
{
    public Guid Id { get; set; } = Guid.NewGuid();
    [MaxLength(30)] public string EmployeeNumber { get; set; } = "";
    [MaxLength(100)] public string FirstName { get; set; } = "";
    [MaxLength(100)] public string LastName { get; set; } = "";
    [MaxLength(200)] public string Email { get; set; } = "";
    [MaxLength(30)] public string? Phone { get; set; }
    public bool IsActive { get; set; } = true;
    public EmployeeStatus Status { get; set; } = EmployeeStatus.Available;
    public Guid DefaultDepartmentId { get; set; }
    public Department? DefaultDepartment { get; set; }
    public ICollection<EmployeeSkill> Skills { get; set; } = new List<EmployeeSkill>();
    public ICollection<EmployeeProductivity> Productivities { get; set; } = new List<EmployeeProductivity>();
}

public class EmployeeSkill
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid EmployeeId { get; set; }
    public Employee? Employee { get; set; }
    public Guid DepartmentId { get; set; }
    public Department? Department { get; set; }
    public int QualificationLevel { get; set; } = 1;
    public bool IsApproved { get; set; } = true;
}

public class EmployeeProductivity
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid EmployeeId { get; set; }
    public Employee? Employee { get; set; }
    public Guid DepartmentId { get; set; }
    public Department? Department { get; set; }
    public decimal AverageColliPerHour { get; set; } = 100;
    [MaxLength(30)] public string MeasurementPeriod { get; set; } = "Rolling";
    public DateTime EffectiveFrom { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
}

public class Shift
{
    public Guid Id { get; set; } = Guid.NewGuid();
    [MaxLength(50)] public string Name { get; set; } = "";
    public TimeOnly StartTime { get; set; }
    public TimeOnly EndTime { get; set; }
    public int BreakDurationMinutes { get; set; } = 30;
    public bool IsActive { get; set; } = true;
}

public class EmployeeShift
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid EmployeeId { get; set; }
    public Employee? Employee { get; set; }
    public Guid ShiftId { get; set; }
    public Shift? Shift { get; set; }
    public Guid DepartmentId { get; set; }
    public Department? Department { get; set; }
    public DateTime WorkDate { get; set; }
    public DateTime? ActualStartTime { get; set; }
    public DateTime? ActualEndTime { get; set; }
    public int BreakTakenMinutes { get; set; }
    [MaxLength(30)] public string Status { get; set; } = "Scheduled";
}

public class Workload
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid DepartmentId { get; set; }
    public Department? Department { get; set; }
    public DateTime WorkDate { get; set; } = DateTime.UtcNow.Date;
    public int OriginalColli { get; set; }
    public int AdditionalColli { get; set; }
    public int CompletedColli { get; set; }
    public DateTime Deadline { get; set; }
    [MaxLength(20)] public string Priority { get; set; } = "Normal";
    public WorkloadStatus Status { get; set; } = WorkloadStatus.Planned;
    [MaxLength(500)] public string? Notes { get; set; }
    public int Revision { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
}

public class EmployeeAssignment
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid EmployeeId { get; set; }
    public Employee? Employee { get; set; }
    public Guid DepartmentId { get; set; }
    public Department? Department { get; set; }
    public Guid WorkloadId { get; set; }
    public Workload? Workload { get; set; }
    public DateTime AssignedAt { get; set; } = DateTime.UtcNow;
    public DateTime? PlannedEndAt { get; set; }
    public DateTime? ActualStartAt { get; set; }
    public DateTime? ActualEndAt { get; set; }
    [MaxLength(30)] public string Status { get; set; } = "Assigned";
}

public class WorkProgress
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid WorkloadId { get; set; }
    public Workload? Workload { get; set; }
    public int CompletedColli { get; set; }
    [MaxLength(200)] public string? RecordedBy { get; set; }
    public DateTime RecordedAt { get; set; } = DateTime.UtcNow;
    [MaxLength(500)] public string? Notes { get; set; }
}

public class TransferRequest
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid EmployeeId { get; set; }
    public Employee? Employee { get; set; }
    public Guid SourceDepartmentId { get; set; }
    public Department? SourceDepartment { get; set; }
    public Guid TargetDepartmentId { get; set; }
    public Department? TargetDepartment { get; set; }
    public Guid? RequestedBy { get; set; }
    public Guid? ApprovedBy { get; set; }
    public TransferStatus Status { get; set; } = TransferStatus.Pending;
    [MaxLength(500)] public string? Reason { get; set; }
    [MaxLength(500)] public string? RejectionReason { get; set; }
    public DateTime RequestedAt { get; set; } = DateTime.UtcNow;
    public DateTime? ApprovedAt { get; set; }
}

public class AuditLog
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid? UserId { get; set; }
    [MaxLength(100)] public string Action { get; set; } = "";
    [MaxLength(100)] public string EntityType { get; set; } = "";
    [MaxLength(100)] public string EntityId { get; set; } = "";
    [MaxLength(4000)] public string? OldValues { get; set; }
    [MaxLength(4000)] public string? NewValues { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}
