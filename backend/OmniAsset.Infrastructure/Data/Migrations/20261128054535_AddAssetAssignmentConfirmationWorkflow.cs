using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace OmniAsset.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddAssetAssignmentConfirmationWorkflow : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "AssignmentAcceptedAtUtc",
                table: "AssetAssignmentHistories",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "AssignmentConfirmationExpiresAtUtc",
                table: "AssetAssignmentHistories",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "AssignmentConfirmationTokenHash",
                table: "AssetAssignmentHistories",
                type: "nvarchar(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "AssignmentDeclinedAtUtc",
                table: "AssetAssignmentHistories",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "ReturnCondition",
                table: "AssetAssignmentHistories",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ReturnRemarks",
                table: "AssetAssignmentHistories",
                type: "nvarchar(2000)",
                maxLength: 2000,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "ReturnReportedAtUtc",
                table: "AssetAssignmentHistories",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ReturnTokenHash",
                table: "AssetAssignmentHistories",
                type: "nvarchar(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_AssetAssignmentHistories_AssignmentConfirmationTokenHash",
                table: "AssetAssignmentHistories",
                column: "AssignmentConfirmationTokenHash",
                unique: true,
                filter: "[AssignmentConfirmationTokenHash] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_AssetAssignmentHistories_ReturnTokenHash",
                table: "AssetAssignmentHistories",
                column: "ReturnTokenHash",
                unique: true,
                filter: "[ReturnTokenHash] IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_AssetAssignmentHistories_AssignmentConfirmationTokenHash",
                table: "AssetAssignmentHistories");

            migrationBuilder.DropIndex(
                name: "IX_AssetAssignmentHistories_ReturnTokenHash",
                table: "AssetAssignmentHistories");

            migrationBuilder.DropColumn(
                name: "AssignmentAcceptedAtUtc",
                table: "AssetAssignmentHistories");

            migrationBuilder.DropColumn(
                name: "AssignmentConfirmationExpiresAtUtc",
                table: "AssetAssignmentHistories");

            migrationBuilder.DropColumn(
                name: "AssignmentConfirmationTokenHash",
                table: "AssetAssignmentHistories");

            migrationBuilder.DropColumn(
                name: "AssignmentDeclinedAtUtc",
                table: "AssetAssignmentHistories");

            migrationBuilder.DropColumn(
                name: "ReturnCondition",
                table: "AssetAssignmentHistories");

            migrationBuilder.DropColumn(
                name: "ReturnRemarks",
                table: "AssetAssignmentHistories");

            migrationBuilder.DropColumn(
                name: "ReturnReportedAtUtc",
                table: "AssetAssignmentHistories");

            migrationBuilder.DropColumn(
                name: "ReturnTokenHash",
                table: "AssetAssignmentHistories");
        }
    }
}
