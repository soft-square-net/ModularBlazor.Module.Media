using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace soft.square.net.WebApi.Modules.Media.Infrastructure.Data.Migrations.MySql
{
    /// <inheritdoc />
    public partial class Takedown : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "AutoWithdrawnFor",
                table: "media_items",
                type: "datetime(6)",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "RightsBy",
                table: "media_items",
                type: "varchar(128)",
                maxLength: 128,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "media_rights_reminders",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "char(36)", nullable: false),
                    TenantId = table.Column<string>(type: "varchar(64)", maxLength: 64, nullable: false),
                    FileId = table.Column<Guid>(type: "char(36)", nullable: false),
                    Kind = table.Column<string>(type: "varchar(20)", maxLength: 20, nullable: false),
                    UserId = table.Column<string>(type: "varchar(128)", maxLength: 128, nullable: false),
                    ExpiresAt = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    FileName = table.Column<string>(type: "varchar(260)", maxLength: 260, nullable: false),
                    Open = table.Column<bool>(type: "tinyint(1)", nullable: false),
                    Sequence = table.Column<long>(type: "bigint", nullable: false),
                    ChangedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_media_rights_reminders", x => x.Id);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "media_withdrawals",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "char(36)", nullable: false),
                    TenantId = table.Column<string>(type: "varchar(64)", maxLength: 64, nullable: false),
                    FileId = table.Column<Guid>(type: "char(36)", nullable: false),
                    FileVersion = table.Column<int>(type: "int", nullable: false),
                    Reason = table.Column<string>(type: "varchar(20)", maxLength: 20, nullable: false),
                    WithdrawnAt = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    ReinstatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: true),
                    ChangedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_media_withdrawals", x => x.Id);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateIndex(
                name: "IX_media_rights_reminders_TenantId",
                table: "media_rights_reminders",
                column: "TenantId");

            migrationBuilder.CreateIndex(
                name: "IX_media_rights_reminders_TenantId_FileId_Kind_UserId",
                table: "media_rights_reminders",
                columns: new[] { "TenantId", "FileId", "Kind", "UserId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_media_withdrawals_TenantId",
                table: "media_withdrawals",
                column: "TenantId");

            migrationBuilder.CreateIndex(
                name: "IX_media_withdrawals_TenantId_FileId_FileVersion",
                table: "media_withdrawals",
                columns: new[] { "TenantId", "FileId", "FileVersion" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "media_rights_reminders");

            migrationBuilder.DropTable(
                name: "media_withdrawals");

            migrationBuilder.DropColumn(
                name: "AutoWithdrawnFor",
                table: "media_items");

            migrationBuilder.DropColumn(
                name: "RightsBy",
                table: "media_items");
        }
    }
}
