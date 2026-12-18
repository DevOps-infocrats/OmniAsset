using System;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using OmniAsset.Infrastructure.Data;

#nullable disable

namespace OmniAsset.Infrastructure.Data.Migrations
{
    [DbContext(typeof(AppDbContext))]
    [Migration("20261217120000_AddOrgEnrollmentKey")]
    public partial class AddOrgEnrollmentKey : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            var isNpgsql = migrationBuilder.ActiveProvider == "Npgsql.EntityFrameworkCore.PostgreSQL";
            string BoolType() => isNpgsql ? "boolean" : "bit";
            string DateTimeType() => isNpgsql ? "timestamp with time zone" : "datetime2";
            string IntType() => isNpgsql ? "integer" : "int";
            string StrType(int len) => isNpgsql ? $"character varying({len})" : $"nvarchar({len})";
            string MaxStrType() => isNpgsql ? "text" : "nvarchar(max)";

            migrationBuilder.AddColumn<string>(name: "OrgEnrollmentKeyHash", table: "TenantSettings", type: StrType(64), maxLength: 64, nullable: true);
            migrationBuilder.AddColumn<string>(name: "OrgEnrollmentKeyProtected", table: "TenantSettings", type: MaxStrType(), nullable: true);
            migrationBuilder.AddColumn<string>(name: "OrgEnrollmentKeyPrefix", table: "TenantSettings", type: StrType(16), maxLength: 16, nullable: true);
            migrationBuilder.AddColumn<bool>(name: "OrgEnrollmentKeyEnabled", table: "TenantSettings", type: BoolType(), nullable: false, defaultValue: true);
            migrationBuilder.AddColumn<DateTime>(name: "OrgEnrollmentKeyExpiresAtUtc", table: "TenantSettings", type: DateTimeType(), nullable: true);
            migrationBuilder.AddColumn<bool>(name: "AutoApproveOrgEnrollments", table: "TenantSettings", type: BoolType(), nullable: false, defaultValue: true);
            migrationBuilder.AddColumn<int>(name: "OrgEnrollmentKeyMaxDevices", table: "TenantSettings", type: IntType(), nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_TenantSettings_OrgEnrollmentKeyHash",
                table: "TenantSettings",
                column: "OrgEnrollmentKeyHash");
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(name: "IX_TenantSettings_OrgEnrollmentKeyHash", table: "TenantSettings");
            migrationBuilder.DropColumn(name: "OrgEnrollmentKeyMaxDevices", table: "TenantSettings");
            migrationBuilder.DropColumn(name: "AutoApproveOrgEnrollments", table: "TenantSettings");
            migrationBuilder.DropColumn(name: "OrgEnrollmentKeyExpiresAtUtc", table: "TenantSettings");
            migrationBuilder.DropColumn(name: "OrgEnrollmentKeyEnabled", table: "TenantSettings");
            migrationBuilder.DropColumn(name: "OrgEnrollmentKeyPrefix", table: "TenantSettings");
            migrationBuilder.DropColumn(name: "OrgEnrollmentKeyProtected", table: "TenantSettings");
            migrationBuilder.DropColumn(name: "OrgEnrollmentKeyHash", table: "TenantSettings");
        }
    }
}
