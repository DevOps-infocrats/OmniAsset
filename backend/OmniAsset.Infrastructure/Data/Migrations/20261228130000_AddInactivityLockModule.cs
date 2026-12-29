using System;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using OmniAsset.Infrastructure.Data;

#nullable disable

namespace OmniAsset.Infrastructure.Data.Migrations
{
    [DbContext(typeof(AppDbContext))]
    [Migration("20261228130000_AddInactivityLockModule")]
    public partial class AddInactivityLockModule : Migration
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
            string MaxStrType() => isNpgsql ? "text" : "nvarchar(max)";

            migrationBuilder.CreateTable(
                name: "InactivityLockPolicies",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: GuidType(), nullable: false),
                    TenantId = table.Column<Guid>(type: GuidType(), nullable: false),
                    DeviceId = table.Column<Guid>(type: GuidType(), nullable: true),
                    IsEnabled = table.Column<bool>(type: BoolType(), nullable: false),
                    PolicyMode = table.Column<int>(type: IntType(), nullable: false),
                    MaxOfflineMinutes = table.Column<int>(type: IntType(), nullable: true),
                    CutoffAtUtc = table.Column<DateTime>(type: DateTimeType(), nullable: true),
                    UpdatedByUserId = table.Column<Guid>(type: GuidType(), nullable: true),
                    UpdatedByEmail = table.Column<string>(type: StrType(256), maxLength: 256, nullable: true),
                    CreatedAtUtc = table.Column<DateTime>(type: DateTimeType(), nullable: false),
                    UpdatedAtUtc = table.Column<DateTime>(type: DateTimeType(), nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_InactivityLockPolicies", x => x.Id);
                    table.ForeignKey(
                        name: "FK_InactivityLockPolicies_Devices_DeviceId",
                        column: x => x.DeviceId,
                        principalTable: "Devices",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "DeviceInactivityLockStates",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: GuidType(), nullable: false),
                    TenantId = table.Column<Guid>(type: GuidType(), nullable: false),
                    DeviceId = table.Column<Guid>(type: GuidType(), nullable: false),
                    UnlockSecretProtected = table.Column<string>(type: MaxStrType(), nullable: false),
                    UnlockCounter = table.Column<long>(type: LongType(), nullable: false),
                    IsOfflineLockTriggered = table.Column<bool>(type: BoolType(), nullable: false),
                    LastLockEventAtUtc = table.Column<DateTime>(type: DateTimeType(), nullable: true),
                    LastUnlockAtUtc = table.Column<DateTime>(type: DateTimeType(), nullable: true),
                    LastUnlockReason = table.Column<string>(type: StrType(500), maxLength: 500, nullable: true),
                    CreatedAtUtc = table.Column<DateTime>(type: DateTimeType(), nullable: false),
                    UpdatedAtUtc = table.Column<DateTime>(type: DateTimeType(), nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DeviceInactivityLockStates", x => x.Id);
                    table.ForeignKey(
                        name: "FK_DeviceInactivityLockStates_Devices_DeviceId",
                        column: x => x.DeviceId,
                        principalTable: "Devices",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "DeviceUnlockKeyLogs",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: GuidType(), nullable: false),
                    TenantId = table.Column<Guid>(type: GuidType(), nullable: false),
                    DeviceId = table.Column<Guid>(type: GuidType(), nullable: false),
                    GeneratedByUserId = table.Column<Guid>(type: GuidType(), nullable: false),
                    GeneratedByEmail = table.Column<string>(type: StrType(256), maxLength: 256, nullable: false),
                    GeneratedAtUtc = table.Column<DateTime>(type: DateTimeType(), nullable: false),
                    ExpiresAtUtc = table.Column<DateTime>(type: DateTimeType(), nullable: true),
                    CounterUsed = table.Column<long>(type: LongType(), nullable: false),
                    UnlockedAtUtc = table.Column<DateTime>(type: DateTimeType(), nullable: true),
                    UnlockNotes = table.Column<string>(type: StrType(500), maxLength: 500, nullable: true),
                    CreatedAtUtc = table.Column<DateTime>(type: DateTimeType(), nullable: false),
                    UpdatedAtUtc = table.Column<DateTime>(type: DateTimeType(), nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DeviceUnlockKeyLogs", x => x.Id);
                    table.ForeignKey(
                        name: "FK_DeviceUnlockKeyLogs_Devices_DeviceId",
                        column: x => x.DeviceId,
                        principalTable: "Devices",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(name: "IX_InactivityLockPolicies_TenantId_DeviceId", table: "InactivityLockPolicies", columns: new[] { "TenantId", "DeviceId" });
            migrationBuilder.CreateIndex(name: "IX_DeviceInactivityLockStates_TenantId_DeviceId", table: "DeviceInactivityLockStates", columns: new[] { "TenantId", "DeviceId" }, unique: true);
            migrationBuilder.CreateIndex(name: "IX_DeviceUnlockKeyLogs_TenantId_DeviceId_GeneratedAtUtc", table: "DeviceUnlockKeyLogs", columns: new[] { "TenantId", "DeviceId", "GeneratedAtUtc" });
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(name: "DeviceUnlockKeyLogs");
            migrationBuilder.DropTable(name: "DeviceInactivityLockStates");
            migrationBuilder.DropTable(name: "InactivityLockPolicies");
        }
    }
}
