DO $EFHistory$
BEGIN
    IF pg_catalog.to_regclass('"__EFMigrationsHistory"') IS NULL THEN
        BEGIN
            CREATE TABLE IF NOT EXISTS "__EFMigrationsHistory" (
    "MigrationId" character varying(150) NOT NULL,
    "ProductVersion" character varying(32) NOT NULL,
    CONSTRAINT "PK___EFMigrationsHistory" PRIMARY KEY ("MigrationId")
);
        EXCEPTION WHEN duplicate_schema OR duplicate_table OR duplicate_object OR unique_violation THEN
            NULL;
        END;
        PERFORM 1 FROM pg_catalog.pg_class LIMIT 1;
    END IF;
END $EFHistory$;

START TRANSACTION;
CREATE TABLE "AuditLogs" (
    "Id" uuid NOT NULL,
    "UserId" uuid,
    "Action" character varying(100) NOT NULL,
    "EntityType" character varying(100) NOT NULL,
    "EntityId" character varying(100) NOT NULL,
    "OldValues" character varying(4000),
    "NewValues" character varying(4000),
    "CreatedAt" timestamp with time zone NOT NULL,
    CONSTRAINT "PK_AuditLogs" PRIMARY KEY ("Id")
);

CREATE TABLE "Departments" (
    "Id" uuid NOT NULL,
    "Name" character varying(50) NOT NULL,
    "Code" character varying(20) NOT NULL,
    "Description" character varying(500),
    "IsActive" boolean NOT NULL,
    "MinimumStaffing" integer NOT NULL,
    CONSTRAINT "PK_Departments" PRIMARY KEY ("Id")
);

CREATE TABLE "Shifts" (
    "Id" uuid NOT NULL,
    "Name" character varying(50) NOT NULL,
    "StartTime" time without time zone NOT NULL,
    "EndTime" time without time zone NOT NULL,
    "BreakDurationMinutes" integer NOT NULL,
    "IsActive" boolean NOT NULL,
    CONSTRAINT "PK_Shifts" PRIMARY KEY ("Id")
);

CREATE TABLE "Users" (
    "Id" uuid NOT NULL,
    "Name" character varying(100) NOT NULL,
    "Email" character varying(200) NOT NULL,
    "PasswordHash" character varying(256) NOT NULL,
    "Role" integer NOT NULL,
    "DepartmentId" uuid,
    "IsActive" boolean NOT NULL,
    "CreatedAt" timestamp with time zone NOT NULL,
    CONSTRAINT "PK_Users" PRIMARY KEY ("Id")
);

CREATE TABLE "Employees" (
    "Id" uuid NOT NULL,
    "EmployeeNumber" character varying(30) NOT NULL,
    "FirstName" character varying(100) NOT NULL,
    "LastName" character varying(100) NOT NULL,
    "Email" character varying(200) NOT NULL,
    "Phone" character varying(30),
    "IsActive" boolean NOT NULL,
    "Status" integer NOT NULL,
    "DefaultDepartmentId" uuid NOT NULL,
    CONSTRAINT "PK_Employees" PRIMARY KEY ("Id"),
    CONSTRAINT "FK_Employees_Departments_DefaultDepartmentId" FOREIGN KEY ("DefaultDepartmentId") REFERENCES "Departments" ("Id") ON DELETE CASCADE
);

CREATE TABLE "Workloads" (
    "Id" uuid NOT NULL,
    "DepartmentId" uuid NOT NULL,
    "WorkDate" timestamp without time zone NOT NULL,
    "OriginalColli" integer NOT NULL,
    "AdditionalColli" integer NOT NULL,
    "CompletedColli" integer NOT NULL,
    "Deadline" timestamp without time zone NOT NULL,
    "Priority" character varying(20) NOT NULL,
    "Status" integer NOT NULL,
    "Notes" character varying(500),
    "Revision" integer NOT NULL,
    "CreatedAt" timestamp with time zone NOT NULL,
    "UpdatedAt" timestamp with time zone NOT NULL,
    CONSTRAINT "PK_Workloads" PRIMARY KEY ("Id"),
    CONSTRAINT "FK_Workloads_Departments_DepartmentId" FOREIGN KEY ("DepartmentId") REFERENCES "Departments" ("Id") ON DELETE CASCADE
);

CREATE TABLE "EmployeeProductivities" (
    "Id" uuid NOT NULL,
    "EmployeeId" uuid NOT NULL,
    "DepartmentId" uuid NOT NULL,
    "AverageColliPerHour" numeric NOT NULL,
    "MeasurementPeriod" character varying(30) NOT NULL,
    "EffectiveFrom" timestamp with time zone NOT NULL,
    "UpdatedAt" timestamp with time zone NOT NULL,
    CONSTRAINT "PK_EmployeeProductivities" PRIMARY KEY ("Id"),
    CONSTRAINT "FK_EmployeeProductivities_Departments_DepartmentId" FOREIGN KEY ("DepartmentId") REFERENCES "Departments" ("Id") ON DELETE CASCADE,
    CONSTRAINT "FK_EmployeeProductivities_Employees_EmployeeId" FOREIGN KEY ("EmployeeId") REFERENCES "Employees" ("Id") ON DELETE CASCADE
);

CREATE TABLE "EmployeeShifts" (
    "Id" uuid NOT NULL,
    "EmployeeId" uuid NOT NULL,
    "ShiftId" uuid NOT NULL,
    "DepartmentId" uuid NOT NULL,
    "WorkDate" timestamp without time zone NOT NULL,
    "ActualStartTime" timestamp without time zone,
    "ActualEndTime" timestamp without time zone,
    "BreakTakenMinutes" integer NOT NULL,
    "Status" character varying(30) NOT NULL,
    CONSTRAINT "PK_EmployeeShifts" PRIMARY KEY ("Id"),
    CONSTRAINT "FK_EmployeeShifts_Departments_DepartmentId" FOREIGN KEY ("DepartmentId") REFERENCES "Departments" ("Id") ON DELETE CASCADE,
    CONSTRAINT "FK_EmployeeShifts_Employees_EmployeeId" FOREIGN KEY ("EmployeeId") REFERENCES "Employees" ("Id") ON DELETE CASCADE,
    CONSTRAINT "FK_EmployeeShifts_Shifts_ShiftId" FOREIGN KEY ("ShiftId") REFERENCES "Shifts" ("Id") ON DELETE CASCADE
);

CREATE TABLE "EmployeeSkills" (
    "Id" uuid NOT NULL,
    "EmployeeId" uuid NOT NULL,
    "DepartmentId" uuid NOT NULL,
    "QualificationLevel" integer NOT NULL,
    "IsApproved" boolean NOT NULL,
    CONSTRAINT "PK_EmployeeSkills" PRIMARY KEY ("Id"),
    CONSTRAINT "FK_EmployeeSkills_Departments_DepartmentId" FOREIGN KEY ("DepartmentId") REFERENCES "Departments" ("Id") ON DELETE CASCADE,
    CONSTRAINT "FK_EmployeeSkills_Employees_EmployeeId" FOREIGN KEY ("EmployeeId") REFERENCES "Employees" ("Id") ON DELETE CASCADE
);

CREATE TABLE "TransferRequests" (
    "Id" uuid NOT NULL,
    "EmployeeId" uuid NOT NULL,
    "SourceDepartmentId" uuid NOT NULL,
    "TargetDepartmentId" uuid NOT NULL,
    "RequestedBy" uuid,
    "ApprovedBy" uuid,
    "Status" integer NOT NULL,
    "Reason" character varying(500),
    "RejectionReason" character varying(500),
    "RequestedAt" timestamp with time zone NOT NULL,
    "ApprovedAt" timestamp with time zone,
    CONSTRAINT "PK_TransferRequests" PRIMARY KEY ("Id"),
    CONSTRAINT "FK_TransferRequests_Departments_SourceDepartmentId" FOREIGN KEY ("SourceDepartmentId") REFERENCES "Departments" ("Id") ON DELETE CASCADE,
    CONSTRAINT "FK_TransferRequests_Departments_TargetDepartmentId" FOREIGN KEY ("TargetDepartmentId") REFERENCES "Departments" ("Id") ON DELETE CASCADE,
    CONSTRAINT "FK_TransferRequests_Employees_EmployeeId" FOREIGN KEY ("EmployeeId") REFERENCES "Employees" ("Id") ON DELETE CASCADE
);

CREATE TABLE "EmployeeAssignments" (
    "Id" uuid NOT NULL,
    "EmployeeId" uuid NOT NULL,
    "DepartmentId" uuid NOT NULL,
    "WorkloadId" uuid NOT NULL,
    "AssignedAt" timestamp with time zone NOT NULL,
    "PlannedEndAt" timestamp with time zone,
    "ActualStartAt" timestamp with time zone,
    "ActualEndAt" timestamp with time zone,
    "Status" character varying(30) NOT NULL,
    CONSTRAINT "PK_EmployeeAssignments" PRIMARY KEY ("Id"),
    CONSTRAINT "FK_EmployeeAssignments_Departments_DepartmentId" FOREIGN KEY ("DepartmentId") REFERENCES "Departments" ("Id") ON DELETE CASCADE,
    CONSTRAINT "FK_EmployeeAssignments_Employees_EmployeeId" FOREIGN KEY ("EmployeeId") REFERENCES "Employees" ("Id") ON DELETE CASCADE,
    CONSTRAINT "FK_EmployeeAssignments_Workloads_WorkloadId" FOREIGN KEY ("WorkloadId") REFERENCES "Workloads" ("Id") ON DELETE CASCADE
);

CREATE TABLE "WorkProgresses" (
    "Id" uuid NOT NULL,
    "WorkloadId" uuid NOT NULL,
    "CompletedColli" integer NOT NULL,
    "RecordedBy" character varying(200),
    "RecordedAt" timestamp with time zone NOT NULL,
    "Notes" character varying(500),
    CONSTRAINT "PK_WorkProgresses" PRIMARY KEY ("Id"),
    CONSTRAINT "FK_WorkProgresses_Workloads_WorkloadId" FOREIGN KEY ("WorkloadId") REFERENCES "Workloads" ("Id") ON DELETE CASCADE
);

CREATE INDEX "IX_AuditLogs_EntityType_EntityId" ON "AuditLogs" ("EntityType", "EntityId");

CREATE UNIQUE INDEX "IX_Departments_Code" ON "Departments" ("Code");

CREATE INDEX "IX_EmployeeAssignments_DepartmentId" ON "EmployeeAssignments" ("DepartmentId");

CREATE INDEX "IX_EmployeeAssignments_EmployeeId_WorkloadId_Status" ON "EmployeeAssignments" ("EmployeeId", "WorkloadId", "Status");

CREATE INDEX "IX_EmployeeAssignments_WorkloadId" ON "EmployeeAssignments" ("WorkloadId");

CREATE INDEX "IX_EmployeeProductivities_DepartmentId" ON "EmployeeProductivities" ("DepartmentId");

CREATE INDEX "IX_EmployeeProductivities_EmployeeId" ON "EmployeeProductivities" ("EmployeeId");

CREATE INDEX "IX_Employees_DefaultDepartmentId" ON "Employees" ("DefaultDepartmentId");

CREATE UNIQUE INDEX "IX_Employees_EmployeeNumber" ON "Employees" ("EmployeeNumber");

CREATE INDEX "IX_EmployeeShifts_DepartmentId" ON "EmployeeShifts" ("DepartmentId");

CREATE UNIQUE INDEX "IX_EmployeeShifts_EmployeeId_WorkDate" ON "EmployeeShifts" ("EmployeeId", "WorkDate");

CREATE INDEX "IX_EmployeeShifts_ShiftId" ON "EmployeeShifts" ("ShiftId");

CREATE INDEX "IX_EmployeeSkills_DepartmentId" ON "EmployeeSkills" ("DepartmentId");

CREATE UNIQUE INDEX "IX_EmployeeSkills_EmployeeId_DepartmentId" ON "EmployeeSkills" ("EmployeeId", "DepartmentId");

CREATE INDEX "IX_TransferRequests_EmployeeId" ON "TransferRequests" ("EmployeeId");

CREATE INDEX "IX_TransferRequests_SourceDepartmentId" ON "TransferRequests" ("SourceDepartmentId");

CREATE INDEX "IX_TransferRequests_Status_RequestedAt" ON "TransferRequests" ("Status", "RequestedAt");

CREATE INDEX "IX_TransferRequests_TargetDepartmentId" ON "TransferRequests" ("TargetDepartmentId");

CREATE UNIQUE INDEX "IX_Users_Email" ON "Users" ("Email");

CREATE INDEX "IX_Workloads_DepartmentId" ON "Workloads" ("DepartmentId");

CREATE INDEX "IX_Workloads_WorkDate_DepartmentId" ON "Workloads" ("WorkDate", "DepartmentId");

CREATE INDEX "IX_WorkProgresses_WorkloadId" ON "WorkProgresses" ("WorkloadId");

INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion")
VALUES ('20261223082723_InitialCreate', '11.0.1');

COMMIT;

START TRANSACTION;
CREATE INDEX "IX_Users_DepartmentId" ON "Users" ("DepartmentId");

ALTER TABLE "Users" ADD CONSTRAINT "FK_Users_Departments_DepartmentId" FOREIGN KEY ("DepartmentId") REFERENCES "Departments" ("Id");

INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion")
VALUES ('20261223083320_WorkforceAdminAndReports', '11.0.1');

COMMIT;

