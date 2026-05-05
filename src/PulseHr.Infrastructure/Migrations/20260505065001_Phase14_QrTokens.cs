using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PulseHr.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class Phase14_QrTokens : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "qr_attendance_tokens",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Token = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false),
                    IssuedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    ExpiresAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    BoundUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    UsedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    UsedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    BranchId = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_qr_attendance_tokens", x => x.Id);
                    table.ForeignKey(
                        name: "FK_qr_attendance_tokens_branches_BranchId",
                        column: x => x.BranchId,
                        principalTable: "branches",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_qr_attendance_tokens_BranchId_ExpiresAt",
                table: "qr_attendance_tokens",
                columns: new[] { "BranchId", "ExpiresAt" });

            migrationBuilder.CreateIndex(
                name: "IX_qr_attendance_tokens_Token",
                table: "qr_attendance_tokens",
                column: "Token",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "qr_attendance_tokens");
        }
    }
}
