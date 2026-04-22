using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PulseHr.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddDepartmentScheduleAndJobTitleHierarchy : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "Level",
                table: "job_titles",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<Guid>(
                name: "ReportsToJobTitleId",
                table: "job_titles",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "WorkDays",
                table: "departments",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<TimeOnly>(
                name: "WorkEndTime",
                table: "departments",
                type: "time",
                nullable: true);

            migrationBuilder.AddColumn<TimeOnly>(
                name: "WorkStartTime",
                table: "departments",
                type: "time",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_job_titles_ReportsToJobTitleId",
                table: "job_titles",
                column: "ReportsToJobTitleId");

            migrationBuilder.AddForeignKey(
                name: "FK_job_titles_job_titles_ReportsToJobTitleId",
                table: "job_titles",
                column: "ReportsToJobTitleId",
                principalTable: "job_titles",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_job_titles_job_titles_ReportsToJobTitleId",
                table: "job_titles");

            migrationBuilder.DropIndex(
                name: "IX_job_titles_ReportsToJobTitleId",
                table: "job_titles");

            migrationBuilder.DropColumn(
                name: "Level",
                table: "job_titles");

            migrationBuilder.DropColumn(
                name: "ReportsToJobTitleId",
                table: "job_titles");

            migrationBuilder.DropColumn(
                name: "WorkDays",
                table: "departments");

            migrationBuilder.DropColumn(
                name: "WorkEndTime",
                table: "departments");

            migrationBuilder.DropColumn(
                name: "WorkStartTime",
                table: "departments");
        }
    }
}
