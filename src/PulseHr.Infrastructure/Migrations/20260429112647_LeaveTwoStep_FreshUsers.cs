using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PulseHr.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class LeaveTwoStep_FreshUsers : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "HrApprovedAt",
                table: "leave_requests",
                type: "datetimeoffset",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "HrApprovedByUserId",
                table: "leave_requests",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "ManagerApprovedAt",
                table: "leave_requests",
                type: "datetimeoffset",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "ManagerId",
                table: "leave_requests",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "RejectedAt",
                table: "leave_requests",
                type: "datetimeoffset",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "RejectedByUserId",
                table: "leave_requests",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_leave_requests_ManagerId",
                table: "leave_requests",
                column: "ManagerId");

            migrationBuilder.CreateIndex(
                name: "IX_leave_requests_Status",
                table: "leave_requests",
                column: "Status");

            migrationBuilder.AddForeignKey(
                name: "FK_leave_requests_employees_ManagerId",
                table: "leave_requests",
                column: "ManagerId",
                principalTable: "employees",
                principalColumn: "Id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_leave_requests_employees_ManagerId",
                table: "leave_requests");

            migrationBuilder.DropIndex(
                name: "IX_leave_requests_ManagerId",
                table: "leave_requests");

            migrationBuilder.DropIndex(
                name: "IX_leave_requests_Status",
                table: "leave_requests");

            migrationBuilder.DropColumn(
                name: "HrApprovedAt",
                table: "leave_requests");

            migrationBuilder.DropColumn(
                name: "HrApprovedByUserId",
                table: "leave_requests");

            migrationBuilder.DropColumn(
                name: "ManagerApprovedAt",
                table: "leave_requests");

            migrationBuilder.DropColumn(
                name: "ManagerId",
                table: "leave_requests");

            migrationBuilder.DropColumn(
                name: "RejectedAt",
                table: "leave_requests");

            migrationBuilder.DropColumn(
                name: "RejectedByUserId",
                table: "leave_requests");
        }
    }
}
