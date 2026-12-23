using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace WarehousePro.Web.Data.Migrations;

/// <inheritdoc />
public partial class _20261223083320_WorkforceAdminAndReports : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateIndex(
            name: "IX_Users_DepartmentId",
            table: "Users",
            column: "DepartmentId");

        migrationBuilder.AddForeignKey(
            name: "FK_Users_Departments_DepartmentId",
            table: "Users",
            column: "DepartmentId",
            principalTable: "Departments",
            principalColumn: "Id");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropForeignKey(
            name: "FK_Users_Departments_DepartmentId",
            table: "Users");

        migrationBuilder.DropIndex(
            name: "IX_Users_DepartmentId",
            table: "Users");
    }
}
