using Microsoft.EntityFrameworkCore;

namespace OmniAsset.Infrastructure.Data;

/// <summary>
/// Ensures existing PostgreSQL databases (which were initialized via EnsureCreatedAsync
/// because early EF Core migrations targeted SQL Server column types) receive additive
/// columns and tables introduced in later migrations without data loss.
/// </summary>
public static class PostgreSqlSchemaSync
{
    public static async Task EnsureSchemaUpToDateAsync(AppDbContext db, CancellationToken cancellationToken = default)
    {
        if (!db.Database.IsNpgsql())
            return;

        const string sql = """
            -- 20261217120000_AddOrgEnrollmentKey
            ALTER TABLE "TenantSettings" ADD COLUMN IF NOT EXISTS "OrgEnrollmentKeyHash" character varying(64);
            ALTER TABLE "TenantSettings" ADD COLUMN IF NOT EXISTS "OrgEnrollmentKeyProtected" text;
            ALTER TABLE "TenantSettings" ADD COLUMN IF NOT EXISTS "OrgEnrollmentKeyPrefix" character varying(16);
            ALTER TABLE "TenantSettings" ADD COLUMN IF NOT EXISTS "OrgEnrollmentKeyEnabled" boolean NOT NULL DEFAULT TRUE;
            ALTER TABLE "TenantSettings" ADD COLUMN IF NOT EXISTS "OrgEnrollmentKeyExpiresAtUtc" timestamp with time zone;
            ALTER TABLE "TenantSettings" ADD COLUMN IF NOT EXISTS "AutoApproveOrgEnrollments" boolean NOT NULL DEFAULT TRUE;
            ALTER TABLE "TenantSettings" ADD COLUMN IF NOT EXISTS "OrgEnrollmentKeyMaxDevices" integer;
            CREATE INDEX IF NOT EXISTS "IX_TenantSettings_OrgEnrollmentKeyHash" ON "TenantSettings" ("OrgEnrollmentKeyHash");

            -- 20261228120000_AddDeviceUserAssignmentDetails
            ALTER TABLE "Devices" ADD COLUMN IF NOT EXISTS "AssetTag" character varying(100);
            ALTER TABLE "Devices" ADD COLUMN IF NOT EXISTS "AssignedEmployeeEmail" character varying(500);
            ALTER TABLE "Devices" ADD COLUMN IF NOT EXISTS "AssignedEmployeeId" character varying(100);
            ALTER TABLE "Devices" ADD COLUMN IF NOT EXISTS "AssignedEmployeeName" character varying(200);
            ALTER TABLE "Devices" ADD COLUMN IF NOT EXISTS "Department" character varying(150);
            ALTER TABLE "Devices" ADD COLUMN IF NOT EXISTS "InstallNotes" character varying(1000);
            ALTER TABLE "Devices" ADD COLUMN IF NOT EXISTS "OfficeLocation" character varying(200);

            -- 20261228130000_AddInactivityLockModule
            CREATE TABLE IF NOT EXISTS "InactivityLockPolicies" (
                "Id" uuid NOT NULL,
                "TenantId" uuid NOT NULL,
                "DeviceId" uuid,
                "IsEnabled" boolean NOT NULL,
                "PolicyMode" integer NOT NULL,
                "MaxOfflineMinutes" integer,
                "CutoffAtUtc" timestamp with time zone,
                "UpdatedByUserId" uuid,
                "UpdatedByEmail" character varying(256),
                "CreatedAtUtc" timestamp with time zone NOT NULL,
                "UpdatedAtUtc" timestamp with time zone,
                CONSTRAINT "PK_InactivityLockPolicies" PRIMARY KEY ("Id"),
                CONSTRAINT "FK_InactivityLockPolicies_Devices_DeviceId" FOREIGN KEY ("DeviceId") REFERENCES "Devices" ("Id") ON DELETE CASCADE
            );

            CREATE TABLE IF NOT EXISTS "DeviceInactivityLockStates" (
                "Id" uuid NOT NULL,
                "TenantId" uuid NOT NULL,
                "DeviceId" uuid NOT NULL,
                "UnlockSecretProtected" text NOT NULL,
                "UnlockCounter" bigint NOT NULL,
                "IsOfflineLockTriggered" boolean NOT NULL,
                "LastLockEventAtUtc" timestamp with time zone,
                "LastUnlockAtUtc" timestamp with time zone,
                "LastUnlockReason" character varying(500),
                "CreatedAtUtc" timestamp with time zone NOT NULL,
                "UpdatedAtUtc" timestamp with time zone,
                CONSTRAINT "PK_DeviceInactivityLockStates" PRIMARY KEY ("Id"),
                CONSTRAINT "FK_DeviceInactivityLockStates_Devices_DeviceId" FOREIGN KEY ("DeviceId") REFERENCES "Devices" ("Id") ON DELETE CASCADE
            );

            CREATE TABLE IF NOT EXISTS "DeviceUnlockKeyLogs" (
                "Id" uuid NOT NULL,
                "TenantId" uuid NOT NULL,
                "DeviceId" uuid NOT NULL,
                "GeneratedByUserId" uuid NOT NULL,
                "GeneratedByEmail" character varying(256) NOT NULL,
                "GeneratedAtUtc" timestamp with time zone NOT NULL,
                "ExpiresAtUtc" timestamp with time zone,
                "CounterUsed" bigint NOT NULL,
                "UnlockedAtUtc" timestamp with time zone,
                "UnlockNotes" character varying(500),
                "CreatedAtUtc" timestamp with time zone NOT NULL,
                "UpdatedAtUtc" timestamp with time zone,
                CONSTRAINT "PK_DeviceUnlockKeyLogs" PRIMARY KEY ("Id"),
                CONSTRAINT "FK_DeviceUnlockKeyLogs_Devices_DeviceId" FOREIGN KEY ("DeviceId") REFERENCES "Devices" ("Id") ON DELETE CASCADE
            );

            CREATE INDEX IF NOT EXISTS "IX_InactivityLockPolicies_TenantId_DeviceId" ON "InactivityLockPolicies" ("TenantId", "DeviceId");
            CREATE UNIQUE INDEX IF NOT EXISTS "IX_DeviceInactivityLockStates_TenantId_DeviceId" ON "DeviceInactivityLockStates" ("TenantId", "DeviceId");
            CREATE INDEX IF NOT EXISTS "IX_DeviceUnlockKeyLogs_TenantId_DeviceId_GeneratedAtUtc" ON "DeviceUnlockKeyLogs" ("TenantId", "DeviceId", "GeneratedAtUtc");
            """;

        await db.Database.ExecuteSqlRawAsync(sql, cancellationToken);
    }
}
