using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace WarehousePro.Web.Data.Migrations;

/// <inheritdoc />
public partial class _20261223082723_InitialCreate : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "AuditLogs",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uuid", nullable: false),
                UserId = table.Column<Guid>(type: "uuid", nullable: true),
                Action = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                EntityType = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                EntityId = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                OldValues = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: true),
                NewValues = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: true),
                CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_AuditLogs", x => x.Id);
            });

        migrationBuilder.CreateTable(
            name: "Departments",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uuid", nullable: false),
                Name = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                Code = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                Description = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                IsActive = table.Column<bool>(type: "boolean", nullable: false),
                MinimumStaffing = table.Column<int>(type: "integer", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Departments", x => x.Id);
            });

        migrationBuilder.CreateTable(
            name: "Shifts",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uuid", nullable: false),
                Name = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                StartTime = table.Column<TimeOnly>(type: "time without time zone", nullable: false),
                EndTime = table.Column<TimeOnly>(type: "time without time zone", nullable: false),
                BreakDurationMinutes = table.Column<int>(type: "integer", nullable: false),
                IsActive = table.Column<bool>(type: "boolean", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Shifts", x => x.Id);
            });

        migrationBuilder.CreateTable(
            name: "Users",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uuid", nullable: false),
                Name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                Email = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                PasswordHash = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                Role = table.Column<int>(type: "integer", nullable: false),
                DepartmentId = table.Column<Guid>(type: "uuid", nullable: true),
                IsActive = table.Column<bool>(type: "boolean", nullable: false),
                CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Users", x => x.Id);
            });

        migrationBuilder.CreateTable(
            name: "Employees",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uuid", nullable: false),
                EmployeeNumber = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                FirstName = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                LastName = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                Email = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                Phone = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: true),
                IsActive = table.Column<bool>(type: "boolean", nullable: false),
                Status = table.Column<int>(type: "integer", nullable: false),
                DefaultDepartmentId = table.Column<Guid>(type: "uuid", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Employees", x => x.Id);
                table.ForeignKey(
                    name: "FK_Employees_Departments_DefaultDepartmentId",
                    column: x => x.DefaultDepartmentId,
                    principalTable: "Departments",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "Workloads",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uuid", nullable: false),
                DepartmentId = table.Column<Guid>(type: "uuid", nullable: false),
                WorkDate = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                OriginalColli = table.Column<int>(type: "integer", nullable: false),
                AdditionalColli = table.Column<int>(type: "integer", nullable: false),
                CompletedColli = table.Column<int>(type: "integer", nullable: false),
                Deadline = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                Priority = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                Status = table.Column<int>(type: "integer", nullable: false),
                Notes = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                Revision = table.Column<int>(type: "integer", nullable: false),
                CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Workloads", x => x.Id);
                table.ForeignKey(
                    name: "FK_Workloads_Departments_DepartmentId",
                    column: x => x.DepartmentId,
                    principalTable: "Departments",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "EmployeeProductivities",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uuid", nullable: false),
                EmployeeId = table.Column<Guid>(type: "uuid", nullable: false),
                DepartmentId = table.Column<Guid>(type: "uuid", nullable: false),
                AverageColliPerHour = table.Column<decimal>(type: "numeric", nullable: false),
                MeasurementPeriod = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                EffectiveFrom = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_EmployeeProductivities", x => x.Id);
                table.ForeignKey(
                    name: "FK_EmployeeProductivities_Departments_DepartmentId",
                    column: x => x.DepartmentId,
                    principalTable: "Departments",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "FK_EmployeeProductivities_Employees_EmployeeId",
                    column: x => x.EmployeeId,
                    principalTable: "Employees",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "EmployeeShifts",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uuid", nullable: false),
                EmployeeId = table.Column<Guid>(type: "uuid", nullable: false),
                ShiftId = table.Column<Guid>(type: "uuid", nullable: false),
                DepartmentId = table.Column<Guid>(type: "uuid", nullable: false),
                WorkDate = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                ActualStartTime = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                ActualEndTime = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                BreakTakenMinutes = table.Column<int>(type: "integer", nullable: false),
                Status = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_EmployeeShifts", x => x.Id);
                table.ForeignKey(
                    name: "FK_EmployeeShifts_Departments_DepartmentId",
                    column: x => x.DepartmentId,
                    principalTable: "Departments",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "FK_EmployeeShifts_Employees_EmployeeId",
                    column: x => x.EmployeeId,
                    principalTable: "Employees",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "FK_EmployeeShifts_Shifts_ShiftId",
                    column: x => x.ShiftId,
                    principalTable: "Shifts",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "EmployeeSkills",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uuid", nullable: false),
                EmployeeId = table.Column<Guid>(type: "uuid", nullable: false),
                DepartmentId = table.Column<Guid>(type: "uuid", nullable: false),
                QualificationLevel = table.Column<int>(type: "integer", nullable: false),
                IsApproved = table.Column<bool>(type: "boolean", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_EmployeeSkills", x => x.Id);
                table.ForeignKey(
                    name: "FK_EmployeeSkills_Departments_DepartmentId",
                    column: x => x.DepartmentId,
                    principalTable: "Departments",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "FK_EmployeeSkills_Employees_EmployeeId",
                    column: x => x.EmployeeId,
                    principalTable: "Employees",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "TransferRequests",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uuid", nullable: false),
                EmployeeId = table.Column<Guid>(type: "uuid", nullable: false),
                SourceDepartmentId = table.Column<Guid>(type: "uuid", nullable: false),
                TargetDepartmentId = table.Column<Guid>(type: "uuid", nullable: false),
                RequestedBy = table.Column<Guid>(type: "uuid", nullable: true),
                ApprovedBy = table.Column<Guid>(type: "uuid", nullable: true),
                Status = table.Column<int>(type: "integer", nullable: false),
                Reason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                RejectionReason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                RequestedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                ApprovedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_TransferRequests", x => x.Id);
                table.ForeignKey(
                    name: "FK_TransferRequests_Departments_SourceDepartmentId",
                    column: x => x.SourceDepartmentId,
                    principalTable: "Departments",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "FK_TransferRequests_Departments_TargetDepartmentId",
                    column: x => x.TargetDepartmentId,
                    principalTable: "Departments",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "FK_TransferRequests_Employees_EmployeeId",
                    column: x => x.EmployeeId,
                    principalTable: "Employees",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "EmployeeAssignments",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uuid", nullable: false),
                EmployeeId = table.Column<Guid>(type: "uuid", nullable: false),
                DepartmentId = table.Column<Guid>(type: "uuid", nullable: false),
                WorkloadId = table.Column<Guid>(type: "uuid", nullable: false),
                AssignedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                PlannedEndAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                ActualStartAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                ActualEndAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                Status = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_EmployeeAssignments", x => x.Id);
                table.ForeignKey(
                    name: "FK_EmployeeAssignments_Departments_DepartmentId",
                    column: x => x.DepartmentId,
                    principalTable: "Departments",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "FK_EmployeeAssignments_Employees_EmployeeId",
                    column: x => x.EmployeeId,
                    principalTable: "Employees",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "FK_EmployeeAssignments_Workloads_WorkloadId",
                    column: x => x.WorkloadId,
                    principalTable: "Workloads",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "WorkProgresses",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uuid", nullable: false),
                WorkloadId = table.Column<Guid>(type: "uuid", nullable: false),
                CompletedColli = table.Column<int>(type: "integer", nullable: false),
                RecordedBy = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                RecordedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                Notes = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_WorkProgresses", x => x.Id);
                table.ForeignKey(
                    name: "FK_WorkProgresses_Workloads_WorkloadId",
                    column: x => x.WorkloadId,
                    principalTable: "Workloads",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "IX_AuditLogs_EntityType_EntityId",
            table: "AuditLogs",
            columns: new[] { "EntityType", "EntityId" });

        migrationBuilder.CreateIndex(
            name: "IX_Departments_Code",
            table: "Departments",
            column: "Code",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_EmployeeAssignments_DepartmentId",
            table: "EmployeeAssignments",
            column: "DepartmentId");

        migrationBuilder.CreateIndex(
            name: "IX_EmployeeAssignments_EmployeeId_WorkloadId_Status",
            table: "EmployeeAssignments",
            columns: new[] { "EmployeeId", "WorkloadId", "Status" });

        migrationBuilder.CreateIndex(
            name: "IX_EmployeeAssignments_WorkloadId",
            table: "EmployeeAssignments",
            column: "WorkloadId");

        migrationBuilder.CreateIndex(
            name: "IX_EmployeeProductivities_DepartmentId",
            table: "EmployeeProductivities",
            column: "DepartmentId");

        migrationBuilder.CreateIndex(
            name: "IX_EmployeeProductivities_EmployeeId",
            table: "EmployeeProductivities",
            column: "EmployeeId");

        migrationBuilder.CreateIndex(
            name: "IX_Employees_DefaultDepartmentId",
            table: "Employees",
            column: "DefaultDepartmentId");

        migrationBuilder.CreateIndex(
            name: "IX_Employees_EmployeeNumber",
            table: "Employees",
            column: "EmployeeNumber",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_EmployeeShifts_DepartmentId",
            table: "EmployeeShifts",
            column: "DepartmentId");

        migrationBuilder.CreateIndex(
            name: "IX_EmployeeShifts_EmployeeId_WorkDate",
            table: "EmployeeShifts",
            columns: new[] { "EmployeeId", "WorkDate" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_EmployeeShifts_ShiftId",
            table: "EmployeeShifts",
            column: "ShiftId");

        migrationBuilder.CreateIndex(
            name: "IX_EmployeeSkills_DepartmentId",
            table: "EmployeeSkills",
            column: "DepartmentId");

        migrationBuilder.CreateIndex(
            name: "IX_EmployeeSkills_EmployeeId_DepartmentId",
            table: "EmployeeSkills",
            columns: new[] { "EmployeeId", "DepartmentId" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_TransferRequests_EmployeeId",
            table: "TransferRequests",
            column: "EmployeeId");

        migrationBuilder.CreateIndex(
            name: "IX_TransferRequests_SourceDepartmentId",
            table: "TransferRequests",
            column: "SourceDepartmentId");

        migrationBuilder.CreateIndex(
            name: "IX_TransferRequests_Status_RequestedAt",
            table: "TransferRequests",
            columns: new[] { "Status", "RequestedAt" });

        migrationBuilder.CreateIndex(
            name: "IX_TransferRequests_TargetDepartmentId",
            table: "TransferRequests",
            column: "TargetDepartmentId");

        migrationBuilder.CreateIndex(
            name: "IX_Users_Email",
            table: "Users",
            column: "Email",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_Workloads_DepartmentId",
            table: "Workloads",
            column: "DepartmentId");

        migrationBuilder.CreateIndex(
            name: "IX_Workloads_WorkDate_DepartmentId",
            table: "Workloads",
            columns: new[] { "WorkDate", "DepartmentId" });

        migrationBuilder.CreateIndex(
            name: "IX_WorkProgresses_WorkloadId",
            table: "WorkProgresses",
            column: "WorkloadId");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "AuditLogs");

        migrationBuilder.DropTable(
            name: "EmployeeAssignments");

        migrationBuilder.DropTable(
            name: "EmployeeProductivities");

        migrationBuilder.DropTable(
            name: "EmployeeShifts");

        migrationBuilder.DropTable(
            name: "EmployeeSkills");

        migrationBuilder.DropTable(
            name: "TransferRequests");

        migrationBuilder.DropTable(
            name: "Users");

        migrationBuilder.DropTable(
            name: "WorkProgresses");

        migrationBuilder.DropTable(
            name: "Shifts");

        migrationBuilder.DropTable(
            name: "Employees");

        migrationBuilder.DropTable(
            name: "Workloads");

        migrationBuilder.DropTable(
            name: "Departments");
    }
}
