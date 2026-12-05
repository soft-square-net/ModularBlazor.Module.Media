using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace soft.square.net.WebApi.Modules.Media.Infrastructure.Data.Migrations.MySql
{
    /// <inheritdoc />
    public partial class MediaRights : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "CreditRequired",
                table: "media_items",
                type: "tinyint(1)",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Licence",
                table: "media_items",
                type: "varchar(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "Unknown");

            migrationBuilder.AddColumn<string>(
                name: "LicenceNote",
                table: "media_items",
                type: "varchar(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "RightsExpireAt",
                table: "media_items",
                type: "datetime(6)",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "RightsHolder",
                table: "media_items",
                type: "varchar(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "RightsSource",
                table: "media_items",
                type: "varchar(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "RightsValidFrom",
                table: "media_items",
                type: "datetime(6)",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "UsageRestrictions",
                table: "media_items",
                type: "varchar(2000)",
                maxLength: 2000,
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_media_items_TenantId_Licence",
                table: "media_items",
                columns: new[] { "TenantId", "Licence" });

            migrationBuilder.CreateIndex(
                name: "IX_media_items_TenantId_RightsExpireAt",
                table: "media_items",
                columns: new[] { "TenantId", "RightsExpireAt" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_media_items_TenantId_Licence",
                table: "media_items");

            migrationBuilder.DropIndex(
                name: "IX_media_items_TenantId_RightsExpireAt",
                table: "media_items");

            migrationBuilder.DropColumn(
                name: "CreditRequired",
                table: "media_items");

            migrationBuilder.DropColumn(
                name: "Licence",
                table: "media_items");

            migrationBuilder.DropColumn(
                name: "LicenceNote",
                table: "media_items");

            migrationBuilder.DropColumn(
                name: "RightsExpireAt",
                table: "media_items");

            migrationBuilder.DropColumn(
                name: "RightsHolder",
                table: "media_items");

            migrationBuilder.DropColumn(
                name: "RightsSource",
                table: "media_items");

            migrationBuilder.DropColumn(
                name: "RightsValidFrom",
                table: "media_items");

            migrationBuilder.DropColumn(
                name: "UsageRestrictions",
                table: "media_items");
        }
    }
}
