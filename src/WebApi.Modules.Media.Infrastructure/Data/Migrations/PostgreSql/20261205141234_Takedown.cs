using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace soft.square.net.WebApi.Modules.Media.Infrastructure.Data.Migrations.PostgreSql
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
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "RightsBy",
                schema: "media",
                table: "items",
                type: "character varying(128)",
                maxLength: 128,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "rights_reminders",
                schema: "media",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    TenantId = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    FileId = table.Column<Guid>(type: "uuid", nullable: false),
                    Kind = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    UserId = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    ExpiresAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    FileName = table.Column<string>(type: "character varying(260)", maxLength: 260, nullable: false),
                    Open = table.Column<bool>(type: "boolean", nullable: false),
                    Sequence = table.Column<long>(type: "bigint", nullable: false),
                    ChangedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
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
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    TenantId = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    FileId = table.Column<Guid>(type: "uuid", nullable: false),
                    FileVersion = table.Column<int>(type: "integer", nullable: false),
                    Reason = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    WithdrawnAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    ReinstatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    ChangedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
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
