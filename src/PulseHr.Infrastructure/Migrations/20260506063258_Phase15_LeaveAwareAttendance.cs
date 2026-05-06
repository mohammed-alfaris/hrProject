using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PulseHr.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class Phase15_LeaveAwareAttendance : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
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
                name: "CheckOutLateMinutes",
                table: "attendance_records");

            migrationBuilder.DropColumn(
                name: "LateMinutes",
                table: "attendance_records");

            migrationBuilder.DropColumn(
                name: "SourceEarlyLeaveRequestId",
                table: "attendance_records");

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "ActualInAt",
                table: "early_leave_requests",
                type: "datetimeoffset",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "ActualInInRange",
                table: "early_leave_requests",
                type: "bit",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "ActualInLat",
                table: "early_leave_requests",
                type: "decimal(9,6)",
                precision: 9,
                scale: 6,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "ActualInLng",
                table: "early_leave_requests",
                type: "decimal(9,6)",
                precision: 9,
                scale: 6,
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "ActualOutAt",
                table: "early_leave_requests",
                type: "datetimeoffset",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "ActualOutInRange",
                table: "early_leave_requests",
                type: "bit",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "ActualOutLat",
                table: "early_leave_requests",
                type: "decimal(9,6)",
                precision: 9,
                scale: 6,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "ActualOutLng",
                table: "early_leave_requests",
                type: "decimal(9,6)",
                precision: 9,
                scale: 6,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "IsCheckOutWithinGeo",
                table: "attendance_records",
                type: "bit",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_early_leave_requests_Date_Status",
                table: "early_leave_requests",
                columns: new[] { "Date", "Status" });

            migrationBuilder.CreateIndex(
                name: "IX_attendance_records_EmployeeId_Date",
                table: "attendance_records",
                columns: new[] { "EmployeeId", "Date" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_early_leave_requests_Date_Status",
                table: "early_leave_requests");

            migrationBuilder.DropIndex(
                name: "IX_attendance_records_EmployeeId_Date",
                table: "attendance_records");

            migrationBuilder.DropColumn(
                name: "ActualInAt",
                table: "early_leave_requests");

            migrationBuilder.DropColumn(
                name: "ActualInInRange",
                table: "early_leave_requests");

            migrationBuilder.DropColumn(
                name: "ActualInLat",
                table: "early_leave_requests");

            migrationBuilder.DropColumn(
                name: "ActualInLng",
                table: "early_leave_requests");

            migrationBuilder.DropColumn(
                name: "ActualOutAt",
                table: "early_leave_requests");

            migrationBuilder.DropColumn(
                name: "ActualOutInRange",
                table: "early_leave_requests");

            migrationBuilder.DropColumn(
                name: "ActualOutLat",
                table: "early_leave_requests");

            migrationBuilder.DropColumn(
                name: "ActualOutLng",
                table: "early_leave_requests");

            migrationBuilder.DropColumn(
                name: "IsCheckOutWithinGeo",
                table: "attendance_records");

            migrationBuilder.AddColumn<int>(
                name: "CheckOutLateMinutes",
                table: "attendance_records",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "LateMinutes",
                table: "attendance_records",
                type: "int",
                nullable: true);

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
    }
}
