using System;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using OmniAsset.Infrastructure.Data;

#nullable disable

namespace OmniAsset.Infrastructure.Data.Migrations
{
    [DbContext(typeof(AppDbContext))]
    [Migration("20261217090000_AddWallpaperAndScreenLockModule")]
    public partial class AddWallpaperAndScreenLockModule : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            var isNpgsql = migrationBuilder.ActiveProvider == "Npgsql.EntityFrameworkCore.PostgreSQL";

            string GuidType() => isNpgsql ? "uuid" : "uniqueidentifier";
            string BoolType() => isNpgsql ? "boolean" : "bit";
            string DateTimeType() => isNpgsql ? "timestamp with time zone" : "datetime2";
            string IntType() => isNpgsql ? "integer" : "int";
            string LongType() => isNpgsql ? "bigint" : "bigint";
            string StrType(int len) => isNpgsql ? $"character varying({len})" : $"nvarchar({len})";

            migrationBuilder.CreateTable(
                name: "WallpaperTemplates",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: GuidType(), nullable: false),
                    TenantId = table.Column<Guid>(type: GuidType(), nullable: false),
                    Name = table.Column<string>(type: StrType(150), maxLength: 150, nullable: false),
                    Description = table.Column<string>(type: StrType(500), maxLength: 500, nullable: true),
                    DesktopFileName = table.Column<string>(type: StrType(256), maxLength: 256, nullable: false),
                    DesktopStoragePath = table.Column<string>(type: StrType(512), maxLength: 512, nullable: false),
                    DesktopContentType = table.Column<string>(type: StrType(64), maxLength: 64, nullable: false),
                    DesktopFileSizeBytes = table.Column<long>(type: LongType(), nullable: false),
                    DesktopSha256Hash = table.Column<string>(type: StrType(64), maxLength: 64, nullable: false),
                    DesktopWidth = table.Column<int>(type: IntType(), nullable: false),
                    DesktopHeight = table.Column<int>(type: IntType(), nullable: false),
                    WallpaperStyle = table.Column<int>(type: IntType(), nullable: false),
                    LockScreenFileName = table.Column<string>(type: StrType(256), maxLength: 256, nullable: true),
                    LockScreenStoragePath = table.Column<string>(type: StrType(512), maxLength: 512, nullable: true),
                    LockScreenContentType = table.Column<string>(type: StrType(64), maxLength: 64, nullable: true),
                    LockScreenFileSizeBytes = table.Column<long>(type: LongType(), nullable: true),
                    LockScreenSha256Hash = table.Column<string>(type: StrType(64), maxLength: 64, nullable: true),
                    LockScreenWidth = table.Column<int>(type: IntType(), nullable: true),
                    LockScreenHeight = table.Column<int>(type: IntType(), nullable: true),
                    UseDesktopImageForLockScreen = table.Column<bool>(type: BoolType(), nullable: false),
                    IsActive = table.Column<bool>(type: BoolType(), nullable: false),
                    IsDeleted = table.Column<bool>(type: BoolType(), nullable: false),
                    CreatedByUserId = table.Column<Guid>(type: GuidType(), nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: DateTimeType(), nullable: false),
                    UpdatedAtUtc = table.Column<DateTime>(type: DateTimeType(), nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_WallpaperTemplates", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "ScreenLockTemplates",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: GuidType(), nullable: false),
                    TenantId = table.Column<Guid>(type: GuidType(), nullable: false),
                    Name = table.Column<string>(type: StrType(150), maxLength: 150, nullable: false),
                    Description = table.Column<string>(type: StrType(500), maxLength: 500, nullable: true),
                    InactivityTimeoutSecs = table.Column<int>(type: IntType(), nullable: false),
                    MonitorTimeoutAcMinutes = table.Column<int>(type: IntType(), nullable: true),
                    MonitorTimeoutDcMinutes = table.Column<int>(type: IntType(), nullable: true),
                    IsActive = table.Column<bool>(type: BoolType(), nullable: false),
                    IsDeleted = table.Column<bool>(type: BoolType(), nullable: false),
                    CreatedByUserId = table.Column<Guid>(type: GuidType(), nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: DateTimeType(), nullable: false),
                    UpdatedAtUtc = table.Column<DateTime>(type: DateTimeType(), nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ScreenLockTemplates", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "DeviceConfigurationRules",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: GuidType(), nullable: false),
                    TenantId = table.Column<Guid>(type: GuidType(), nullable: false),
                    RuleType = table.Column<int>(type: IntType(), nullable: false),
                    TargetType = table.Column<int>(type: IntType(), nullable: false),
                    TargetDeviceId = table.Column<Guid>(type: GuidType(), nullable: true),
                    TargetDepartmentId = table.Column<Guid>(type: GuidType(), nullable: true),
                    WallpaperTemplateId = table.Column<Guid>(type: GuidType(), nullable: true),
                    ScreenLockTemplateId = table.Column<Guid>(type: GuidType(), nullable: true),
                    IsResetRule = table.Column<bool>(type: BoolType(), nullable: false),
                    ScheduledAtUtc = table.Column<DateTime>(type: DateTimeType(), nullable: true),
                    IsActive = table.Column<bool>(type: BoolType(), nullable: false),
                    CreatedByUserId = table.Column<Guid>(type: GuidType(), nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: DateTimeType(), nullable: false),
                    UpdatedAtUtc = table.Column<DateTime>(type: DateTimeType(), nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DeviceConfigurationRules", x => x.Id);
                    table.ForeignKey(
                        name: "FK_DeviceConfigurationRules_Departments_TargetDepartmentId",
                        column: x => x.TargetDepartmentId,
                        principalTable: "Departments",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_DeviceConfigurationRules_Devices_TargetDeviceId",
                        column: x => x.TargetDeviceId,
                        principalTable: "Devices",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_DeviceConfigurationRules_ScreenLockTemplates_ScreenLockTemplateId",
                        column: x => x.ScreenLockTemplateId,
                        principalTable: "ScreenLockTemplates",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_DeviceConfigurationRules_WallpaperTemplates_WallpaperTemplateId",
                        column: x => x.WallpaperTemplateId,
                        principalTable: "WallpaperTemplates",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "DevicePolicyStatuses",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: GuidType(), nullable: false),
                    TenantId = table.Column<Guid>(type: GuidType(), nullable: false),
                    DeviceId = table.Column<Guid>(type: GuidType(), nullable: false),
                    EffectiveWallpaperRuleId = table.Column<Guid>(type: GuidType(), nullable: true),
                    EffectiveWallpaperTemplateId = table.Column<Guid>(type: GuidType(), nullable: true),
                    WallpaperVersionHash = table.Column<string>(type: StrType(64), maxLength: 64, nullable: true),
                    EffectiveScreenLockRuleId = table.Column<Guid>(type: GuidType(), nullable: true),
                    EffectiveScreenLockTemplateId = table.Column<Guid>(type: GuidType(), nullable: true),
                    ScreenLockVersionHash = table.Column<string>(type: StrType(64), maxLength: 64, nullable: true),
                    DesktopStatus = table.Column<int>(type: IntType(), nullable: false),
                    LockScreenStatus = table.Column<int>(type: IntType(), nullable: false),
                    ScreenLockStatus = table.Column<int>(type: IntType(), nullable: false),
                    DetectedOsEdition = table.Column<string>(type: StrType(128), maxLength: 128, nullable: true),
                    AppliedInactivityTimeoutSecs = table.Column<int>(type: IntType(), nullable: true),
                    AppliedMonitorTimeoutAcMinutes = table.Column<int>(type: IntType(), nullable: true),
                    AppliedMonitorTimeoutDcMinutes = table.Column<int>(type: IntType(), nullable: true),
                    DesktopErrorMessage = table.Column<string>(type: StrType(1000), maxLength: 1000, nullable: true),
                    LockScreenErrorMessage = table.Column<string>(type: StrType(1000), maxLength: 1000, nullable: true),
                    ScreenLockErrorMessage = table.Column<string>(type: StrType(1000), maxLength: 1000, nullable: true),
                    PolicyConflictDetected = table.Column<bool>(type: BoolType(), nullable: false),
                    ConflictDetails = table.Column<string>(type: StrType(1000), maxLength: 1000, nullable: true),
                    LastCheckedAtUtc = table.Column<DateTime>(type: DateTimeType(), nullable: true),
                    LastAppliedAtUtc = table.Column<DateTime>(type: DateTimeType(), nullable: true),
                    AttemptCount = table.Column<int>(type: IntType(), nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: DateTimeType(), nullable: false),
                    UpdatedAtUtc = table.Column<DateTime>(type: DateTimeType(), nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DevicePolicyStatuses", x => x.Id);
                    table.ForeignKey(
                        name: "FK_DevicePolicyStatuses_Devices_DeviceId",
                        column: x => x.DeviceId,
                        principalTable: "Devices",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_WallpaperTemplates_TenantId_IsDeleted",
                table: "WallpaperTemplates",
                columns: new[] { "TenantId", "IsDeleted" });

            migrationBuilder.CreateIndex(
                name: "IX_ScreenLockTemplates_TenantId_IsDeleted",
                table: "ScreenLockTemplates",
                columns: new[] { "TenantId", "IsDeleted" });

            migrationBuilder.CreateIndex(
                name: "IX_DeviceConfigurationRules_ScreenLockTemplateId",
                table: "DeviceConfigurationRules",
                column: "ScreenLockTemplateId");

            migrationBuilder.CreateIndex(
                name: "IX_DeviceConfigurationRules_TargetDeviceId",
                table: "DeviceConfigurationRules",
                column: "TargetDeviceId");

            migrationBuilder.CreateIndex(
                name: "IX_DeviceConfigurationRules_TargetDepartmentId",
                table: "DeviceConfigurationRules",
                column: "TargetDepartmentId");

            migrationBuilder.CreateIndex(
                name: "IX_DeviceConfigurationRules_TenantId_RuleType_TargetType_IsActive",
                table: "DeviceConfigurationRules",
                columns: new[] { "TenantId", "RuleType", "TargetType", "IsActive" });

            migrationBuilder.CreateIndex(
                name: "IX_DeviceConfigurationRules_TenantId_TargetDepartmentId",
                table: "DeviceConfigurationRules",
                columns: new[] { "TenantId", "TargetDepartmentId" });

            migrationBuilder.CreateIndex(
                name: "IX_DeviceConfigurationRules_WallpaperTemplateId",
                table: "DeviceConfigurationRules",
                column: "WallpaperTemplateId");

            migrationBuilder.CreateIndex(
                name: "IX_DevicePolicyStatuses_DeviceId",
                table: "DevicePolicyStatuses",
                column: "DeviceId");

            migrationBuilder.CreateIndex(
                name: "IX_DevicePolicyStatuses_TenantId_DeviceId",
                table: "DevicePolicyStatuses",
                columns: new[] { "TenantId", "DeviceId" },
                unique: true);
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(name: "DevicePolicyStatuses");
            migrationBuilder.DropTable(name: "DeviceConfigurationRules");
            migrationBuilder.DropTable(name: "ScreenLockTemplates");
            migrationBuilder.DropTable(name: "WallpaperTemplates");
        }
    }
}
