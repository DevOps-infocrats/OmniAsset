using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using OmniAsset.Application.Common;
using OmniAsset.Application.DTOs;
using OmniAsset.Domain.Entities;
using OmniAsset.Domain.Enums;

namespace OmniAsset.Application.Services;

public interface IOrgEnrollmentService
{
    Task<OrgEnrollmentKeyStatusDto> GetOrgKeyStatusAsync(CancellationToken ct = default);
    Task<OrgEnrollmentKeyStatusDto> RotateOrgKeyAsync(CancellationToken ct = default);
    Task<OrgEnrollmentKeyStatusDto> UpdateOrgKeySettingsAsync(UpdateOrgEnrollmentKeySettingsRequest request, CancellationToken ct = default);
    Task<string> EnsureAndGetOrgKeyForPackagingAsync(CancellationToken ct = default);
    Task<string> EnsureAndGetOrgKeyForPublicPackagingAsync(string? organizationKey, CancellationToken ct = default);
    Task<AgentAutoEnrollResponse> AutoEnrollAsync(AgentAutoEnrollRequest request, CancellationToken ct = default);
    Task ApproveDeviceAsync(Guid deviceId, CancellationToken ct = default);
}

public class OrgEnrollmentService : IOrgEnrollmentService
{
    private const string ProtectorPurpose = "OmniAsset.OrgEnrollmentKey.v1";

    private static readonly HashSet<string> GenericSerials = new(StringComparer.OrdinalIgnoreCase)
    {
        "", "default string", "to be filled by o.e.m.", "none", "n/a", "unknown", "00000000", "system serial number"
    };

    private readonly IAppDbContext _db;
    private readonly ITenantContext _tenantContext;
    private readonly IAuditService _auditService;
    private readonly IOrgKeyProtector _protector;

    public OrgEnrollmentService(
        IAppDbContext db,
        ITenantContext tenantContext,
        IAuditService auditService,
        IOrgKeyProtector protector)
    {
        _db = db;
        _tenantContext = tenantContext;
        _auditService = auditService;
        _protector = protector;
    }

    private Guid RequireTenantId() =>
        _tenantContext.CurrentTenantId ?? throw new TenantIsolationException("Tenant context is required.");

    private void RequireAdminAccess()
    {
        if (_tenantContext.IsPlatformAdmin)
            throw new TenantIsolationException("Platform operators cannot manage tenant organization enrollment keys.");

        if (_tenantContext.CurrentTenantRole is not (TenantRole.TenantAdmin or TenantRole.ItManager))
            throw new TenantIsolationException("Only TenantAdmin or ITManager can manage organization enrollment keys.");
    }

    public async Task<OrgEnrollmentKeyStatusDto> GetOrgKeyStatusAsync(CancellationToken ct = default)
    {
        RequireAdminAccess();
        var tenantId = RequireTenantId();

        var settings = await _db.TenantSettings
            .FirstOrDefaultAsync(s => s.TenantId == tenantId, ct)
            ?? throw new NotFoundException(nameof(TenantSettings), tenantId);

        var count = await _db.Devices.CountAsync(d => d.TenantId == tenantId && !d.IsRevoked, ct);
        return MapStatus(settings, count);
    }

    public async Task<OrgEnrollmentKeyStatusDto> RotateOrgKeyAsync(CancellationToken ct = default)
    {
        RequireAdminAccess();
        var tenantId = RequireTenantId();

        var settings = await _db.TenantSettings
            .FirstOrDefaultAsync(s => s.TenantId == tenantId, ct)
            ?? throw new NotFoundException(nameof(TenantSettings), tenantId);

        GenerateAndAssignKey(settings);
        settings.OrgEnrollmentKeyEnabled = true;
        settings.UpdatedAtUtc = DateTime.UtcNow;

        await _db.SaveChangesAsync(ct);

        await _auditService.LogTenantActivityAsync(
            "OrgEnrollmentKeyRotated",
            nameof(TenantSettings),
            settings.Id.ToString(),
            null,
            new { keyPrefix = settings.OrgEnrollmentKeyPrefix, settings.AutoApproveOrgEnrollments });

        var count = await _db.Devices.CountAsync(d => d.TenantId == tenantId && !d.IsRevoked, ct);
        return MapStatus(settings, count);
    }

    public async Task<OrgEnrollmentKeyStatusDto> UpdateOrgKeySettingsAsync(UpdateOrgEnrollmentKeySettingsRequest request, CancellationToken ct = default)
    {
        RequireAdminAccess();
        var tenantId = RequireTenantId();

        if (request.MaxDevices.HasValue && request.MaxDevices.Value < 1)
            throw new ValidationException("MaxDevices must be at least 1.");

        var settings = await _db.TenantSettings
            .FirstOrDefaultAsync(s => s.TenantId == tenantId, ct)
            ?? throw new NotFoundException(nameof(TenantSettings), tenantId);

        settings.OrgEnrollmentKeyEnabled = request.Enabled;
        settings.AutoApproveOrgEnrollments = request.AutoApprove;
        settings.OrgEnrollmentKeyExpiresAtUtc = request.ExpiresAtUtc.HasValue
            ? DateTime.SpecifyKind(request.ExpiresAtUtc.Value, DateTimeKind.Utc)
            : null;
        settings.OrgEnrollmentKeyMaxDevices = request.MaxDevices;
        settings.UpdatedAtUtc = DateTime.UtcNow;

        await _db.SaveChangesAsync(ct);

        await _auditService.LogTenantActivityAsync(
            "OrgEnrollmentKeySettingsUpdated",
            nameof(TenantSettings),
            settings.Id.ToString(),
            null,
            new { settings.OrgEnrollmentKeyPrefix, settings.OrgEnrollmentKeyEnabled, settings.AutoApproveOrgEnrollments, settings.OrgEnrollmentKeyMaxDevices });

        var count = await _db.Devices.CountAsync(d => d.TenantId == tenantId && !d.IsRevoked, ct);
        return MapStatus(settings, count);
    }

    public async Task<string> EnsureAndGetOrgKeyForPackagingAsync(CancellationToken ct = default)
    {
        RequireAdminAccess();
        var tenantId = RequireTenantId();

        var settings = await _db.TenantSettings
            .FirstOrDefaultAsync(s => s.TenantId == tenantId, ct)
            ?? throw new NotFoundException(nameof(TenantSettings), tenantId);

        return await ResolveOrGenerateProtectedKeyAsync(settings, logAudit: true, ct);
    }

    public async Task<string> EnsureAndGetOrgKeyForPublicPackagingAsync(string? organizationKey, CancellationToken ct = default)
    {
        Tenant? tenant;
        if (string.IsNullOrWhiteSpace(organizationKey))
        {
            tenant = await _db.Tenants
                .AsNoTracking()
                .Where(t => t.Status == TenantStatus.Active)
                .OrderBy(t => t.CreatedAtUtc)
                .ThenBy(t => t.Id)
                .FirstOrDefaultAsync(ct);

            if (tenant == null)
                throw new NotFoundException("No active organization is configured for agent download.");
        }
        else
        {
            var normalizedKey = organizationKey.Trim().ToLowerInvariant();
            tenant = await _db.Tenants
                .AsNoTracking()
                .FirstOrDefaultAsync(t => t.TenantKey.ToLower() == normalizedKey, ct);

            if (tenant == null || tenant.Status != TenantStatus.Active)
                throw new NotFoundException("Invalid or inactive organization key.");
        }

        var settings = await _db.TenantSettings
            .IgnoreQueryFilters()
            .FirstOrDefaultAsync(s => s.TenantId == tenant.Id, ct);

        if (settings == null)
            throw new NotFoundException("Invalid or inactive organization key.");

        return await ResolveOrGenerateProtectedKeyAsync(settings, logAudit: false, ct);
    }

    private async Task<string> ResolveOrGenerateProtectedKeyAsync(TenantSettings settings, bool logAudit, CancellationToken ct)
    {
        if (!settings.OrgEnrollmentKeyEnabled)
            throw new ValidationException("Organization auto-enrollment key is disabled. Enable it before downloading a pre-configured package.");

        if (!string.IsNullOrWhiteSpace(settings.OrgEnrollmentKeyProtected))
        {
            try
            {
                return _protector.Unprotect(settings.OrgEnrollmentKeyProtected);
            }
            catch (CryptographicException)
            {
                // DataProtection ring changed; rotate cleanly
            }
        }

        var rawKey = GenerateAndAssignKey(settings);
        settings.UpdatedAtUtc = DateTime.UtcNow;
        await _db.SaveChangesAsync(ct);

        if (logAudit)
        {
            await _auditService.LogTenantActivityAsync(
                "OrgEnrollmentKeyGenerated",
                nameof(TenantSettings),
                settings.Id.ToString(),
                null,
                new { keyPrefix = settings.OrgEnrollmentKeyPrefix });
        }

        return rawKey;
    }

    public async Task<AgentAutoEnrollResponse> AutoEnrollAsync(AgentAutoEnrollRequest request, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(request.OrgEnrollmentKey))
            throw new UnauthorizedException("Organization enrollment key is required.");

        if (string.IsNullOrWhiteSpace(request.Hostname))
            throw new ValidationException("Hostname is required.");

        var rawKey = request.OrgEnrollmentKey.Trim();
        var candidateHash = ComputeSha256(rawKey);

        var settings = await _db.TenantSettings
            .IgnoreQueryFilters()
            .Include(s => s.Tenant)
                .ThenInclude(t => t.Features)
            .FirstOrDefaultAsync(s => s.OrgEnrollmentKeyHash == candidateHash, ct);

        if (settings == null || string.IsNullOrEmpty(settings.OrgEnrollmentKeyHash))
            throw new UnauthorizedException("Invalid organization enrollment key.");

        var expectedBytes = Encoding.UTF8.GetBytes(settings.OrgEnrollmentKeyHash);
        var actualBytes = Encoding.UTF8.GetBytes(candidateHash);
        if (!CryptographicOperations.FixedTimeEquals(expectedBytes, actualBytes))
            throw new UnauthorizedException("Invalid organization enrollment key.");

        if (!settings.OrgEnrollmentKeyEnabled)
            throw new UnauthorizedException("Organization enrollment key is disabled.");

        if (settings.OrgEnrollmentKeyExpiresAtUtc.HasValue && settings.OrgEnrollmentKeyExpiresAtUtc.Value < DateTime.UtcNow)
            throw new UnauthorizedException("Organization enrollment key has expired.");

        if (settings.Tenant == null || settings.Tenant.Status != TenantStatus.Active)
            throw new UnauthorizedException("Tenant organization is suspended or inactive.");

        var tenantId = settings.TenantId;
        var serial = request.SystemSerialNumber?.Trim() ?? string.Empty;
        var hasValidSerial = !GenericSerials.Contains(serial);

        Device? existingDevice = null;
        if (hasValidSerial)
        {
            existingDevice = await _db.Devices
                .IgnoreQueryFilters()
                .Include(d => d.Credential)
                .FirstOrDefaultAsync(d => d.TenantId == tenantId && d.SystemSerialNumber == serial, ct);
        }

        if (existingDevice != null && existingDevice.IsRevoked)
            throw new UnauthorizedException("This device has been revoked by an administrator and cannot auto-enroll.");

        if (existingDevice == null && settings.OrgEnrollmentKeyMaxDevices.HasValue)
        {
            var currentCount = await _db.Devices.IgnoreQueryFilters().CountAsync(d => d.TenantId == tenantId && !d.IsRevoked, ct);
            if (currentCount >= settings.OrgEnrollmentKeyMaxDevices.Value)
                throw new ConflictException("Organization device enrollment limit has been reached.");
        }

        var rawSecret = DeviceAndMonitoringServices.GenerateSecureToken(32);
        var (secretHash, salt) = DeviceAndMonitoringServices.HashSecret(rawSecret);
        var targetStatus = settings.AutoApproveOrgEnrollments ? DeviceStatus.Online : DeviceStatus.EnrollmentPending;
        var now = DateTime.UtcNow;

        var normalizedEmail = NormalizeAndValidateEmails(request.EmployeeEmail);
        var empName = ClampOptional(request.EmployeeName, 200);
        var empId = ClampOptional(request.EmployeeId ?? request.EmployeeCode, 100);
        var dept = ClampOptional(request.Department, 150);
        var office = ClampOptional(request.OfficeLocation, 200);
        var assetTag = ClampOptional(request.AssetTag, 100);
        var notes = ClampOptional(request.Notes, 1000);

        Device device;
        if (existingDevice != null)
        {
            device = existingDevice;
            device.Hostname = request.Hostname.Trim();
            device.OperatingSystem = request.OperatingSystem.Trim();
            device.OsVersion = request.OsVersion.Trim();
            device.OsBuild = request.OsBuild.Trim();
            device.Architecture = request.Architecture.Trim();
            device.CpuName = request.CpuName.Trim();
            device.CpuCores = request.CpuCores;
            device.LogicalProcessors = request.LogicalProcessors;
            device.TotalRamBytes = request.TotalRamBytes;
            device.TotalRamGb = Math.Round((double)request.TotalRamBytes / (1024 * 1024 * 1024), 2);
            device.DiskCapacityGb = request.DiskCapacityGb;
            device.DiskFreeSpaceGb = request.DiskFreeSpaceGb;
            device.DriveInventoryJson = request.Drives == null ? null : JsonSerializer.Serialize(request.Drives);
            device.MemoryModuleInventoryJson = request.MemoryModules == null ? null : JsonSerializer.Serialize(request.MemoryModules);
            device.PrimaryIpAddress = request.PrimaryIpAddress.Trim();
            device.MacAddress = request.MacAddress.Trim();
            device.BiosVersion = request.BiosVersion?.Trim();
            device.AgentVersion = request.AgentVersion.Trim();
            device.Status = targetStatus;
            device.LastHeartbeatUtc = now;
            device.LastScanUtc = now;
            device.UpdatedAtUtc = now;

            if (empName != null) device.AssignedEmployeeName = empName;
            if (normalizedEmail != null) device.AssignedEmployeeEmail = normalizedEmail;
            if (empId != null) device.AssignedEmployeeId = empId;
            if (dept != null) device.Department = dept;
            if (office != null) device.OfficeLocation = office;
            if (assetTag != null) device.AssetTag = assetTag;
            if (notes != null) device.InstallNotes = notes;

            if (device.Credential != null)
            {
                device.Credential.SecretHash = secretHash;
                device.Credential.Salt = salt;
                device.Credential.IsRevoked = false;
                device.Credential.UpdatedAtUtc = now;
            }
            else
            {
                _db.DeviceCredentials.Add(new DeviceCredential
                {
                    Id = Guid.NewGuid(),
                    TenantId = tenantId,
                    DeviceId = device.Id,
                    SecretHash = secretHash,
                    Salt = salt,
                    IsRevoked = false,
                    CreatedAtUtc = now
                });
            }
        }
        else
        {
            device = new Device
            {
                Id = Guid.NewGuid(),
                TenantId = tenantId,
                Hostname = request.Hostname.Trim(),
                OperatingSystem = request.OperatingSystem.Trim(),
                OsVersion = request.OsVersion.Trim(),
                OsBuild = request.OsBuild.Trim(),
                Architecture = request.Architecture.Trim(),
                CpuName = request.CpuName.Trim(),
                CpuCores = request.CpuCores,
                LogicalProcessors = request.LogicalProcessors,
                TotalRamBytes = request.TotalRamBytes,
                TotalRamGb = Math.Round((double)request.TotalRamBytes / (1024 * 1024 * 1024), 2),
                DiskCapacityGb = request.DiskCapacityGb,
                DiskFreeSpaceGb = request.DiskFreeSpaceGb,
                DriveInventoryJson = request.Drives == null ? null : JsonSerializer.Serialize(request.Drives),
                MemoryModuleInventoryJson = request.MemoryModules == null ? null : JsonSerializer.Serialize(request.MemoryModules),
                PrimaryIpAddress = request.PrimaryIpAddress.Trim(),
                MacAddress = request.MacAddress.Trim(),
                SystemSerialNumber = serial,
                BiosVersion = request.BiosVersion?.Trim(),
                AgentVersion = request.AgentVersion.Trim(),
                Status = targetStatus,
                LastHeartbeatUtc = now,
                LastScanUtc = now,
                CreatedAtUtc = now,
                AssignedEmployeeName = empName,
                AssignedEmployeeEmail = normalizedEmail,
                AssignedEmployeeId = empId,
                Department = dept,
                OfficeLocation = office,
                AssetTag = assetTag,
                InstallNotes = notes
            };

            _db.Devices.Add(device);
            _db.DeviceCredentials.Add(new DeviceCredential
            {
                Id = Guid.NewGuid(),
                TenantId = tenantId,
                DeviceId = device.Id,
                SecretHash = secretHash,
                Salt = salt,
                IsRevoked = false,
                CreatedAtUtc = now
            });
        }

        await _db.SaveChangesAsync(ct);

        await _auditService.LogTenantActivityAsync(
            "AgentAutoEnrolled",
            nameof(Device),
            device.Id.ToString(),
            null,
            new { device.Hostname, keyPrefix = settings.OrgEnrollmentKeyPrefix, status = targetStatus.ToString(), reEnrolled = existingDevice != null });

        var heartbeatInterval = settings.HeartbeatIntervalSeconds > 0 ? settings.HeartbeatIntervalSeconds : 60;
        var locationInterval = Math.Max(5, settings.LocationPollingIntervalMinutes);
        var locationEnabled = settings.Tenant.Features?.EnableLocationTracking ?? true;

        return new AgentAutoEnrollResponse(
            DeviceId: device.Id,
            TenantId: tenantId,
            DeviceSecret: rawSecret,
            Status: settings.AutoApproveOrgEnrollments ? "Active" : "PendingApproval",
            HeartbeatIntervalSeconds: heartbeatInterval,
            LocationIntervalMinutes: locationInterval,
            LocationReportingEnabled: locationEnabled,
            AllowIpGeolocationFallback: settings.AllowIpGeolocationFallback
        );
    }

    public async Task ApproveDeviceAsync(Guid deviceId, CancellationToken ct = default)
    {
        RequireAdminAccess();
        var tenantId = RequireTenantId();

        var device = await _db.Devices
            .FirstOrDefaultAsync(d => d.Id == deviceId && d.TenantId == tenantId, ct)
            ?? throw new NotFoundException(nameof(Device), deviceId);

        if (device.IsRevoked)
            throw new ConflictException("Revoked devices must be reactivated rather than approved.");

        device.Status = DeviceStatus.Offline;
        device.UpdatedAtUtc = DateTime.UtcNow;
        await _db.SaveChangesAsync(ct);

        await _auditService.LogTenantActivityAsync(
            "DeviceEnrollmentApproved",
            nameof(Device),
            device.Id.ToString(),
            null,
            new { device.Hostname });
    }

    private string GenerateAndAssignKey(TenantSettings settings)
    {
        var raw = "oak_" + Convert.ToHexString(RandomNumberGenerator.GetBytes(24)).ToLowerInvariant();
        settings.OrgEnrollmentKeyHash = ComputeSha256(raw);
        settings.OrgEnrollmentKeyProtected = _protector.Protect(raw);
        settings.OrgEnrollmentKeyPrefix = raw[..10];
        return raw;
    }

    private static string ComputeSha256(string input) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(input))).ToLowerInvariant();

    private static string? ClampOptional(string? value, int maxLen)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        var trimmed = value.Trim();
        return trimmed.Length <= maxLen ? trimmed : trimmed[..maxLen];
    }

    public static string? NormalizeAndValidateEmails(string? rawEmails)
    {
        if (string.IsNullOrWhiteSpace(rawEmails))
            return null;

        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var valid = new List<string>();
        foreach (var part in rawEmails.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (string.IsNullOrWhiteSpace(part))
                continue;

            try
            {
                var addr = new System.Net.Mail.MailAddress(part);
                var atIndex = addr.Address.IndexOf('@');
                if (!string.Equals(addr.Address, part, StringComparison.OrdinalIgnoreCase)
                    || atIndex <= 0
                    || !addr.Address[(atIndex + 1)..].Contains('.'))
                {
                    throw new ValidationException($"Invalid employee email format: '{part}'.");
                }
            }
            catch (FormatException)
            {
                throw new ValidationException($"Invalid employee email format: '{part}'.");
            }

            if (seen.Add(part))
                valid.Add(part);
        }

        if (valid.Count == 0)
            return null;

        var joined = string.Join(", ", valid);
        if (joined.Length > 500)
            throw new ValidationException("Combined employee email list must not exceed 500 characters.");

        return joined;
    }

    private static OrgEnrollmentKeyStatusDto MapStatus(TenantSettings s, int enrolledCount) => new(
        HasKey: !string.IsNullOrEmpty(s.OrgEnrollmentKeyHash),
        Enabled: s.OrgEnrollmentKeyEnabled,
        KeyPrefix: s.OrgEnrollmentKeyPrefix,
        ExpiresAtUtc: s.OrgEnrollmentKeyExpiresAtUtc,
        AutoApprove: s.AutoApproveOrgEnrollments,
        MaxDevices: s.OrgEnrollmentKeyMaxDevices,
        EnrolledCount: enrolledCount
    );
}
