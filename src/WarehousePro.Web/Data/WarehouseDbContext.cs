using Microsoft.EntityFrameworkCore;
using WarehousePro.Web.Models;

namespace WarehousePro.Web.Data;

public class WarehouseDbContext(DbContextOptions<WarehouseDbContext> options) : DbContext(options)
{
    public DbSet<UserAccount> Users => Set<UserAccount>();
    public DbSet<Department> Departments => Set<Department>();
    public DbSet<Employee> Employees => Set<Employee>();
    public DbSet<EmployeeSkill> EmployeeSkills => Set<EmployeeSkill>();
    public DbSet<EmployeeProductivity> EmployeeProductivities => Set<EmployeeProductivity>();
    public DbSet<Shift> Shifts => Set<Shift>();
    public DbSet<EmployeeShift> EmployeeShifts => Set<EmployeeShift>();
    public DbSet<Workload> Workloads => Set<Workload>();
    public DbSet<EmployeeAssignment> EmployeeAssignments => Set<EmployeeAssignment>();
    public DbSet<WorkProgress> WorkProgresses => Set<WorkProgress>();
    public DbSet<TransferRequest> TransferRequests => Set<TransferRequest>();
    public DbSet<AuditLog> AuditLogs => Set<AuditLog>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<UserAccount>().HasIndex(x => x.Email).IsUnique();
        modelBuilder.Entity<Department>().HasIndex(x => x.Code).IsUnique();
        modelBuilder.Entity<Employee>().HasIndex(x => x.EmployeeNumber).IsUnique();
        modelBuilder.Entity<EmployeeSkill>().HasIndex(x => new { x.EmployeeId, x.DepartmentId }).IsUnique();
        modelBuilder.Entity<EmployeeAssignment>().HasIndex(x => new { x.EmployeeId, x.WorkloadId, x.Status });
        modelBuilder.Entity<Workload>().HasIndex(x => new { x.WorkDate, x.DepartmentId });
        modelBuilder.Entity<AuditLog>().HasIndex(x => new { x.EntityType, x.EntityId });
        modelBuilder.Entity<TransferRequest>().HasIndex(x => new { x.Status, x.RequestedAt });

        modelBuilder.Entity<Workload>().Property(x => x.Revision).IsConcurrencyToken();
        modelBuilder.Entity<EmployeeShift>().HasIndex(x => new { x.EmployeeId, x.WorkDate }).IsUnique();
        modelBuilder.Entity<Workload>().Property(x => x.WorkDate).HasColumnType("timestamp without time zone");
        modelBuilder.Entity<Workload>().Property(x => x.Deadline).HasColumnType("timestamp without time zone");
        modelBuilder.Entity<EmployeeShift>().Property(x => x.WorkDate).HasColumnType("timestamp without time zone");
        modelBuilder.Entity<EmployeeShift>().Property(x => x.ActualStartTime).HasColumnType("timestamp without time zone");
        modelBuilder.Entity<EmployeeShift>().Property(x => x.ActualEndTime).HasColumnType("timestamp without time zone");

        modelBuilder.Entity<Department>().Property(x => x.Name).IsRequired();
        modelBuilder.Entity<Employee>().Property(x => x.EmployeeNumber).IsRequired();
    }
}
