using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using OmniAsset.Application.Common;
using OmniAsset.Application.DTOs;
using OmniAsset.Domain.Entities;
using OmniAsset.Domain.Enums;

namespace OmniAsset.Application.Services;

public interface IDeviceService
{
    Task<List<DeviceDto>> GetDevicesAsync(string? search, DeviceStatus? status, int page, int pageSize);
    Task<int> GetDeviceCountAsync(string? search, DeviceStatus? status);
    Task<DeviceDetailDto> GetDeviceByIdAsync(Guid id);
    Task RevokeDeviceAsync(Guid id, string reason);
    Task ReactivateDeviceAsync(Guid id);
}

public interface IEnrollmentService
{
    Task<EnrollmentInvitationDto> CreateInvitationAsync(CreateEnrollmentInvitationRequest request);
    Task<List<EnrollmentInvitationDto>> GetInvitationsAsync();
    Task<AgentEnrollmentResponse> EnrollAgentAsync(AgentEnrollmentRequest request);
    Task<Device> ValidateDeviceCredentialsAsync(Guid deviceId, string deviceSecret);
    Task<TokenValidationResponse> ValidateTokenAsync(string token);
    Task<List<AuthorizedCompanyDto>> GetAuthorizedCompaniesAsync();
}

public interface IHeartbeatService
{
    Task<AgentHeartbeatResponse> ProcessHeartbeatAsync(Guid deviceId, string deviceSecret, AgentHeartbeatRequest request, string clientIp);
}

public class DeviceAndMonitoringServices : IDeviceService, IEnrollmentService, IHeartbeatService
{
    private readonly IAppDbContext _db;
    private readonly ITenantContext _tenantContext;
    private readonly IAuditService _auditService;

    public DeviceAndMonitoringServices(IAppDbContext db, ITenantContext tenantContext, IAuditService auditService)
    {
        _db = db;
        _tenantContext = tenantContext;
        _auditService = auditService;
    }

    private Guid RequireTenantId() =>
        _tenantContext.CurrentTenantId ?? throw new TenantIsolationException("Tenant context is required.");

    public static string GenerateSecureToken(int bytesLength = 32)
    {
        var bytes = RandomNumberGenerator.GetBytes(bytesLength);
        return Convert.ToHexString(bytes).ToLowerInvariant();
    }

    public static (string Hash, string Salt) HashSecret(string secret)
    {
        var saltBytes = RandomNumberGenerator.GetBytes(16);
        var salt = Convert.ToBase64String(saltBytes);
        var hashBytes = Rfc2898DeriveBytes.Pbkdf2(secret, saltBytes, 100_000, HashAlgorithmName.SHA256, 32);
        var hash = Convert.ToBase64String(hashBytes);
        return (hash, salt);
    }

    public static bool VerifySecret(string secret, string hash, string salt)
    {
        try
        {
            var saltBytes = Convert.FromBase64String(salt);
            var hashBytes = Rfc2898DeriveBytes.Pbkdf2(secret, saltBytes, 100_000, HashAlgorithmName.SHA256, 32);
            var computed = Convert.ToBase64String(hashBytes);
            return CryptographicOperations.FixedTimeEquals(
                Encoding.UTF8.GetBytes(computed),
                Encoding.UTF8.GetBytes(hash)
            );
        }
        catch
        {
            return false;
        }
    }

    // --- IDeviceService Implementation ---

    public async Task<List<DeviceDto>> GetDevicesAsync(string? search, DeviceStatus? status, int page, int pageSize)
    {
        var tenantId = RequireTenantId();
        var now = DateTime.UtcNow;
        var query = _db.Devices
            .Include(d => d.Asset)
                .ThenInclude(a => a!.Employee)
                    .ThenInclude(e => e!.Department)
            .Where(d => d.TenantId == tenantId);

        if (!string.IsNullOrWhiteSpace(search))
        {
            var s = search.Trim().ToLower();
            query = query.Where(d => d.Hostname.ToLower().Contains(s)
                                  || d.PrimaryIpAddress.Contains(s)
                                  || d.MacAddress.ToLower().Contains(s)
                                  || d.SystemSerialNumber.ToLower().Contains(s)
                                  || (d.AssignedEmployeeName != null && d.AssignedEmployeeName.ToLower().Contains(s))
                                  || (d.AssignedEmployeeEmail != null && d.AssignedEmployeeEmail.ToLower().Contains(s))
                                  || (d.Department != null && d.Department.ToLower().Contains(s))
                                  || (d.AssetTag != null && d.AssetTag.ToLower().Contains(s))
                                  || (d.Asset != null && d.Asset.AssetId.ToLower().Contains(s)));
        }

        query = ApplyStatusFilter(query, status, now);

        var list = await query
            .OrderByDescending(d => d.LastHeartbeatUtc ?? d.CreatedAtUtc)
            .Skip((Math.Max(1, page) - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync();

        return list.Select(d => new DeviceDto(
            d.Id,
            d.AssetId,
            d.Asset?.AssetId ?? d.AssetTag,
            d.Hostname,
            d.OperatingSystem,
            d.OsVersion,
            d.OsBuild,
            d.Architecture,
            d.CpuName,
            d.CpuCores,
            d.TotalRamGb,
            d.DiskCapacityGb,
            d.DiskFreeSpaceGb,
            d.PrimaryIpAddress,
            d.MacAddress,
            d.SystemSerialNumber,
            d.AgentVersion,
            GetEffectiveStatus(d, now),
            d.LastHeartbeatUtc,
            d.BootTimeUtc,
            d.IsRevoked,
            d.Asset?.Employee?.FullName ?? d.AssignedEmployeeName,
            d.AssignedEmployeeEmail,
            ParseEmails(d.AssignedEmployeeEmail),
            d.Asset?.Employee?.EmployeeCode ?? d.AssignedEmployeeId,
            d.Asset?.Employee?.Department?.Name ?? d.Department,
            d.Asset?.Employee?.OfficeLocation ?? d.OfficeLocation,
            d.InstallNotes
        )).ToList();
    }

    public async Task<int> GetDeviceCountAsync(string? search, DeviceStatus? status)
    {
        var tenantId = RequireTenantId();
        var query = _db.Devices.Where(d => d.TenantId == tenantId);

        if (!string.IsNullOrWhiteSpace(search))
        {
            var s = search.Trim().ToLower();
            query = query.Where(d => d.Hostname.ToLower().Contains(s)
                                  || d.PrimaryIpAddress.Contains(s)
                                  || d.MacAddress.ToLower().Contains(s)
                                  || d.SystemSerialNumber.ToLower().Contains(s));
        }

        query = ApplyStatusFilter(query, status, DateTime.UtcNow);

        return await query.CountAsync();
    }

    public async Task<DeviceDetailDto> GetDeviceByIdAsync(Guid id)
    {
        var tenantId = RequireTenantId();
        var d = await _db.Devices
            .Include(x => x.Asset)
                .ThenInclude(a => a!.Employee)
                    .ThenInclude(e => e!.Department)
            .Include(x => x.Heartbeats.OrderByDescending(h => h.TimestampUtc).Take(10))
            .Include(x => x.Locations.OrderByDescending(l => l.TimestampUtc).Take(1))
            .FirstOrDefaultAsync(x => x.Id == id && x.TenantId == tenantId);

        if (d == null)
            throw new NotFoundException(nameof(Device), id);

        var latestLoc = d.Locations.FirstOrDefault();
        DeviceLocationDto? locDto = latestLoc == null ? null : new DeviceLocationDto(
            latestLoc.Id, latestLoc.DeviceId, latestLoc.TimestampUtc, latestLoc.ReceivedAtUtc,
            latestLoc.Latitude, latestLoc.Longitude, latestLoc.AccuracyMeters, latestLoc.Provider,
            latestLoc.IsApproximate, latestLoc.City, latestLoc.Country
        );

        var heartbeats = d.Heartbeats.Select(h => new DeviceHeartbeatDto(
            h.TimestampUtc, h.CpuUsagePercent, h.RamUsagePercent, h.DiskUsagePercent,
            h.ActiveIpAddress, h.UptimeSeconds, h.Status
        )).ToList();

        return new DeviceDetailDto(
            d.Id, d.AssetId, d.Asset?.AssetId ?? d.AssetTag, d.Hostname, d.OperatingSystem,
            d.OsVersion, d.OsBuild, d.Architecture, d.CpuName, d.CpuCores,
            d.LogicalProcessors, d.TotalRamBytes, d.TotalRamGb, d.DiskCapacityGb,
            d.DiskFreeSpaceGb, d.PrimaryIpAddress, d.MacAddress, d.SystemSerialNumber,
            d.BiosVersion, d.AgentVersion, GetEffectiveStatus(d, DateTime.UtcNow), d.LastHeartbeatUtc, d.LastScanUtc,
            d.BootTimeUtc, d.IsRevoked, locDto, heartbeats,
            DeserializeInventory<DeviceDriveDto>(d.DriveInventoryJson),
            DeserializeInventory<DeviceMemoryModuleDto>(d.MemoryModuleInventoryJson),
            d.Asset?.Employee?.FullName ?? d.AssignedEmployeeName,
            d.AssignedEmployeeEmail,
            ParseEmails(d.AssignedEmployeeEmail),
            d.Asset?.Employee?.EmployeeCode ?? d.AssignedEmployeeId,
            d.Asset?.Employee?.Department?.Name ?? d.Department,
            d.Asset?.Employee?.OfficeLocation ?? d.OfficeLocation,
            d.InstallNotes
        );
    }

    private static string[] ParseEmails(string? raw) =>
        string.IsNullOrWhiteSpace(raw)
            ? []
            : raw.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    private static List<T> DeserializeInventory<T>(string? inventoryJson) =>
        string.IsNullOrWhiteSpace(inventoryJson)
            ? []
            : JsonSerializer.Deserialize<List<T>>(inventoryJson) ?? [];

    private static void ValidateHardwareInventory(
        IReadOnlyCollection<DeviceDriveDto>? drives,
        IReadOnlyCollection<DeviceMemoryModuleDto>? memoryModules)
    {
        if (drives?.Count > 32
            || memoryModules?.Count > 128
            || drives?.Any(drive =>
                string.IsNullOrWhiteSpace(drive.DriveLetter)
                || string.IsNullOrWhiteSpace(drive.FileSystem)
                || drive.TotalBytes < 0
                || drive.FreeBytes < 0
                || drive.FreeBytes > drive.TotalBytes) == true
            || memoryModules?.Any(module =>
                module.CapacityBytes <= 0
                || module.SpeedMhz < 0) == true)
            throw new ValidationException("Endpoint inventory is invalid or exceeds supported collection limits.");
    }

    private static IQueryable<Device> ApplyStatusFilter(IQueryable<Device> query, DeviceStatus? status, DateTime now)
    {
        if (!status.HasValue)
            return query;

        var onlineSince = now.AddMinutes(-3);
        var staleBefore = now.AddMinutes(-10);

        return status.Value switch
        {
            DeviceStatus.Online => query.Where(device =>
                !device.IsRevoked && device.Status != DeviceStatus.Revoked
                && device.LastHeartbeatUtc.HasValue && device.LastHeartbeatUtc >= onlineSince),
            DeviceStatus.Offline => query.Where(device =>
                !device.IsRevoked && device.Status != DeviceStatus.Revoked
                && device.LastHeartbeatUtc.HasValue && device.LastHeartbeatUtc < onlineSince
                && device.LastHeartbeatUtc >= staleBefore),
            DeviceStatus.NeverSeen => query.Where(device =>
                !device.IsRevoked && device.Status != DeviceStatus.Revoked
                && (!device.LastHeartbeatUtc.HasValue || device.LastHeartbeatUtc < staleBefore)),
            DeviceStatus.Revoked => query.Where(device =>
                device.IsRevoked || device.Status == DeviceStatus.Revoked),
            _ => query.Where(device => device.Status == status.Value)
        };
    }

    private static DeviceStatus GetEffectiveStatus(Device device, DateTime now)
    {
        if (device.IsRevoked || device.Status == DeviceStatus.Revoked)
            return DeviceStatus.Revoked;
        if (!device.LastHeartbeatUtc.HasValue)
            return DeviceStatus.NeverSeen;

        var age = now - device.LastHeartbeatUtc.Value;
        if (age < TimeSpan.FromMinutes(3))
            return DeviceStatus.Online;
        if (age <= TimeSpan.FromMinutes(10))
            return DeviceStatus.Offline;
        return DeviceStatus.NeverSeen;
    }

    public async Task RevokeDeviceAsync(Guid id, string reason)
    {
        var tenantId = RequireTenantId();
        var device = await _db.Devices
            .Include(d => d.Credential)
            .FirstOrDefaultAsync(d => d.Id == id && d.TenantId == tenantId);

        if (device == null)
            throw new NotFoundException(nameof(Device), id);

        device.IsRevoked = true;
        device.RevokedAtUtc = DateTime.UtcNow;
        device.Status = DeviceStatus.Revoked;
        device.UpdatedAtUtc = DateTime.UtcNow;

        if (device.Credential != null)
        {
            device.Credential.IsRevoked = true;
            device.Credential.UpdatedAtUtc = DateTime.UtcNow;
        }

        await _db.SaveChangesAsync();

        await _auditService.LogTenantActivityAsync("RevokeDevice", nameof(Device), id.ToString(), null, new { reason });
    }

    public async Task ReactivateDeviceAsync(Guid id)
    {
        var tenantId = RequireTenantId();
        var device = await _db.Devices
            .Include(d => d.Credential)
            .FirstOrDefaultAsync(d => d.Id == id && d.TenantId == tenantId);

        if (device == null)
            throw new NotFoundException(nameof(Device), id);

        device.IsRevoked = false;
        device.RevokedAtUtc = null;
        device.Status = DeviceStatus.Offline;
        device.UpdatedAtUtc = DateTime.UtcNow;

        if (device.Credential != null)
        {
            device.Credential.IsRevoked = false;
            device.Credential.UpdatedAtUtc = DateTime.UtcNow;
        }

        await _db.SaveChangesAsync();

        await _auditService.LogTenantActivityAsync("ReactivateDevice", nameof(Device), id.ToString());
    }

    // --- IEnrollmentService Implementation ---

    public async Task<EnrollmentInvitationDto> CreateInvitationAsync(CreateEnrollmentInvitationRequest request)
    {
        var tenantId = RequireTenantId();

        if (request.AssetId.HasValue)
        {
            var asset = await _db.Assets.FirstOrDefaultAsync(a => a.Id == request.AssetId.Value && a.TenantId == tenantId);
            if (asset == null)
                throw new TenantIsolationException("Asset does not belong to current tenant.");
        }

        var token = GenerateSecureToken(24);
        var hours = request.ExpirationHours is > 0 and <= 720 ? request.ExpirationHours : 48;

        var invitation = new DeviceEnrollment
        {
            Id = Guid.NewGuid(),
            TenantId = tenantId,
            AssetId = request.AssetId,
            EnrollmentToken = token,
            ExpiresAtUtc = DateTime.UtcNow.AddHours(hours),
            Status = EnrollmentStatus.Pending,
            CreatedByUserId = _tenantContext.CurrentUserId ?? Guid.Empty,
            CreatedAtUtc = DateTime.UtcNow
        };

        _db.DeviceEnrollments.Add(invitation);
        await _db.SaveChangesAsync();

        string? assetTag = null;
        if (request.AssetId.HasValue)
        {
            var a = await _db.Assets.FindAsync(request.AssetId.Value);
            assetTag = a?.AssetId;
        }

        var cli = $"OmniAsset.Agent.exe enroll --server https://itam.example.com --token {token}";

        var maskedToken = token.Length > 6 ? $"{token[..6]}***" : "***";
        await _auditService.LogTenantActivityAsync("CreateEnrollmentInvitation", nameof(DeviceEnrollment), invitation.Id.ToString(), null, new { tokenPrefix = maskedToken, assetTag });

        return new EnrollmentInvitationDto(invitation.Id, token, request.AssetId, assetTag, invitation.ExpiresAtUtc, invitation.Status, cli);
    }

    public async Task<List<EnrollmentInvitationDto>> GetInvitationsAsync()
    {
        var tenantId = RequireTenantId();
        var list = await _db.DeviceEnrollments
            .Include(e => e.Asset)
            .Where(e => e.TenantId == tenantId)
            .OrderByDescending(e => e.CreatedAtUtc)
            .Take(50)
            .ToListAsync();

        return list.Select(i => new EnrollmentInvitationDto(
            i.Id,
            i.EnrollmentToken,
            i.AssetId,
            i.Asset?.AssetId,
            i.ExpiresAtUtc,
            i.Status,
            $"OmniAsset.Agent.exe enroll --server http://127.0.0.1:5117 --token {i.EnrollmentToken}"
        )).ToList();
    }

    public async Task<AgentEnrollmentResponse> EnrollAgentAsync(AgentEnrollmentRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.EnrollmentToken))
            throw new ValidationException("Enrollment token is required.");

        ValidateHardwareInventory(request.Drives, request.MemoryModules);

        var cleanToken = request.EnrollmentToken.Trim();
        var invitation = await _db.DeviceEnrollments
            .IgnoreQueryFilters()
            .Include(e => e.Asset)
            .FirstOrDefaultAsync(e => e.EnrollmentToken == cleanToken);

        if (invitation == null)
            throw new UnauthorizedException("Invalid or unrecognized enrollment token.");

        if (invitation.Status != EnrollmentStatus.Pending)
            throw new UnauthorizedException($"Enrollment token has already been {invitation.Status.ToString().ToLower()}.");

        if (invitation.ExpiresAtUtc < DateTime.UtcNow)
        {
            invitation.Status = EnrollmentStatus.Expired;
            await _db.SaveChangesAsync();
            throw new UnauthorizedException("Enrollment token has expired.");
        }

        var tenant = await _db.Tenants
            .IgnoreQueryFilters()
            .Include(t => t.Settings)
            .Include(t => t.Features)
            .FirstOrDefaultAsync(t => t.Id == invitation.TenantId);

        if (tenant == null || tenant.Status != TenantStatus.Active)
            throw new UnauthorizedException("Tenant is suspended or inactive.");

        var deviceId = Guid.NewGuid();
        var rawDeviceSecret = GenerateSecureToken(32);
        var (hash, salt) = HashSecret(rawDeviceSecret);

        var device = new Device
        {
            Id = deviceId,
            TenantId = invitation.TenantId,
            AssetId = invitation.AssetId,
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
            SystemSerialNumber = request.SystemSerialNumber.Trim(),
            BiosVersion = request.BiosVersion?.Trim(),
            AgentVersion = request.AgentVersion.Trim(),
            Status = DeviceStatus.Online,
            LastHeartbeatUtc = DateTime.UtcNow,
            LastScanUtc = DateTime.UtcNow,
            CreatedAtUtc = DateTime.UtcNow
        };

        var credential = new DeviceCredential
        {
            Id = Guid.NewGuid(),
            TenantId = invitation.TenantId,
            DeviceId = deviceId,
            SecretHash = hash,
            Salt = salt,
            IsRevoked = false,
            CreatedAtUtc = DateTime.UtcNow
        };

        string? registeredEmpName = null;
        string? registeredEmpCode = null;
        string? boundAssetTag = null;

        Asset? targetAsset = invitation.Asset;

        if (request.EmployeeDetails != null)
        {
            var empReq = request.EmployeeDetails;
            if (string.IsNullOrWhiteSpace(empReq.EmployeeCode))
                throw new ValidationException("Employee code is required.");
            if (string.IsNullOrWhiteSpace(empReq.FullName))
                throw new ValidationException("Employee full name is required.");
            if (string.IsNullOrWhiteSpace(empReq.OfficialEmail) || !empReq.OfficialEmail.Contains('@'))
                throw new ValidationException("A valid official work email is required.");
            if (string.IsNullOrWhiteSpace(empReq.MobileNumber))
                throw new ValidationException("Mobile phone number is required.");

            var cleanEmpCode = empReq.EmployeeCode.Trim();
            var cleanEmpEmail = empReq.OfficialEmail.Trim().ToLowerInvariant();
            var cleanEmpName = empReq.FullName.Trim();
            var cleanEmpPhone = empReq.MobileNumber.Trim();

            // Check if employee code already exists in this tenant
            var existingByCode = await _db.Employees
                .IgnoreQueryFilters()
                .Include(e => e.AssignedAssets)
                .FirstOrDefaultAsync(e => e.TenantId == invitation.TenantId && e.EmployeeCode == cleanEmpCode);

            var existingByEmail = await _db.Employees
                .IgnoreQueryFilters()
                .FirstOrDefaultAsync(e => e.TenantId == invitation.TenantId && e.OfficialEmail == cleanEmpEmail);

            Employee employee;

            if (existingByCode != null)
            {
                // If existing employee has a different official email, reject conflict
                if (!string.Equals(existingByCode.OfficialEmail, cleanEmpEmail, StringComparison.OrdinalIgnoreCase))
                {
                    throw new ConflictException($"Employee code '{cleanEmpCode}' is already registered with a different official email ({existingByCode.OfficialEmail}).");
                }

                existingByCode.FullName = cleanEmpName;
                existingByCode.PhoneNumber = cleanEmpPhone;
                existingByCode.UpdatedAtUtc = DateTime.UtcNow;
                employee = existingByCode;
            }
            else if (existingByEmail != null)
            {
                throw new ConflictException($"Official email '{cleanEmpEmail}' is already assigned to employee code '{existingByEmail.EmployeeCode}'.");
            }
            else
            {
                employee = new Employee
                {
                    Id = Guid.NewGuid(),
                    TenantId = invitation.TenantId,
                    EmployeeCode = cleanEmpCode,
                    FullName = cleanEmpName,
                    OfficialEmail = cleanEmpEmail,
                    PhoneNumber = cleanEmpPhone,
                    Designation = "Registered Custodian",
                    OfficeLocation = "Primary Office",
                    Status = EmploymentStatus.Active,
                    CreatedAtUtc = DateTime.UtcNow
                };
                _db.Employees.Add(employee);
            }

            registeredEmpName = employee.FullName;
            registeredEmpCode = employee.EmployeeCode;

            // Handle Asset linking and conflict checks
            if (!string.IsNullOrWhiteSpace(empReq.AssetId))
            {
                var assetInput = empReq.AssetId.Trim();
                var matchedAsset = await _db.Assets
                    .IgnoreQueryFilters()
                    .Include(a => a.Employee)
                    .FirstOrDefaultAsync(a => a.TenantId == invitation.TenantId &&
                                             (a.AssetId == assetInput || a.Id.ToString() == assetInput || a.NormalizedHostname == assetInput));

                if (matchedAsset == null)
                {
                    // Check if asset exists in ANY OTHER tenant to enforce strict isolation rejection
                    var otherTenantAsset = await _db.Assets
                        .IgnoreQueryFilters()
                        .FirstOrDefaultAsync(a => a.AssetId == assetInput || a.Id.ToString() == assetInput);

                    if (otherTenantAsset != null)
                        throw new TenantIsolationException($"Asset '{assetInput}' belongs to another tenant and cannot be accessed or assigned.");

                    throw new ValidationException($"Asset tag '{assetInput}' does not exist in this company catalog.");
                }

                // Check if already assigned to a DIFFERENT employee
                if (matchedAsset.EmployeeId.HasValue && matchedAsset.EmployeeId.Value != employee.Id)
                {
                    var currentCustodian = matchedAsset.Employee?.FullName ?? matchedAsset.EmployeeId.Value.ToString();
                    throw new ConflictException($"Asset '{matchedAsset.AssetId}' is currently assigned to '{currentCustodian}'. It must be returned in the admin portal before it can be assigned to another custodian.");
                }

                targetAsset = matchedAsset;
            }

            // Bind target asset to employee and device
            if (targetAsset != null)
            {
                targetAsset.EmployeeId = employee.Id;
                targetAsset.Status = AssetStatus.Assigned;
                targetAsset.DeviceId = deviceId;
                targetAsset.UpdatedAtUtc = DateTime.UtcNow;

                var history = new AssetAssignmentHistory
                {
                    Id = Guid.NewGuid(),
                    TenantId = invitation.TenantId,
                    AssetId = targetAsset.Id,
                    EmployeeId = employee.Id,
                    AssignedAtUtc = DateTime.UtcNow,
                    Remarks = $"Assigned automatically via endpoint agent registration wizard on {request.Hostname}"
                };
                _db.AssetAssignmentHistories.Add(history);

                boundAssetTag = targetAsset.AssetId;
                invitation.AssetId = targetAsset.Id;
                device.AssetId = targetAsset.Id;
            }

            await _auditService.LogTenantActivityAsync(
                "AgentEmployeeRegistration",
                nameof(Employee),
                employee.Id.ToString(),
                null,
                new { code = cleanEmpCode, name = cleanEmpName, email = cleanEmpEmail, hostname = request.Hostname, asset = boundAssetTag }
            );
        }
        else if (invitation.AssetId.HasValue && invitation.Asset != null)
        {
            invitation.Asset.DeviceId = deviceId;
            invitation.Asset.UpdatedAtUtc = DateTime.UtcNow;
            boundAssetTag = invitation.Asset.AssetId;
        }

        invitation.Status = EnrollmentStatus.Enrolled;
        invitation.UsedAtUtc = DateTime.UtcNow;
        invitation.EnrolledDeviceId = deviceId;

        _db.Devices.Add(device);
        _db.DeviceCredentials.Add(credential);
        await _db.SaveChangesAsync();

        int hbInterval = Math.Clamp(tenant.Settings?.HeartbeatIntervalSeconds ?? 60, 15, 3600);
        int locInterval = Math.Clamp(tenant.Settings?.LocationPollingIntervalMinutes ?? 5, 5, 1440);

        return new AgentEnrollmentResponse(
            deviceId,
            invitation.TenantId,
            rawDeviceSecret,
            hbInterval,
            locInterval,
            tenant.Features?.EnableLocationTracking ?? true,
            registeredEmpName,
            registeredEmpCode,
            boundAssetTag,
            tenant.Settings?.AllowIpGeolocationFallback ?? true
        );
    }

    public async Task<TokenValidationResponse> ValidateTokenAsync(string token)
    {
        if (string.IsNullOrWhiteSpace(token))
            return new TokenValidationResponse(false, null, null, null, null, null, "Enrollment token is required.");

        var cleanToken = token.Trim();
        var invitation = await _db.DeviceEnrollments
            .IgnoreQueryFilters()
            .Include(e => e.Asset)
            .FirstOrDefaultAsync(e => e.EnrollmentToken == cleanToken);

        if (invitation == null)
            return new TokenValidationResponse(false, null, null, null, null, null, "Invalid or unrecognized enrollment token.");

        if (invitation.Status != EnrollmentStatus.Pending)
            return new TokenValidationResponse(false, null, null, null, null, null, $"Enrollment token has already been {invitation.Status.ToString().ToLower()}.");

        if (invitation.ExpiresAtUtc < DateTime.UtcNow)
            return new TokenValidationResponse(false, null, null, null, null, null, "Enrollment token has expired.");

        var tenant = await _db.Tenants
            .IgnoreQueryFilters()
            .FirstOrDefaultAsync(t => t.Id == invitation.TenantId);

        if (tenant == null || tenant.Status != TenantStatus.Active)
            return new TokenValidationResponse(false, null, null, null, null, null, "The company associated with this token is suspended or inactive.");

        return new TokenValidationResponse(
            IsValid: true,
            TenantId: tenant.Id,
            TenantName: tenant.Name,
            TenantDisplayName: tenant.DisplayName,
            TenantKey: tenant.TenantKey,
            ExpectedAssetTag: invitation.Asset?.AssetId,
            ErrorMessage: null
        );
    }

    public async Task<List<AuthorizedCompanyDto>> GetAuthorizedCompaniesAsync()
    {
        return await _db.Tenants
            .IgnoreQueryFilters()
            .Where(t => t.Status == TenantStatus.Active)
            .OrderBy(t => t.DisplayName)
            .Select(t => new AuthorizedCompanyDto(t.Id, t.TenantKey, t.Name, t.DisplayName))
            .ToListAsync();
    }

    public async Task<Device> ValidateDeviceCredentialsAsync(Guid deviceId, string deviceSecret)
    {
        var device = await _db.Devices
            .IgnoreQueryFilters()
            .Include(d => d.Credential)
            .FirstOrDefaultAsync(d => d.Id == deviceId);

        if (device == null || device.IsRevoked)
            throw new UnauthorizedException("Device not found or has been revoked.");

        if (device.Credential == null || device.Credential.IsRevoked)
            throw new UnauthorizedException("Device credentials have been invalidated.");

        if (!VerifySecret(deviceSecret, device.Credential.SecretHash, device.Credential.Salt))
            throw new UnauthorizedException("Invalid device secret.");

        // Check if tenant is active
        var tenant = await _db.Tenants
            .IgnoreQueryFilters()
            .FirstOrDefaultAsync(t => t.Id == device.TenantId);
        if (tenant == null || tenant.Status != TenantStatus.Active)
            throw new UnauthorizedException("Device tenant is inactive or suspended.");

        device.Credential.LastUsedAtUtc = DateTime.UtcNow;
        return device;
    }

    // --- IHeartbeatService Implementation ---

    public async Task<AgentHeartbeatResponse> ProcessHeartbeatAsync(Guid deviceId, string deviceSecret, AgentHeartbeatRequest request, string clientIp)
    {
        var device = await ValidateDeviceCredentialsAsync(deviceId, deviceSecret);
        var settings = await _db.TenantSettings
            .IgnoreQueryFilters()
            .FirstOrDefaultAsync(item => item.TenantId == device.TenantId);
        var features = await _db.FeatureSettings
            .IgnoreQueryFilters()
            .FirstOrDefaultAsync(item => item.TenantId == device.TenantId);

        device.LastHeartbeatUtc = DateTime.UtcNow;
        device.Status = DeviceStatus.Online;
        device.PrimaryIpAddress = string.IsNullOrWhiteSpace(request.ActiveIpAddress) ? clientIp : request.ActiveIpAddress;
        device.UpdatedAtUtc = DateTime.UtcNow;

        if (request.Inventory is { } inventory)
        {
            if (string.IsNullOrWhiteSpace(inventory.Hostname)
                || string.IsNullOrWhiteSpace(inventory.OperatingSystem)
                || string.IsNullOrWhiteSpace(inventory.OsVersion)
                || string.IsNullOrWhiteSpace(inventory.OsBuild)
                || string.IsNullOrWhiteSpace(inventory.Architecture)
                || string.IsNullOrWhiteSpace(inventory.CpuName)
                || string.IsNullOrWhiteSpace(inventory.AgentVersion)
                || inventory.CpuCores < 0
                || inventory.LogicalProcessors < 0
                || inventory.TotalRamBytes < 0
                || inventory.DiskCapacityGb < 0
                || inventory.DiskFreeSpaceGb < 0)
                throw new ValidationException("Endpoint inventory contains invalid required fields.");
            ValidateHardwareInventory(inventory.Drives, inventory.MemoryModules);

            device.Hostname = inventory.Hostname.Trim();
            device.OperatingSystem = inventory.OperatingSystem.Trim();
            device.OsVersion = inventory.OsVersion.Trim();
            device.OsBuild = inventory.OsBuild.Trim();
            device.Architecture = inventory.Architecture.Trim();
            device.CpuName = inventory.CpuName.Trim();
            device.CpuCores = inventory.CpuCores;
            device.LogicalProcessors = inventory.LogicalProcessors;
            device.TotalRamBytes = inventory.TotalRamBytes;
            device.TotalRamGb = Math.Round((double)inventory.TotalRamBytes / (1024 * 1024 * 1024), 2);
            device.DiskCapacityGb = inventory.DiskCapacityGb;
            device.DiskFreeSpaceGb = inventory.DiskFreeSpaceGb;
            device.PrimaryIpAddress = string.IsNullOrWhiteSpace(inventory.PrimaryIpAddress)
                ? device.PrimaryIpAddress
                : inventory.PrimaryIpAddress.Trim();
            device.MacAddress = inventory.MacAddress.Trim();
            device.SystemSerialNumber = inventory.SystemSerialNumber.Trim();
            device.BiosVersion = inventory.BiosVersion?.Trim();
            device.AgentVersion = inventory.AgentVersion.Trim();
            device.BootTimeUtc = inventory.BootTimeUtc;
            device.DriveInventoryJson = JsonSerializer.Serialize(inventory.Drives ?? []);
            device.MemoryModuleInventoryJson = JsonSerializer.Serialize(inventory.MemoryModules ?? []);
            device.LastScanUtc = DateTime.UtcNow;
        }

        var heartbeat = new DeviceHeartbeat
        {
            Id = Guid.NewGuid(),
            TenantId = device.TenantId,
            DeviceId = device.Id,
            TimestampUtc = request.TimestampUtc == default ? DateTime.UtcNow : request.TimestampUtc,
            CpuUsagePercent = request.CpuUsagePercent,
            RamUsagePercent = request.RamUsagePercent,
            DiskUsagePercent = request.DiskUsagePercent,
            ActiveIpAddress = device.PrimaryIpAddress,
            UptimeSeconds = request.UptimeSeconds,
            Status = DeviceStatus.Online,
            CreatedAtUtc = DateTime.UtcNow
        };
        _db.DeviceHeartbeats.Add(heartbeat);

        // Process location if provided
        var location = request.Location;
        var isSupportedLocationProvider = location?.Provider == LocationProvider.WindowsLocationApi
            || (location?.Provider == LocationProvider.IpGeolocationFallback
                && (settings?.AllowIpGeolocationFallback ?? true));
        if ((features?.EnableLocationTracking ?? true)
            && location != null
            && isSupportedLocationProvider
            && double.IsFinite(location.Latitude)
            && double.IsFinite(location.Longitude)
            && location.Latitude is >= -90 and <= 90
            && location.Longitude is >= -180 and <= 180)
        {
            var loc = new DeviceLocation
            {
                Id = Guid.NewGuid(),
                TenantId = device.TenantId,
                DeviceId = device.Id,
                TimestampUtc = location.TimestampUtc == default ? DateTime.UtcNow : location.TimestampUtc,
                ReceivedAtUtc = DateTime.UtcNow,
                Latitude = location.Latitude,
                Longitude = location.Longitude,
                AccuracyMeters = location.AccuracyMeters,
                Provider = location.Provider,
                IsApproximate = location.Provider == LocationProvider.IpGeolocationFallback,
                IpAddress = clientIp,
                City = location.City,
                Country = location.Country,
                CreatedAtUtc = DateTime.UtcNow
            };
            _db.DeviceLocations.Add(loc);
        }

        await _db.SaveChangesAsync();
        int nextInterval = Math.Clamp(settings?.HeartbeatIntervalSeconds ?? 60, 15, 3600);
        int nextLocationInterval = Math.Clamp(settings?.LocationPollingIntervalMinutes ?? 5, 5, 1440);

        return new AgentHeartbeatResponse(
            true,
            "Heartbeat accepted.",
            nextInterval,
            false,
            nextLocationInterval,
            features?.EnableLocationTracking ?? true,
            settings?.AllowIpGeolocationFallback ?? true
        );
    }
}
