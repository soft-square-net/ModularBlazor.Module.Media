using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace soft.square.net.WebApi.Modules.Media.Infrastructure.Data.Migrations.PostgreSql
{
    /// <inheritdoc />
    public partial class MediaRights : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "CreditRequired",
                schema: "media",
                table: "items",
                type: "boolean",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Licence",
                schema: "media",
                table: "items",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "Unknown");

            migrationBuilder.AddColumn<string>(
                name: "LicenceNote",
                schema: "media",
                table: "items",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "RightsExpireAt",
                schema: "media",
                table: "items",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "RightsHolder",
                schema: "media",
                table: "items",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "RightsSource",
                schema: "media",
                table: "items",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "RightsValidFrom",
                schema: "media",
                table: "items",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "UsageRestrictions",
                schema: "media",
                table: "items",
                type: "character varying(2000)",
                maxLength: 2000,
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_items_TenantId_Licence",
                schema: "media",
                table: "items",
                columns: new[] { "TenantId", "Licence" });

            migrationBuilder.CreateIndex(
                name: "IX_items_TenantId_RightsExpireAt",
                schema: "media",
                table: "items",
                columns: new[] { "TenantId", "RightsExpireAt" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_items_TenantId_Licence",
                schema: "media",
                table: "items");

            migrationBuilder.DropIndex(
                name: "IX_items_TenantId_RightsExpireAt",
                schema: "media",
                table: "items");

            migrationBuilder.DropColumn(
                name: "CreditRequired",
                schema: "media",
                table: "items");

            migrationBuilder.DropColumn(
                name: "Licence",
                schema: "media",
                table: "items");

            migrationBuilder.DropColumn(
                name: "LicenceNote",
                schema: "media",
                table: "items");

            migrationBuilder.DropColumn(
                name: "RightsExpireAt",
                schema: "media",
                table: "items");

            migrationBuilder.DropColumn(
                name: "RightsHolder",
                schema: "media",
                table: "items");

            migrationBuilder.DropColumn(
                name: "RightsSource",
                schema: "media",
                table: "items");

            migrationBuilder.DropColumn(
                name: "RightsValidFrom",
                schema: "media",
                table: "items");

            migrationBuilder.DropColumn(
                name: "UsageRestrictions",
                schema: "media",
                table: "items");
        }
    }
}
