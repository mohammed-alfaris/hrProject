using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PulseHr.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class Phase8_Payroll : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateOnly>(
                name: "PaidOn",
                table: "payroll_runs",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "PaymentNotes",
                table: "payroll_runs",
                type: "nvarchar(max)",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "PaymentStatus",
                table: "payroll_runs",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "PayFrequency",
                table: "departments",
                type: "int",
                nullable: false,
                defaultValue: 0);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "PaidOn",
                table: "payroll_runs");

            migrationBuilder.DropColumn(
                name: "PaymentNotes",
                table: "payroll_runs");

            migrationBuilder.DropColumn(
                name: "PaymentStatus",
                table: "payroll_runs");

            migrationBuilder.DropColumn(
                name: "PayFrequency",
                table: "departments");
        }
    }
}
