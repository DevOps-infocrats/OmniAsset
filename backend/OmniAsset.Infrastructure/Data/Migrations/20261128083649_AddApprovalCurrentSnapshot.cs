using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace OmniAsset.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddApprovalCurrentSnapshot : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "CurrentDataJson",
                table: "ChangeApprovalRequests",
                type: "nvarchar(max)",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "CurrentDataJson",
                table: "ChangeApprovalRequests");
        }
    }
}
