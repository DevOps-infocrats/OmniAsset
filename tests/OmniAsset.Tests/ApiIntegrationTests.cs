using System.Net.Http.Headers;
using System.Net.Http.Json;
using FluentAssertions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using OmniAsset.Application.DTOs;
using OmniAsset.Domain.Enums;
using OmniAsset.Infrastructure.Data;
using Xunit;

namespace OmniAsset.Tests;

public class ApiIntegrationTests : IClassFixture<WebApplicationFactory<Program>>, IDisposable
{
    private readonly WebApplicationFactory<Program> _factory;
    private readonly string _testDatabase;

    public ApiIntegrationTests(WebApplicationFactory<Program> factory)
    {
        _testDatabase = $"omniasset_test_{Guid.NewGuid():N}";
        Environment.SetEnvironmentVariable("OMNIASSET_BOOTSTRAP_EMAIL", "admin@platform.omniasset.local");
        Environment.SetEnvironmentVariable("OMNIASSET_BOOTSTRAP_PASSWORD", "PlatformAdmin@2026!");
        _factory = factory.WithWebHostBuilder(builder =>
        {
            builder.UseSetting(
                "ConnectionStrings:DefaultConnection",
                $"Host=localhost;Port=5432;Database={_testDatabase};Username=postgres;Password=admin123"
            );
            builder.UseSetting("Database:Provider", "PostgreSQL");
            builder.UseSetting("Jwt:SecretKey", "IntegrationTestJwtSecretKey_Minimum32CharsLong_2026!");
        });
    }

    public void Dispose()
    {
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            db.Database.EnsureDeleted();
        }
        _factory.Dispose();
    }

    [Fact]
    public async Task EndToEnd_Api_Workflow_PlatformBootstrap_TenantProvision_DeviceEnroll_Heartbeat()
    {
        var client = _factory.CreateClient();

        // 1. Platform Operator Login using bootstrapped admin credentials
        var platformLoginRes = await client.PostAsJsonAsync("/api/v1/auth/platform-login", new PlatformLoginRequest(
            "admin@platform.omniasset.local",
            "PlatformAdmin@2026!"
        ));
        var content = await platformLoginRes.Content.ReadAsStringAsync();
        platformLoginRes.IsSuccessStatusCode.Should().BeTrue($"Status: {platformLoginRes.StatusCode}, Body: {content}");

        var platformAuth = await platformLoginRes.Content.ReadFromJsonAsync<PlatformLoginResponse>();
        platformAuth.Should().NotBeNull();
        platformAuth!.AccessToken.Should().NotBeNullOrWhiteSpace();

        // 2. Provision a new customer tenant dynamically
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", platformAuth.AccessToken);
        var randomSuffix = Random.Shared.Next(1000, 9999);
        var tenantKey = $"telecrats-{randomSuffix}";

        var createTenantRes = await client.PostAsJsonAsync("/api/v1/platform/tenants", new CreateTenantRequest(
            TenantKey: tenantKey,
            Name: $"Telecrats Networks {randomSuffix}",
            DisplayName: $"Telecrats {randomSuffix}",
            AdminEmail: $"admin@{tenantKey}.example.com",
            AdminFullName: "Telecrats Admin",
            AdminPassword: "TelecratsSecurePass2026!",
            AssetTagPrefix: "TC-NET",
            HeartbeatIntervalSeconds: 40
        ));
        var createTenantBody = await createTenantRes.Content.ReadAsStringAsync();
        createTenantRes.IsSuccessStatusCode.Should().BeTrue($"Status: {createTenantRes.StatusCode}, Body: {createTenantBody}");
        var provisionedTenant = await createTenantRes.Content.ReadFromJsonAsync<TenantDetailDto>();
        provisionedTenant.Should().NotBeNull();
        provisionedTenant!.TenantKey.Should().Be(tenantKey);

        // 3. Authenticate as the newly provisioned Tenant Administrator
        client.DefaultRequestHeaders.Authorization = null; // Clear platform bearer token
        var tenantLoginRes = await client.PostAsJsonAsync("/api/v1/auth/login", new LoginRequest(
            $"admin@{tenantKey}.example.com",
            "TelecratsSecurePass2026!",
            tenantKey
        ));
        var tenantLoginContent = await tenantLoginRes.Content.ReadAsStringAsync();
        tenantLoginRes.IsSuccessStatusCode.Should().BeTrue($"Status: {tenantLoginRes.StatusCode}, Body: {tenantLoginContent}");
        var tenantAuth = await tenantLoginRes.Content.ReadFromJsonAsync<LoginResponse>();
        tenantAuth.Should().NotBeNull();
        tenantAuth!.ActiveTenant!.TenantKey.Should().Be(tenantKey);

        // Set Tenant Administrator Bearer Token
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", tenantAuth.AccessToken);

        // 4. Create an Asset in the new tenant
        var createAssetRes = await client.PostAsJsonAsync("/api/v1/assets", new CreateAssetDto(
            AssetId: $"TC-NET/RACK/{randomSuffix}",
            AssetType: "Server",
            Manufacturer: "HP Enterprise",
            Model: "ProLiant DL380 Gen10",
            SerialNumber: $"HP-DL380-{randomSuffix}",
            EmployeeId: null,
            ProjectId: null,
            Condition: AssetCondition.New,
            Status: AssetStatus.InStock,
            PurchaseDate: DateTime.UtcNow,
            WarrantyExpiry: DateTime.UtcNow.AddYears(3),
            Remarks: "Core switch aggregation node"
        ));
        var createAssetBody = await createAssetRes.Content.ReadAsStringAsync();
        createAssetRes.IsSuccessStatusCode.Should().BeTrue($"Status: {createAssetRes.StatusCode}, Body: {createAssetBody}");
        var asset = await createAssetRes.Content.ReadFromJsonAsync<AssetDto>();
        asset.Should().NotBeNull();
        asset!.NormalizedHostname.Should().Be($"TC-NET-RACK-{randomSuffix}");

        // 5. Create Device Enrollment Invitation bound to this asset
        var inviteRes = await client.PostAsJsonAsync("/api/v1/device-enrollment/invitation", new CreateEnrollmentInvitationRequest(
            AssetId: asset.Id,
            ExpirationHours: 48
        ));
        inviteRes.IsSuccessStatusCode.Should().BeTrue();
        var invitation = await inviteRes.Content.ReadFromJsonAsync<EnrollmentInvitationDto>();
        invitation.Should().NotBeNull();
        invitation!.EnrollmentToken.Should().NotBeNullOrWhiteSpace();

        // 6. Generic Windows Agent enrolls (Unauthenticated endpoint)
        client.DefaultRequestHeaders.Authorization = null;
        var enrollRes = await client.PostAsJsonAsync("/api/v1/agent/enroll", new AgentEnrollmentRequest(
            EnrollmentToken: invitation.EnrollmentToken,
            Hostname: asset.NormalizedHostname,
            OperatingSystem: "Microsoft Windows Server 2022 Standard",
            OsVersion: "10.0.20348",
            OsBuild: "20348",
            Architecture: "x64",
            CpuName: "Intel(R) Xeon(R) Silver 4314 CPU @ 2.40GHz",
            CpuCores: 16,
            LogicalProcessors: 32,
            TotalRamBytes: 68719476736, // 64 GB
            DiskCapacityGb: 2048,
            DiskFreeSpaceGb: 1600,
            PrimaryIpAddress: "10.10.40.15",
            MacAddress: "00-50-56-A1-B2-C3",
            SystemSerialNumber: $"HP-DL380-{randomSuffix}",
            BiosVersion: "U46 v2.56",
            AgentVersion: "1.0.0"
        ));
        enrollRes.IsSuccessStatusCode.Should().BeTrue();
        var enrollData = await enrollRes.Content.ReadFromJsonAsync<AgentEnrollmentResponse>();
        enrollData.Should().NotBeNull();
        enrollData!.DeviceId.Should().NotBeEmpty();
        enrollData.DeviceSecret.Should().NotBeNullOrWhiteSpace();

        // 7. Agent submits periodic heartbeat with Device credentials
        var heartbeatMsg = new HttpRequestMessage(HttpMethod.Post, "/api/v1/agent/heartbeat");
        heartbeatMsg.Headers.Add("X-Device-Id", enrollData.DeviceId.ToString());
        heartbeatMsg.Headers.Add("X-Device-Secret", enrollData.DeviceSecret);
        heartbeatMsg.Content = JsonContent.Create(new AgentHeartbeatRequest(
            TimestampUtc: DateTime.UtcNow,
            CpuUsagePercent: 12.4,
            RamUsagePercent: 28.6,
            DiskUsagePercent: 22.0,
            ActiveIpAddress: "10.10.40.15",
            UptimeSeconds: 15400,
            Location: new AgentLocationSample(DateTime.UtcNow, 40.7128, -74.0060, 50.0, LocationProvider.WindowsLocationApi)
        ));

        var hbRes = await client.SendAsync(heartbeatMsg);
        hbRes.IsSuccessStatusCode.Should().BeTrue();
        var hbData = await hbRes.Content.ReadFromJsonAsync<AgentHeartbeatResponse>();
        hbData.Should().NotBeNull();
        hbData!.Success.Should().BeTrue();

        // 8. Tenant Administrator verifies live Dashboard
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", tenantAuth.AccessToken);
        var statsRes = await client.GetAsync("/api/v1/dashboard/stats");
        statsRes.IsSuccessStatusCode.Should().BeTrue();
        var stats = await statsRes.Content.ReadFromJsonAsync<DashboardStatsDto>();
        stats.Should().NotBeNull();
        stats!.TotalAssets.Should().BeGreaterThanOrEqualTo(1);
        stats.TotalDevices.Should().BeGreaterThanOrEqualTo(1);
        stats.OnlineDevices.Should().BeGreaterThanOrEqualTo(1);
    }
}
