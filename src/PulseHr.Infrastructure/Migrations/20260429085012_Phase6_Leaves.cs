using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PulseHr.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class Phase6_Leaves : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "IsHalfDay",
                table: "leave_requests",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<decimal>(
                name: "CarryOverDays",
                table: "leave_balances",
                type: "decimal(9,4)",
                precision: 9,
                scale: 4,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.CreateTable(
                name: "leave_delegations",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    FromManagerEmployeeId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ToManagerEmployeeId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    StartDate = table.Column<DateOnly>(type: "date", nullable: false),
                    EndDate = table.Column<DateOnly>(type: "date", nullable: false),
                    Reason = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_leave_delegations", x => x.Id);
                    table.ForeignKey(
                        name: "FK_leave_delegations_employees_FromManagerEmployeeId",
                        column: x => x.FromManagerEmployeeId,
                        principalTable: "employees",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_leave_delegations_employees_ToManagerEmployeeId",
                        column: x => x.ToManagerEmployeeId,
                        principalTable: "employees",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateIndex(
                name: "IX_leave_delegations_FromManagerEmployeeId_StartDate_EndDate",
                table: "leave_delegations",
                columns: new[] { "FromManagerEmployeeId", "StartDate", "EndDate" });

            migrationBuilder.CreateIndex(
                name: "IX_leave_delegations_ToManagerEmployeeId",
                table: "leave_delegations",
                column: "ToManagerEmployeeId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "leave_delegations");

            migrationBuilder.DropColumn(
                name: "IsHalfDay",
                table: "leave_requests");

            migrationBuilder.DropColumn(
                name: "CarryOverDays",
                table: "leave_balances");
        }
    }
}
