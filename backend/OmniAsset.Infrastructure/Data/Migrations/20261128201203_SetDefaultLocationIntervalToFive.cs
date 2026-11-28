using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace OmniAsset.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class SetDefaultLocationIntervalToFive : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                "UPDATE [TenantSettings] SET [LocationPollingIntervalMinutes] = 5 WHERE [LocationPollingIntervalMinutes] = 15;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                "UPDATE [TenantSettings] SET [LocationPollingIntervalMinutes] = 15 WHERE [LocationPollingIntervalMinutes] = 5;");
        }
    }
}
