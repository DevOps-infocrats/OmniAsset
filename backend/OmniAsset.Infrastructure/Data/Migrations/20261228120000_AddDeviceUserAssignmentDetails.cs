using System;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using OmniAsset.Infrastructure.Data;

#nullable disable

namespace OmniAsset.Infrastructure.Data.Migrations
{
    [DbContext(typeof(AppDbContext))]
    [Migration("20261228120000_AddDeviceUserAssignmentDetails")]
    public partial class AddDeviceUserAssignmentDetails : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            var isNpgsql = migrationBuilder.ActiveProvider == "Npgsql.EntityFrameworkCore.PostgreSQL";
            string StrType(int len) => isNpgsql ? $"character varying({len})" : $"nvarchar({len})";

            migrationBuilder.AddColumn<string>(name: "AssetTag", table: "Devices", type: StrType(100), maxLength: 100, nullable: true);
            migrationBuilder.AddColumn<string>(name: "AssignedEmployeeEmail", table: "Devices", type: StrType(500), maxLength: 500, nullable: true);
            migrationBuilder.AddColumn<string>(name: "AssignedEmployeeId", table: "Devices", type: StrType(100), maxLength: 100, nullable: true);
            migrationBuilder.AddColumn<string>(name: "AssignedEmployeeName", table: "Devices", type: StrType(200), maxLength: 200, nullable: true);
            migrationBuilder.AddColumn<string>(name: "Department", table: "Devices", type: StrType(150), maxLength: 150, nullable: true);
            migrationBuilder.AddColumn<string>(name: "InstallNotes", table: "Devices", type: StrType(1000), maxLength: 1000, nullable: true);
            migrationBuilder.AddColumn<string>(name: "OfficeLocation", table: "Devices", type: StrType(200), maxLength: 200, nullable: true);
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(name: "OfficeLocation", table: "Devices");
            migrationBuilder.DropColumn(name: "InstallNotes", table: "Devices");
            migrationBuilder.DropColumn(name: "Department", table: "Devices");
            migrationBuilder.DropColumn(name: "AssignedEmployeeName", table: "Devices");
            migrationBuilder.DropColumn(name: "AssignedEmployeeId", table: "Devices");
            migrationBuilder.DropColumn(name: "AssignedEmployeeEmail", table: "Devices");
            migrationBuilder.DropColumn(name: "AssetTag", table: "Devices");
        }
    }
}
