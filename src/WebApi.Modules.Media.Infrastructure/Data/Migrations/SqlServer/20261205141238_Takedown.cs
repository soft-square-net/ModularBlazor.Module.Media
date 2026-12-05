using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace soft.square.net.WebApi.Modules.Media.Infrastructure.Data.Migrations.SqlServer
{
    /// <inheritdoc />
    public partial class Takedown : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "AutoWithdrawnFor",
                schema: "media",
                table: "items",
                type: "datetimeoffset",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "RightsBy",
                schema: "media",
                table: "items",
                type: "nvarchar(128)",
                maxLength: 128,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "rights_reminders",
                schema: "media",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    TenantId = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    FileId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Kind = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    UserId = table.Column<string>(type: "nvarchar(128)", maxLength: 128, nullable: false),
                    ExpiresAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    FileName = table.Column<string>(type: "nvarchar(260)", maxLength: 260, nullable: false),
                    Open = table.Column<bool>(type: "bit", nullable: false),
                    Sequence = table.Column<long>(type: "bigint", nullable: false),
                    ChangedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_rights_reminders", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "withdrawals",
                schema: "media",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    TenantId = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    FileId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    FileVersion = table.Column<int>(type: "int", nullable: false),
                    Reason = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    WithdrawnAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    ReinstatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    ChangedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_withdrawals", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_rights_reminders_TenantId",
                schema: "media",
                table: "rights_reminders",
                column: "TenantId");

            migrationBuilder.CreateIndex(
                name: "IX_rights_reminders_TenantId_FileId_Kind_UserId",
                schema: "media",
                table: "rights_reminders",
                columns: new[] { "TenantId", "FileId", "Kind", "UserId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_withdrawals_TenantId",
                schema: "media",
                table: "withdrawals",
                column: "TenantId");

            migrationBuilder.CreateIndex(
                name: "IX_withdrawals_TenantId_FileId_FileVersion",
                schema: "media",
                table: "withdrawals",
                columns: new[] { "TenantId", "FileId", "FileVersion" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "rights_reminders",
                schema: "media");

            migrationBuilder.DropTable(
                name: "withdrawals",
                schema: "media");

            migrationBuilder.DropColumn(
                name: "AutoWithdrawnFor",
                schema: "media",
                table: "items");

            migrationBuilder.DropColumn(
                name: "RightsBy",
                schema: "media",
                table: "items");
        }
    }
}
