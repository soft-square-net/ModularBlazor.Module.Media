using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace soft.square.net.WebApi.Modules.Media.Infrastructure.Data.Migrations.Oracle
{
    /// <inheritdoc />
    public partial class Initial : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "media_integration_inbox",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "RAW(16)", nullable: false),
                    Type = table.Column<string>(type: "NVARCHAR2(200)", maxLength: 200, nullable: false),
                    Source = table.Column<string>(type: "NVARCHAR2(100)", maxLength: 100, nullable: false),
                    ProcessedAt = table.Column<DateTimeOffset>(type: "TIMESTAMP(7) WITH TIME ZONE", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_media_integration_inbox", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "media_integration_outbox",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "RAW(16)", nullable: false),
                    Type = table.Column<string>(type: "NVARCHAR2(200)", maxLength: 200, nullable: false),
                    TenantId = table.Column<string>(type: "NVARCHAR2(64)", maxLength: 64, nullable: false),
                    Envelope = table.Column<string>(type: "NVARCHAR2(2000)", nullable: false),
                    OccurredAt = table.Column<DateTimeOffset>(type: "TIMESTAMP(7) WITH TIME ZONE", nullable: false),
                    SentAt = table.Column<DateTimeOffset>(type: "TIMESTAMP(7) WITH TIME ZONE", nullable: true),
                    Attempts = table.Column<int>(type: "NUMBER(10)", nullable: false),
                    LastError = table.Column<string>(type: "NVARCHAR2(1000)", maxLength: 1000, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_media_integration_outbox", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "media_item_changes",
                columns: table => new
                {
                    Id = table.Column<long>(type: "NUMBER(19)", nullable: false)
                        .Annotation("Oracle:Identity", "START WITH 1 INCREMENT BY 1"),
                    TenantId = table.Column<string>(type: "NVARCHAR2(64)", maxLength: 64, nullable: false),
                    FileId = table.Column<Guid>(type: "RAW(16)", nullable: false),
                    Version = table.Column<int>(type: "NUMBER(10)", nullable: false),
                    Fields = table.Column<string>(type: "NVARCHAR2(2000)", maxLength: 2000, nullable: false),
                    ChangedBy = table.Column<string>(type: "NVARCHAR2(128)", maxLength: 128, nullable: false),
                    ChangedAt = table.Column<DateTimeOffset>(type: "TIMESTAMP(7) WITH TIME ZONE", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_media_item_changes", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "media_items",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "RAW(16)", nullable: false),
                    TenantId = table.Column<string>(type: "NVARCHAR2(64)", maxLength: 64, nullable: false),
                    FileName = table.Column<string>(type: "NVARCHAR2(260)", maxLength: 260, nullable: false),
                    ContentType = table.Column<string>(type: "NVARCHAR2(200)", maxLength: 200, nullable: true),
                    Kind = table.Column<string>(type: "NVARCHAR2(20)", maxLength: 20, nullable: false),
                    Size = table.Column<long>(type: "NUMBER(19)", nullable: false),
                    FolderId = table.Column<Guid>(type: "RAW(16)", nullable: true),
                    UploadedBy = table.Column<string>(type: "NVARCHAR2(128)", maxLength: 128, nullable: false),
                    UploadedAt = table.Column<DateTimeOffset>(type: "TIMESTAMP(7) WITH TIME ZONE", nullable: false),
                    FileDeleted = table.Column<bool>(type: "BOOLEAN", nullable: false),
                    SearchKey = table.Column<string>(type: "NVARCHAR2(2000)", maxLength: 2000, nullable: false),
                    DetailsAr = table.Column<string>(type: "NVARCHAR2(2000)", maxLength: 2000, nullable: false),
                    DetailsEn = table.Column<string>(type: "NVARCHAR2(2000)", maxLength: 2000, nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "TIMESTAMP(7) WITH TIME ZONE", nullable: false),
                    CreatedBy = table.Column<string>(type: "NVARCHAR2(128)", maxLength: 128, nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "TIMESTAMP(7) WITH TIME ZONE", nullable: false),
                    UpdatedBy = table.Column<string>(type: "NVARCHAR2(128)", maxLength: 128, nullable: false),
                    Version = table.Column<int>(type: "NUMBER(10)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_media_items", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "item_keywords",
                columns: table => new
                {
                    Id = table.Column<int>(type: "NUMBER(10)", nullable: false)
                        .Annotation("Oracle:Identity", "START WITH 1 INCREMENT BY 1"),
                    ConceptId = table.Column<int>(type: "NUMBER(10)", nullable: false),
                    NameAr = table.Column<string>(type: "NVARCHAR2(200)", maxLength: 200, nullable: true),
                    NameEn = table.Column<string>(type: "NVARCHAR2(200)", maxLength: 200, nullable: true),
                    ItemId = table.Column<Guid>(type: "RAW(16)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_item_keywords", x => x.Id);
                    table.ForeignKey(
                        name: "FK_item_keywords_media_items_ItemId",
                        column: x => x.ItemId,
                        principalTable: "media_items",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "item_texts",
                columns: table => new
                {
                    Id = table.Column<int>(type: "NUMBER(10)", nullable: false)
                        .Annotation("Oracle:Identity", "START WITH 1 INCREMENT BY 1"),
                    Language = table.Column<string>(type: "NVARCHAR2(10)", maxLength: 10, nullable: false),
                    Description = table.Column<string>(type: "NVARCHAR2(2000)", maxLength: 2000, nullable: true),
                    AltText = table.Column<string>(type: "NVARCHAR2(250)", maxLength: 250, nullable: true),
                    Caption = table.Column<string>(type: "NVARCHAR2(500)", maxLength: 500, nullable: true),
                    Credit = table.Column<string>(type: "NVARCHAR2(200)", maxLength: 200, nullable: true),
                    ItemId = table.Column<Guid>(type: "RAW(16)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_item_texts", x => x.Id);
                    table.ForeignKey(
                        name: "FK_item_texts_media_items_ItemId",
                        column: x => x.ItemId,
                        principalTable: "media_items",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_item_keywords_ConceptId",
                table: "item_keywords",
                column: "ConceptId");

            migrationBuilder.CreateIndex(
                name: "IX_item_keywords_ItemId_ConceptId",
                table: "item_keywords",
                columns: new[] { "ItemId", "ConceptId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_item_texts_ItemId_Language",
                table: "item_texts",
                columns: new[] { "ItemId", "Language" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_media_integration_inbox_ProcessedAt",
                table: "media_integration_inbox",
                column: "ProcessedAt");

            migrationBuilder.CreateIndex(
                name: "IX_media_integration_outbox_SentAt_OccurredAt",
                table: "media_integration_outbox",
                columns: new[] { "SentAt", "OccurredAt" });

            migrationBuilder.CreateIndex(
                name: "IX_media_item_changes_TenantId",
                table: "media_item_changes",
                column: "TenantId");

            migrationBuilder.CreateIndex(
                name: "IX_media_item_changes_TenantId_FileId_ChangedAt",
                table: "media_item_changes",
                columns: new[] { "TenantId", "FileId", "ChangedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_media_items_TenantId",
                table: "media_items",
                column: "TenantId");

            migrationBuilder.CreateIndex(
                name: "IX_media_items_TenantId_FolderId",
                table: "media_items",
                columns: new[] { "TenantId", "FolderId" });

            migrationBuilder.CreateIndex(
                name: "IX_media_items_TenantId_UploadedAt",
                table: "media_items",
                columns: new[] { "TenantId", "UploadedAt" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "item_keywords");

            migrationBuilder.DropTable(
                name: "item_texts");

            migrationBuilder.DropTable(
                name: "media_integration_inbox");

            migrationBuilder.DropTable(
                name: "media_integration_outbox");

            migrationBuilder.DropTable(
                name: "media_item_changes");

            migrationBuilder.DropTable(
                name: "media_items");
        }
    }
}
