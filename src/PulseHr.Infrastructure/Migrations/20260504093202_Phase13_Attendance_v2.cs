using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PulseHr.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class Phase13_Attendance_v2 : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_attendance_records_EmployeeId_Date",
                table: "attendance_records");

            migrationBuilder.DropColumn(
                name: "IsHalfDay",
                table: "leave_requests");

            migrationBuilder.RenameColumn(
                name: "UsedDays",
                table: "leave_balances",
                newName: "UsedHours");

            migrationBuilder.RenameColumn(
                name: "EntitledDays",
                table: "leave_balances",
                newName: "EntitledHours");

            migrationBuilder.RenameColumn(
                name: "CarryOverDays",
                table: "leave_balances",
                newName: "CarryOverHours");

            // Convert existing day-valued rows to hours (1 day = 8 hours).
            // This is the destructive step — backups before deploy are mandatory.
            migrationBuilder.Sql(@"
                UPDATE leave_balances
                SET EntitledHours = EntitledHours * 8,
                    UsedHours     = UsedHours     * 8,
                    CarryOverHours = CarryOverHours * 8");

            migrationBuilder.AddColumn<int>(
                name: "Kind",
                table: "early_leave_requests",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<Guid>(
                name: "SourceEarlyLeaveRequestId",
                table: "attendance_records",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_attendance_records_EmployeeId_Date",
                table: "attendance_records",
                columns: new[] { "EmployeeId", "Date" });

            migrationBuilder.CreateIndex(
                name: "IX_attendance_records_SourceEarlyLeaveRequestId",
                table: "attendance_records",
                column: "SourceEarlyLeaveRequestId");

            migrationBuilder.AddForeignKey(
                name: "FK_attendance_records_early_leave_requests_SourceEarlyLeaveRequestId",
                table: "attendance_records",
                column: "SourceEarlyLeaveRequestId",
                principalTable: "early_leave_requests",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_attendance_records_early_leave_requests_SourceEarlyLeaveRequestId",
                table: "attendance_records");

            migrationBuilder.DropIndex(
                name: "IX_attendance_records_EmployeeId_Date",
                table: "attendance_records");

            migrationBuilder.DropIndex(
                name: "IX_attendance_records_SourceEarlyLeaveRequestId",
                table: "attendance_records");

            migrationBuilder.DropColumn(
                name: "Kind",
                table: "early_leave_requests");

            migrationBuilder.DropColumn(
                name: "SourceEarlyLeaveRequestId",
                table: "attendance_records");

            // Reverse the hour conversion (lossless if no fractional drift).
            migrationBuilder.Sql(@"
                UPDATE leave_balances
                SET EntitledHours = EntitledHours / 8,
                    UsedHours     = UsedHours     / 8,
                    CarryOverHours = CarryOverHours / 8");

            migrationBuilder.RenameColumn(
                name: "UsedHours",
                table: "leave_balances",
                newName: "UsedDays");

            migrationBuilder.RenameColumn(
                name: "EntitledHours",
                table: "leave_balances",
                newName: "EntitledDays");

            migrationBuilder.RenameColumn(
                name: "CarryOverHours",
                table: "leave_balances",
                newName: "CarryOverDays");

            migrationBuilder.AddColumn<bool>(
                name: "IsHalfDay",
                table: "leave_requests",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.CreateIndex(
                name: "IX_attendance_records_EmployeeId_Date",
                table: "attendance_records",
                columns: new[] { "EmployeeId", "Date" },
                unique: true);
        }
    }
}
