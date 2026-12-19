using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using OmniAsset.Application.Common;
using OmniAsset.Application.DTOs;
using OmniAsset.Domain.Entities;
using OmniAsset.Domain.Enums;

namespace OmniAsset.Application.Services;

public interface IWallpaperModuleService
{
    // Admin: Wallpaper Templates
    Task<List<WallpaperTemplateDto>> GetWallpaperTemplatesAsync(CancellationToken ct = default);
    Task<WallpaperTemplateDto> CreateWallpaperTemplateAsync(CreateWallpaperTemplateInput input, CancellationToken ct = default);
    Task<WallpaperTemplateDto> UpdateWallpaperTemplateAsync(Guid id, UpdateWallpaperTemplateInput input, CancellationToken ct = default);
    Task DeleteWallpaperTemplateAsync(Guid id, CancellationToken ct = default);
    Task<(Stream Stream, string ContentType, string FileName)> OpenTemplatePreviewAsync(Guid id, string kind, CancellationToken ct = default);

    // Admin: Screen Lock Templates
    Task<List<ScreenLockTemplateDto>> GetScreenLockTemplatesAsync(CancellationToken ct = default);
    Task<ScreenLockTemplateDto> CreateScreenLockTemplateAsync(CreateScreenLockTemplateRequest request, CancellationToken ct = default);
    Task<ScreenLockTemplateDto> UpdateScreenLockTemplateAsync(Guid id, UpdateScreenLockTemplateRequest request, CancellationToken ct = default);
    Task DeleteScreenLockTemplateAsync(Guid id, CancellationToken ct = default);

    // Admin: Rules & Device Status
    Task<List<DeviceConfigurationRuleDto>> GetRulesAsync(ConfigurationRuleType? ruleType, ConfigurationTargetType? targetType, CancellationToken ct = default);
    Task<DeviceConfigurationRuleDto> ApplyRuleAsync(ApplyConfigurationRuleRequest request, CancellationToken ct = default);
    Task RemoveRuleAsync(Guid ruleId, CancellationToken ct = default);
    Task ResetDeviceAsync(Guid deviceId, ResetDevicePolicyRequest request, CancellationToken ct = default);
    Task RepushDeviceAsync(Guid deviceId, CancellationToken ct = default);
    Task<PagedDevicePolicyStatusResult> GetDeviceStatusesAsync(string? search, Guid? departmentId, Guid? deviceId, int page, int pageSize, CancellationToken ct = default);
    Task<List<DepartmentLookupDto>> GetDepartmentsAsync(CancellationToken ct = default);

    // Agent Endpoints
    Task<AgentEffectivePolicyResponse?> GetEffectivePolicyForDeviceAsync(Device device, CancellationToken ct = default);
    Task<(Stream Stream, string ContentType, string FileName)> OpenTemplateDownloadForDeviceAsync(Device device, Guid templateId, string kind, CancellationToken ct = default);
    Task<WallpaperStatusBroadcastDto> ReportDeviceStatusAsync(Device device, AgentWallpaperStatusReportRequest request, CancellationToken ct = default);
}

public class WallpaperModuleService : IWallpaperModuleService
{
    private readonly IAppDbContext _db;
    private readonly ITenantContext _tenantContext;
    private readonly IWallpaperStorageService _storage;
    private readonly IAuditService _auditService;

    public WallpaperModuleService(
        IAppDbContext db,
        ITenantContext tenantContext,
        IWallpaperStorageService storage,
        IAuditService auditService)
    {
        _db = db;
        _tenantContext = tenantContext;
        _storage = storage;
        _auditService = auditService;
    }

    private Guid RequireTenantId() =>
        _tenantContext.CurrentTenantId ?? throw new TenantIsolationException("Tenant context is required.");

    private Guid RequireUserId() =>
        _tenantContext.CurrentUserId ?? throw new UnauthorizedException("User identity is required.");

    private void RequireReadAccess()
    {
        if (_tenantContext.IsPlatformAdmin)
            throw new TenantIsolationException("Platform operators must use tenant-scoped credentials to view tenant wallpaper policies.");

        var role = _tenantContext.CurrentTenantRole;
        if (role is not (TenantRole.TenantAdmin or TenantRole.ItManager or TenantRole.Viewer))
            throw new TenantIsolationException("You do not have permission to view Wallpapers & Screen Lock policies.");
    }

    private void RequireWriteAccess()
    {
        if (_tenantContext.IsPlatformAdmin)
            throw new TenantIsolationException("Platform operators cannot mutate tenant wallpaper or screen lock policies.");

        var role = _tenantContext.CurrentTenantRole;
        if (role is not (TenantRole.TenantAdmin or TenantRole.ItManager))
            throw new TenantIsolationException("Only TenantAdmin or ITManager can modify Wallpapers & Screen Lock policies.");
    }

    public async Task<List<WallpaperTemplateDto>> GetWallpaperTemplatesAsync(CancellationToken ct = default)
    {
        RequireReadAccess();
        var tenantId = RequireTenantId();

        var templates = await _db.WallpaperTemplates
            .AsNoTracking()
            .Where(t => t.TenantId == tenantId && !t.IsDeleted)
            .OrderByDescending(t => t.CreatedAtUtc)
            .ToListAsync(ct);

        var activeRules = await _db.DeviceConfigurationRules
            .AsNoTracking()
            .Where(r => r.TenantId == tenantId && r.IsActive && r.RuleType == ConfigurationRuleType.Wallpaper && r.WallpaperTemplateId != null)
            .ToListAsync(ct);

        return templates.Select(t =>
        {
            var matching = activeRules.Where(r => r.WallpaperTemplateId == t.Id).ToList();
            return MapWallpaperDto(t, matching);
        }).ToList();
    }

    public async Task<WallpaperTemplateDto> CreateWallpaperTemplateAsync(CreateWallpaperTemplateInput input, CancellationToken ct = default)
    {
        RequireWriteAccess();
        var tenantId = RequireTenantId();
        var userId = RequireUserId();

        if (string.IsNullOrWhiteSpace(input.Name))
            throw new ValidationException("Template name is required.");

        var templateId = Guid.NewGuid();
        var desktopStored = await _storage.SaveValidatedImageAsync(
            tenantId, templateId, "desktop", input.DesktopFileName, input.DesktopContentType, input.DesktopStream, ct);

        StoredWallpaperImageResult? lockStored = null;
        if (!input.UseDesktopImageForLockScreen && input.LockScreenStream != null && !string.IsNullOrWhiteSpace(input.LockScreenFileName))
        {
            lockStored = await _storage.SaveValidatedImageAsync(
                tenantId, templateId, "lockscreen", input.LockScreenFileName, input.LockScreenContentType, input.LockScreenStream, ct);
        }

        var template = new WallpaperTemplate
        {
            Id = templateId,
            TenantId = tenantId,
            Name = input.Name.Trim(),
            Description = input.Description?.Trim(),
            DesktopFileName = desktopStored.FileName,
            DesktopStoragePath = desktopStored.StoragePath,
            DesktopContentType = desktopStored.ContentType,
            DesktopFileSizeBytes = desktopStored.FileSizeBytes,
            DesktopSha256Hash = desktopStored.Sha256Hash,
            DesktopWidth = desktopStored.Width,
            DesktopHeight = desktopStored.Height,
            WallpaperStyle = input.WallpaperStyle,
            LockScreenFileName = lockStored?.FileName,
            LockScreenStoragePath = lockStored?.StoragePath,
            LockScreenContentType = lockStored?.ContentType,
            LockScreenFileSizeBytes = lockStored?.FileSizeBytes,
            LockScreenSha256Hash = lockStored?.Sha256Hash,
            LockScreenWidth = lockStored?.Width,
            LockScreenHeight = lockStored?.Height,
            UseDesktopImageForLockScreen = input.UseDesktopImageForLockScreen,
            IsActive = true,
            IsDeleted = false,
            CreatedByUserId = userId,
            CreatedAtUtc = DateTime.UtcNow
        };

        _db.WallpaperTemplates.Add(template);

        var createdRules = new List<DeviceConfigurationRule>();
        if (input.ApplyToAllDevices)
        {
            await DeactivateExistingRulesAsync(tenantId, ConfigurationRuleType.Wallpaper, ConfigurationTargetType.AllTenantDevices, null, null, ct);
            await DeactivateResetRulesAsync(tenantId, ConfigurationRuleType.Wallpaper, ct);
            var rule = new DeviceConfigurationRule
            {
                Id = Guid.NewGuid(),
                TenantId = tenantId,
                RuleType = ConfigurationRuleType.Wallpaper,
                TargetType = ConfigurationTargetType.AllTenantDevices,
                WallpaperTemplateId = template.Id,
                ScheduledAtUtc = NormalizeUtc(input.ScheduledAtUtc),
                IsActive = true,
                CreatedByUserId = userId,
                CreatedAtUtc = DateTime.UtcNow
            };
            _db.DeviceConfigurationRules.Add(rule);
            createdRules.Add(rule);
            await MarkAffectedDeviceStatusesPendingAsync(tenantId, ConfigurationRuleType.Wallpaper, ConfigurationTargetType.AllTenantDevices, null, null, ct);
        }

        await _db.SaveChangesAsync(ct);

        await _auditService.LogTenantActivityAsync(
            "WallpaperTemplateCreated",
            nameof(WallpaperTemplate),
            template.Id.ToString(),
            null,
            new { template.Name, template.WallpaperStyle, input.ApplyToAllDevices, template.DesktopSha256Hash });

        return MapWallpaperDto(template, createdRules);
    }

    public async Task<WallpaperTemplateDto> UpdateWallpaperTemplateAsync(Guid id, UpdateWallpaperTemplateInput input, CancellationToken ct = default)
    {
        RequireWriteAccess();
        var tenantId = RequireTenantId();

        var template = await _db.WallpaperTemplates
            .FirstOrDefaultAsync(t => t.Id == id && t.TenantId == tenantId && !t.IsDeleted, ct)
            ?? throw new NotFoundException(nameof(WallpaperTemplate), id);

        if (string.IsNullOrWhiteSpace(input.Name))
            throw new ValidationException("Template name is required.");

        if (input.DesktopStream != null && !string.IsNullOrWhiteSpace(input.DesktopFileName))
        {
            var oldPath = template.DesktopStoragePath;
            var desktopStored = await _storage.SaveValidatedImageAsync(
                tenantId, template.Id, "desktop", input.DesktopFileName, input.DesktopContentType, input.DesktopStream, ct);
            template.DesktopFileName = desktopStored.FileName;
            template.DesktopStoragePath = desktopStored.StoragePath;
            template.DesktopContentType = desktopStored.ContentType;
            template.DesktopFileSizeBytes = desktopStored.FileSizeBytes;
            template.DesktopSha256Hash = desktopStored.Sha256Hash;
            template.DesktopWidth = desktopStored.Width;
            template.DesktopHeight = desktopStored.Height;
            if (!string.Equals(oldPath, desktopStored.StoragePath, StringComparison.OrdinalIgnoreCase))
                await _storage.DeleteIfExistsAsync(oldPath, ct);
        }

        if (input.RemoveLockScreenImage || input.UseDesktopImageForLockScreen)
        {
            await _storage.DeleteIfExistsAsync(template.LockScreenStoragePath, ct);
            template.LockScreenFileName = null;
            template.LockScreenStoragePath = null;
            template.LockScreenContentType = null;
            template.LockScreenFileSizeBytes = null;
            template.LockScreenSha256Hash = null;
            template.LockScreenWidth = null;
            template.LockScreenHeight = null;
        }
        else if (input.LockScreenStream != null && !string.IsNullOrWhiteSpace(input.LockScreenFileName))
        {
            var oldLockPath = template.LockScreenStoragePath;
            var lockStored = await _storage.SaveValidatedImageAsync(
                tenantId, template.Id, "lockscreen", input.LockScreenFileName, input.LockScreenContentType, input.LockScreenStream, ct);
            template.LockScreenFileName = lockStored.FileName;
            template.LockScreenStoragePath = lockStored.StoragePath;
            template.LockScreenContentType = lockStored.ContentType;
            template.LockScreenFileSizeBytes = lockStored.FileSizeBytes;
            template.LockScreenSha256Hash = lockStored.Sha256Hash;
            template.LockScreenWidth = lockStored.Width;
            template.LockScreenHeight = lockStored.Height;
            if (!string.Equals(oldLockPath, lockStored.StoragePath, StringComparison.OrdinalIgnoreCase))
                await _storage.DeleteIfExistsAsync(oldLockPath, ct);
        }

        template.Name = input.Name.Trim();
        template.Description = input.Description?.Trim();
        template.WallpaperStyle = input.WallpaperStyle;
        template.UseDesktopImageForLockScreen = input.UseDesktopImageForLockScreen;
        template.IsActive = input.IsActive;
        template.UpdatedAtUtc = DateTime.UtcNow;

        await MarkTemplateDeviceStatusesPendingAsync(tenantId, ConfigurationRuleType.Wallpaper, template.Id, ct);
        await _db.SaveChangesAsync(ct);

        await _auditService.LogTenantActivityAsync(
            "WallpaperTemplateUpdated",
            nameof(WallpaperTemplate),
            template.Id.ToString(),
            null,
            new { template.Name, template.WallpaperStyle, template.IsActive });

        var rules = await _db.DeviceConfigurationRules
            .AsNoTracking()
            .Where(r => r.TenantId == tenantId && r.IsActive && r.WallpaperTemplateId == template.Id)
            .ToListAsync(ct);

        return MapWallpaperDto(template, rules);
    }

    public async Task DeleteWallpaperTemplateAsync(Guid id, CancellationToken ct = default)
    {
        RequireWriteAccess();
        var tenantId = RequireTenantId();

        var template = await _db.WallpaperTemplates
            .FirstOrDefaultAsync(t => t.Id == id && t.TenantId == tenantId && !t.IsDeleted, ct)
            ?? throw new NotFoundException(nameof(WallpaperTemplate), id);

        var activeRules = await _db.DeviceConfigurationRules
            .AsNoTracking()
            .Where(r => r.TenantId == tenantId && r.IsActive && r.WallpaperTemplateId == id)
            .Select(r => r.TargetType.ToString())
            .ToListAsync(ct);

        if (activeRules.Count > 0)
        {
            throw new ConflictException(
                $"Cannot delete wallpaper template '{template.Name}' because it is referenced by {activeRules.Count} active rule(s): {string.Join(", ", activeRules.Distinct())}.");
        }

        template.IsDeleted = true;
        template.IsActive = false;
        template.UpdatedAtUtc = DateTime.UtcNow;
        await _db.SaveChangesAsync(ct);

        await _storage.DeleteIfExistsAsync(template.DesktopStoragePath, ct);
        await _storage.DeleteIfExistsAsync(template.LockScreenStoragePath, ct);

        await _auditService.LogTenantActivityAsync(
            "WallpaperTemplateDeleted",
            nameof(WallpaperTemplate),
            template.Id.ToString(),
            new { template.Name },
            null);
    }

    public async Task<(Stream Stream, string ContentType, string FileName)> OpenTemplatePreviewAsync(Guid id, string kind, CancellationToken ct = default)
    {
        RequireReadAccess();
        var tenantId = RequireTenantId();

        var template = await _db.WallpaperTemplates
            .AsNoTracking()
            .FirstOrDefaultAsync(t => t.Id == id && t.TenantId == tenantId && !t.IsDeleted, ct)
            ?? throw new NotFoundException(nameof(WallpaperTemplate), id);

        return await OpenTemplateFileInternalAsync(template, kind, ct);
    }

    public async Task<List<ScreenLockTemplateDto>> GetScreenLockTemplatesAsync(CancellationToken ct = default)
    {
        RequireReadAccess();
        var tenantId = RequireTenantId();

        var templates = await _db.ScreenLockTemplates
            .AsNoTracking()
            .Where(t => t.TenantId == tenantId && !t.IsDeleted)
            .OrderByDescending(t => t.CreatedAtUtc)
            .ToListAsync(ct);

        var activeRules = await _db.DeviceConfigurationRules
            .AsNoTracking()
            .Where(r => r.TenantId == tenantId && r.IsActive && r.RuleType == ConfigurationRuleType.ScreenLock && r.ScreenLockTemplateId != null)
            .ToListAsync(ct);

        return templates.Select(t =>
        {
            var matching = activeRules.Where(r => r.ScreenLockTemplateId == t.Id).ToList();
            return MapScreenLockDto(t, matching);
        }).ToList();
    }

    public async Task<ScreenLockTemplateDto> CreateScreenLockTemplateAsync(CreateScreenLockTemplateRequest request, CancellationToken ct = default)
    {
        RequireWriteAccess();
        var tenantId = RequireTenantId();
        var userId = RequireUserId();

        ValidateScreenLockBounds(request.Name, request.InactivityTimeoutSecs, request.MonitorTimeoutAcMinutes, request.MonitorTimeoutDcMinutes);

        var template = new ScreenLockTemplate
        {
            Id = Guid.NewGuid(),
            TenantId = tenantId,
            Name = request.Name.Trim(),
            Description = request.Description?.Trim(),
            InactivityTimeoutSecs = request.InactivityTimeoutSecs,
            MonitorTimeoutAcMinutes = request.MonitorTimeoutAcMinutes,
            MonitorTimeoutDcMinutes = request.MonitorTimeoutDcMinutes,
            IsActive = true,
            IsDeleted = false,
            CreatedByUserId = userId,
            CreatedAtUtc = DateTime.UtcNow
        };

        _db.ScreenLockTemplates.Add(template);

        var createdRules = new List<DeviceConfigurationRule>();
        if (request.ApplyToAllDevices)
        {
            await DeactivateExistingRulesAsync(tenantId, ConfigurationRuleType.ScreenLock, ConfigurationTargetType.AllTenantDevices, null, null, ct);
            await DeactivateResetRulesAsync(tenantId, ConfigurationRuleType.ScreenLock, ct);
            var rule = new DeviceConfigurationRule
            {
                Id = Guid.NewGuid(),
                TenantId = tenantId,
                RuleType = ConfigurationRuleType.ScreenLock,
                TargetType = ConfigurationTargetType.AllTenantDevices,
                ScreenLockTemplateId = template.Id,
                ScheduledAtUtc = NormalizeUtc(request.ScheduledAtUtc),
                IsActive = true,
                CreatedByUserId = userId,
                CreatedAtUtc = DateTime.UtcNow
            };
            _db.DeviceConfigurationRules.Add(rule);
            createdRules.Add(rule);
            await MarkAffectedDeviceStatusesPendingAsync(tenantId, ConfigurationRuleType.ScreenLock, ConfigurationTargetType.AllTenantDevices, null, null, ct);
        }

        await _db.SaveChangesAsync(ct);

        await _auditService.LogTenantActivityAsync(
            "ScreenLockTemplateCreated",
            nameof(ScreenLockTemplate),
            template.Id.ToString(),
            null,
            new { template.Name, template.InactivityTimeoutSecs, template.MonitorTimeoutAcMinutes, template.MonitorTimeoutDcMinutes, request.ApplyToAllDevices });

        return MapScreenLockDto(template, createdRules);
    }

    public async Task<ScreenLockTemplateDto> UpdateScreenLockTemplateAsync(Guid id, UpdateScreenLockTemplateRequest request, CancellationToken ct = default)
    {
        RequireWriteAccess();
        var tenantId = RequireTenantId();

        ValidateScreenLockBounds(request.Name, request.InactivityTimeoutSecs, request.MonitorTimeoutAcMinutes, request.MonitorTimeoutDcMinutes);

        var template = await _db.ScreenLockTemplates
            .FirstOrDefaultAsync(t => t.Id == id && t.TenantId == tenantId && !t.IsDeleted, ct)
            ?? throw new NotFoundException(nameof(ScreenLockTemplate), id);

        template.Name = request.Name.Trim();
        template.Description = request.Description?.Trim();
        template.InactivityTimeoutSecs = request.InactivityTimeoutSecs;
        template.MonitorTimeoutAcMinutes = request.MonitorTimeoutAcMinutes;
        template.MonitorTimeoutDcMinutes = request.MonitorTimeoutDcMinutes;
        template.IsActive = request.IsActive;
        template.UpdatedAtUtc = DateTime.UtcNow;

        await MarkTemplateDeviceStatusesPendingAsync(tenantId, ConfigurationRuleType.ScreenLock, template.Id, ct);
        await _db.SaveChangesAsync(ct);

        await _auditService.LogTenantActivityAsync(
            "ScreenLockTemplateUpdated",
            nameof(ScreenLockTemplate),
            template.Id.ToString(),
            null,
            new { template.Name, template.InactivityTimeoutSecs, template.MonitorTimeoutAcMinutes, template.MonitorTimeoutDcMinutes, template.IsActive });

        var rules = await _db.DeviceConfigurationRules
            .AsNoTracking()
            .Where(r => r.TenantId == tenantId && r.IsActive && r.ScreenLockTemplateId == template.Id)
            .ToListAsync(ct);

        return MapScreenLockDto(template, rules);
    }

    public async Task DeleteScreenLockTemplateAsync(Guid id, CancellationToken ct = default)
    {
        RequireWriteAccess();
        var tenantId = RequireTenantId();

        var template = await _db.ScreenLockTemplates
            .FirstOrDefaultAsync(t => t.Id == id && t.TenantId == tenantId && !t.IsDeleted, ct)
            ?? throw new NotFoundException(nameof(ScreenLockTemplate), id);

        var activeRules = await _db.DeviceConfigurationRules
            .AsNoTracking()
            .Where(r => r.TenantId == tenantId && r.IsActive && r.ScreenLockTemplateId == id)
            .Select(r => r.TargetType.ToString())
            .ToListAsync(ct);

        if (activeRules.Count > 0)
        {
            throw new ConflictException(
                $"Cannot delete screen lock template '{template.Name}' because it is referenced by {activeRules.Count} active rule(s): {string.Join(", ", activeRules.Distinct())}.");
        }

        template.IsDeleted = true;
        template.IsActive = false;
        template.UpdatedAtUtc = DateTime.UtcNow;
        await _db.SaveChangesAsync(ct);

        await _auditService.LogTenantActivityAsync(
            "ScreenLockTemplateDeleted",
            nameof(ScreenLockTemplate),
            template.Id.ToString(),
            new { template.Name },
            null);
    }

    public async Task<List<DeviceConfigurationRuleDto>> GetRulesAsync(ConfigurationRuleType? ruleType, ConfigurationTargetType? targetType, CancellationToken ct = default)
    {
        RequireReadAccess();
        var tenantId = RequireTenantId();

        var query = _db.DeviceConfigurationRules
            .AsNoTracking()
            .Include(r => r.TargetDevice)
            .Include(r => r.TargetDepartment)
            .Include(r => r.WallpaperTemplate)
            .Include(r => r.ScreenLockTemplate)
            .Where(r => r.TenantId == tenantId && r.IsActive);

        if (ruleType.HasValue)
            query = query.Where(r => r.RuleType == ruleType.Value);

        if (targetType.HasValue)
            query = query.Where(r => r.TargetType == targetType.Value);

        var rules = await query
            .OrderByDescending(r => r.UpdatedAtUtc ?? r.CreatedAtUtc)
            .ToListAsync(ct);

        return rules.Select(MapRuleDto).ToList();
    }

    public async Task<DeviceConfigurationRuleDto> ApplyRuleAsync(ApplyConfigurationRuleRequest request, CancellationToken ct = default)
    {
        RequireWriteAccess();
        var tenantId = RequireTenantId();
        var userId = RequireUserId();

        Guid? targetDeviceId = null;
        Guid? targetDepartmentId = null;

        if (request.TargetType == ConfigurationTargetType.IndividualDevice)
        {
            if (!request.TargetDeviceId.HasValue || request.TargetDeviceId.Value == Guid.Empty)
                throw new ValidationException("TargetDeviceId is required for IndividualDevice rules.");

            var deviceExists = await _db.Devices.AsNoTracking()
                .AnyAsync(d => d.Id == request.TargetDeviceId.Value && d.TenantId == tenantId, ct);
            if (!deviceExists)
                throw new TenantIsolationException("Target device does not belong to the active tenant or does not exist.");

            targetDeviceId = request.TargetDeviceId.Value;
        }
        else if (request.TargetType == ConfigurationTargetType.Department)
        {
            if (!request.TargetDepartmentId.HasValue || request.TargetDepartmentId.Value == Guid.Empty)
                throw new ValidationException("TargetDepartmentId is required for Department rules.");

            var deptExists = await _db.Departments.AsNoTracking()
                .AnyAsync(d => d.Id == request.TargetDepartmentId.Value && d.TenantId == tenantId, ct);
            if (!deptExists)
                throw new TenantIsolationException("Target department does not belong to the active tenant or does not exist.");

            targetDepartmentId = request.TargetDepartmentId.Value;
        }

        Guid? wallpaperTemplateId = null;
        Guid? screenLockTemplateId = null;

        if (request.RuleType == ConfigurationRuleType.Wallpaper)
        {
            if (!request.WallpaperTemplateId.HasValue || request.WallpaperTemplateId.Value == Guid.Empty)
                throw new ValidationException("WallpaperTemplateId is required for Wallpaper rules.");

            var tplExists = await _db.WallpaperTemplates.AsNoTracking()
                .AnyAsync(t => t.Id == request.WallpaperTemplateId.Value && t.TenantId == tenantId && !t.IsDeleted && t.IsActive, ct);
            if (!tplExists)
                throw new TenantIsolationException("Wallpaper template does not belong to the active tenant or is inactive.");

            wallpaperTemplateId = request.WallpaperTemplateId.Value;
        }
        else
        {
            if (!request.ScreenLockTemplateId.HasValue || request.ScreenLockTemplateId.Value == Guid.Empty)
                throw new ValidationException("ScreenLockTemplateId is required for ScreenLock rules.");

            var tplExists = await _db.ScreenLockTemplates.AsNoTracking()
                .AnyAsync(t => t.Id == request.ScreenLockTemplateId.Value && t.TenantId == tenantId && !t.IsDeleted && t.IsActive, ct);
            if (!tplExists)
                throw new TenantIsolationException("Screen lock template does not belong to the active tenant or is inactive.");

            screenLockTemplateId = request.ScreenLockTemplateId.Value;
        }

        await DeactivateExistingRulesAsync(tenantId, request.RuleType, request.TargetType, targetDeviceId, targetDepartmentId, ct);
        if (request.TargetType == ConfigurationTargetType.AllTenantDevices)
        {
            await DeactivateResetRulesAsync(tenantId, request.RuleType, ct);
            if (request.ReplaceOverrides)
            {
                await DeactivateAllOverridesForRuleTypeAsync(tenantId, request.RuleType, ct);
            }
        }
        else if (request.TargetType == ConfigurationTargetType.Department && targetDepartmentId.HasValue)
        {
            await DeactivateDepartmentResetRulesAsync(tenantId, request.RuleType, targetDepartmentId.Value, ct);
            if (request.ReplaceOverrides)
            {
                await DeactivateDepartmentDeviceOverridesAsync(tenantId, request.RuleType, targetDepartmentId.Value, ct);
            }
        }

        var rule = new DeviceConfigurationRule
        {
            Id = Guid.NewGuid(),
            TenantId = tenantId,
            RuleType = request.RuleType,
            TargetType = request.TargetType,
            TargetDeviceId = targetDeviceId,
            TargetDepartmentId = targetDepartmentId,
            WallpaperTemplateId = wallpaperTemplateId,
            ScreenLockTemplateId = screenLockTemplateId,
            IsResetRule = false,
            ScheduledAtUtc = NormalizeUtc(request.ScheduledAtUtc),
            IsActive = true,
            CreatedByUserId = userId,
            CreatedAtUtc = DateTime.UtcNow
        };

        _db.DeviceConfigurationRules.Add(rule);
        await MarkAffectedDeviceStatusesPendingAsync(tenantId, request.RuleType, request.TargetType, targetDeviceId, targetDepartmentId, ct);
        await _db.SaveChangesAsync(ct);

        await _auditService.LogTenantActivityAsync(
            "ConfigurationRuleApplied",
            nameof(DeviceConfigurationRule),
            rule.Id.ToString(),
            null,
            new { rule.RuleType, rule.TargetType, rule.TargetDeviceId, rule.TargetDepartmentId, rule.WallpaperTemplateId, rule.ScreenLockTemplateId, rule.ScheduledAtUtc });

        var loaded = await _db.DeviceConfigurationRules
            .AsNoTracking()
            .Include(r => r.TargetDevice)
            .Include(r => r.TargetDepartment)
            .Include(r => r.WallpaperTemplate)
            .Include(r => r.ScreenLockTemplate)
            .FirstAsync(r => r.Id == rule.Id, ct);

        return MapRuleDto(loaded);
    }

    public async Task RemoveRuleAsync(Guid ruleId, CancellationToken ct = default)
    {
        RequireWriteAccess();
        var tenantId = RequireTenantId();

        var rule = await _db.DeviceConfigurationRules
            .FirstOrDefaultAsync(r => r.Id == ruleId && r.TenantId == tenantId && r.IsActive, ct)
            ?? throw new NotFoundException(nameof(DeviceConfigurationRule), ruleId);

        rule.IsActive = false;
        rule.UpdatedAtUtc = DateTime.UtcNow;
        await _db.SaveChangesAsync(ct);

        await _auditService.LogTenantActivityAsync(
            "ConfigurationRuleRemoved",
            nameof(DeviceConfigurationRule),
            rule.Id.ToString(),
            new { rule.RuleType, rule.TargetType, rule.TargetDeviceId, rule.TargetDepartmentId },
            null);
    }

    public async Task ResetDeviceAsync(Guid deviceId, ResetDevicePolicyRequest request, CancellationToken ct = default)
    {
        RequireWriteAccess();
        var tenantId = RequireTenantId();
        var userId = RequireUserId();

        var device = await _db.Devices.AsNoTracking()
            .FirstOrDefaultAsync(d => d.Id == deviceId && d.TenantId == tenantId, ct)
            ?? throw new NotFoundException(nameof(Device), deviceId);

        if (request.ResetDesktop || request.ResetLockScreen)
        {
            await DeactivateExistingRulesAsync(tenantId, ConfigurationRuleType.Wallpaper, ConfigurationTargetType.IndividualDevice, device.Id, null, ct);
            _db.DeviceConfigurationRules.Add(new DeviceConfigurationRule
            {
                Id = Guid.NewGuid(),
                TenantId = tenantId,
                RuleType = ConfigurationRuleType.Wallpaper,
                TargetType = ConfigurationTargetType.IndividualDevice,
                TargetDeviceId = device.Id,
                IsResetRule = true,
                IsActive = true,
                CreatedByUserId = userId,
                CreatedAtUtc = DateTime.UtcNow
            });
        }

        if (request.ResetScreenLockTimeout)
        {
            await DeactivateExistingRulesAsync(tenantId, ConfigurationRuleType.ScreenLock, ConfigurationTargetType.IndividualDevice, device.Id, null, ct);
            _db.DeviceConfigurationRules.Add(new DeviceConfigurationRule
            {
                Id = Guid.NewGuid(),
                TenantId = tenantId,
                RuleType = ConfigurationRuleType.ScreenLock,
                TargetType = ConfigurationTargetType.IndividualDevice,
                TargetDeviceId = device.Id,
                IsResetRule = true,
                IsActive = true,
                CreatedByUserId = userId,
                CreatedAtUtc = DateTime.UtcNow
            });
        }

        await _db.SaveChangesAsync(ct);

        await _auditService.LogTenantActivityAsync(
            "DevicePolicyResetRequested",
            nameof(Device),
            device.Id.ToString(),
            null,
            new { device.Hostname, request.ResetDesktop, request.ResetLockScreen, request.ResetScreenLockTimeout });
    }

    public async Task RepushDeviceAsync(Guid deviceId, CancellationToken ct = default)
    {
        RequireWriteAccess();
        var tenantId = RequireTenantId();
        RequireUserId();

        var device = await _db.Devices
            .Include(d => d.Asset)
                .ThenInclude(a => a!.Employee)
            .FirstOrDefaultAsync(d => d.Id == deviceId && d.TenantId == tenantId && !d.IsRevoked, ct)
            ?? throw new NotFoundException(nameof(Device), deviceId);

        var now = DateTime.UtcNow;
        var activeRules = await _db.DeviceConfigurationRules
            .Where(r => r.TenantId == tenantId && r.IsActive && (r.ScheduledAtUtc == null || r.ScheduledAtUtc <= now))
            .ToListAsync(ct);

        var deptId = device.Asset?.Employee?.DepartmentId;
        var wpRule = ResolveWinningRule(activeRules, ConfigurationRuleType.Wallpaper, device.Id, deptId);
        var slRule = ResolveWinningRule(activeRules, ConfigurationRuleType.ScreenLock, device.Id, deptId);

        if (wpRule != null) wpRule.UpdatedAtUtc = now;
        if (slRule != null) slRule.UpdatedAtUtc = now;

        var status = await _db.DevicePolicyStatuses
            .FirstOrDefaultAsync(s => s.TenantId == tenantId && s.DeviceId == device.Id, ct);

        if (status != null)
        {
            if (wpRule != null)
            {
                status.DesktopStatus = WallpaperApplyStatus.Pending;
                status.LockScreenStatus = WallpaperApplyStatus.Pending;
                status.WallpaperVersionHash = null;
                status.DesktopErrorMessage = "Re-push requested by admin; waiting for next agent check-in.";
                status.LockScreenErrorMessage = null;
            }
            if (slRule != null)
            {
                status.ScreenLockStatus = ScreenLockApplyStatus.Pending;
                status.ScreenLockVersionHash = null;
                status.ScreenLockErrorMessage = "Re-push requested by admin; waiting for next agent check-in.";
            }
        }

        await _db.SaveChangesAsync(ct);

        await _auditService.LogTenantActivityAsync(
            "DevicePolicyRepushRequested",
            nameof(Device),
            device.Id.ToString(),
            null,
            new { device.Hostname, WallpaperRuleId = wpRule?.Id, ScreenLockRuleId = slRule?.Id });
    }

    public async Task<PagedDevicePolicyStatusResult> GetDeviceStatusesAsync(string? search, Guid? departmentId, Guid? deviceId, int page, int pageSize, CancellationToken ct = default)
    {
        RequireReadAccess();
        var tenantId = RequireTenantId();

        var devicesQuery = _db.Devices
            .AsNoTracking()
            .Include(d => d.Asset)
                .ThenInclude(a => a!.Employee)
                    .ThenInclude(e => e!.Department)
            .Where(d => d.TenantId == tenantId && !d.IsRevoked);

        if (deviceId.HasValue)
        {
            devicesQuery = devicesQuery.Where(d => d.Id == deviceId.Value);
        }

        if (!string.IsNullOrWhiteSpace(search))
        {
            var s = search.Trim().ToLower();
            devicesQuery = devicesQuery.Where(d =>
                d.Hostname.ToLower().Contains(s) ||
                d.OperatingSystem.ToLower().Contains(s));
        }

        if (departmentId.HasValue)
        {
            devicesQuery = devicesQuery.Where(d =>
                d.Asset != null &&
                d.Asset.Employee != null &&
                d.Asset.Employee.DepartmentId == departmentId.Value);
        }

        var total = await devicesQuery.CountAsync(ct);
        var safePage = Math.Max(1, page);
        var safePageSize = Math.Clamp(pageSize, 1, 200);

        var devices = await devicesQuery
            .OrderBy(d => d.Hostname)
            .Skip((safePage - 1) * safePageSize)
            .Take(safePageSize)
            .ToListAsync(ct);

        var deviceIds = devices.Select(d => d.Id).ToList();
        var statuses = await _db.DevicePolicyStatuses
            .AsNoTracking()
            .Where(s => s.TenantId == tenantId && deviceIds.Contains(s.DeviceId))
            .ToDictionaryAsync(s => s.DeviceId, ct);

        var now = DateTime.UtcNow;
        var allActiveRules = await _db.DeviceConfigurationRules
            .AsNoTracking()
            .Include(r => r.WallpaperTemplate)
            .Include(r => r.ScreenLockTemplate)
            .Where(r => r.TenantId == tenantId && r.IsActive)
            .ToListAsync(ct);

        var activeRules = allActiveRules
            .Where(r => r.ScheduledAtUtc == null || r.ScheduledAtUtc <= now)
            .ToList();
        var futureRules = allActiveRules
            .Where(r => r.ScheduledAtUtc != null && r.ScheduledAtUtc > now)
            .ToList();

        var rows = devices.Select(d =>
        {
            var dept = d.Asset?.Employee?.Department;
            var wpRule = ResolveWinningRule(activeRules, ConfigurationRuleType.Wallpaper, d.Id, dept?.Id);
            var slRule = ResolveWinningRule(activeRules, ConfigurationRuleType.ScreenLock, d.Id, dept?.Id);
            var futureWpRule = wpRule == null ? ResolveWinningRule(futureRules, ConfigurationRuleType.Wallpaper, d.Id, dept?.Id) : null;
            var futureSlRule = slRule == null ? ResolveWinningRule(futureRules, ConfigurationRuleType.ScreenLock, d.Id, dept?.Id) : null;
            statuses.TryGetValue(d.Id, out var st);

            var isOnline = d.LastHeartbeatUtc.HasValue && (now - d.LastHeartbeatUtc.Value) < TimeSpan.FromMinutes(3);
            var expectedWpHash = ComputeExpectedWallpaperHash(wpRule);
            var appliedWpHash = st?.WallpaperVersionHash;
            var isOverriddenByReset = wpRule?.IsResetRule == true || slRule?.IsResetRule == true;

            var desktopStatus = st?.DesktopStatus ?? (wpRule != null ? WallpaperApplyStatus.Pending : WallpaperApplyStatus.NotConfigured);
            var lockScreenStatus = st?.LockScreenStatus ?? (wpRule != null ? WallpaperApplyStatus.Pending : WallpaperApplyStatus.NotConfigured);
            var screenLockStatus = st?.ScreenLockStatus ?? (slRule != null ? ScreenLockApplyStatus.Pending : ScreenLockApplyStatus.NotConfigured);

            var isOutOfSync =
                (wpRule != null && !wpRule.IsResetRule &&
                 (!string.Equals(expectedWpHash, appliedWpHash, StringComparison.OrdinalIgnoreCase)
                  || desktopStatus is WallpaperApplyStatus.Pending or WallpaperApplyStatus.Failed or WallpaperApplyStatus.Downloaded))
                || (slRule != null && !slRule.IsResetRule &&
                    screenLockStatus is ScreenLockApplyStatus.Pending or ScreenLockApplyStatus.Failed);

            var desktopReason = BuildWallpaperReason(wpRule, futureWpRule, desktopStatus, st?.DesktopErrorMessage, st?.PolicyConflictDetected == true, st?.ConflictDetails, isOnline, expectedWpHash, appliedWpHash, st?.LastCheckedAtUtc);
            var lockReason = BuildLockScreenReason(wpRule, futureWpRule, lockScreenStatus, st?.LockScreenErrorMessage, st?.PolicyConflictDetected == true, st?.ConflictDetails, isOnline, expectedWpHash, appliedWpHash, st?.LastCheckedAtUtc);
            var slReason = BuildScreenLockReason(slRule, futureSlRule, screenLockStatus, st?.ScreenLockErrorMessage, st?.PolicyConflictDetected == true, st?.ConflictDetails, isOnline, st?.LastCheckedAtUtc);

            return new DevicePolicyStatusDto(
                DeviceId: d.Id,
                Hostname: d.Hostname,
                OperatingSystem: d.OperatingSystem,
                DepartmentName: dept?.Name,
                EffectiveWallpaperRuleId: wpRule?.Id ?? st?.EffectiveWallpaperRuleId,
                EffectiveWallpaperTemplateId: wpRule?.WallpaperTemplateId ?? st?.EffectiveWallpaperTemplateId,
                EffectiveWallpaperTemplateName: wpRule?.IsResetRule == true
                    ? "Reset to Windows Default"
                    : wpRule?.WallpaperTemplate?.Name,
                EffectiveScreenLockRuleId: slRule?.Id ?? st?.EffectiveScreenLockRuleId,
                EffectiveScreenLockTemplateId: slRule?.ScreenLockTemplateId ?? st?.EffectiveScreenLockTemplateId,
                EffectiveScreenLockTemplateName: slRule?.IsResetRule == true
                    ? "Reset to Windows Default"
                    : slRule?.ScreenLockTemplate?.Name,
                ConfiguredInactivityTimeoutSecs: slRule?.IsResetRule == true ? 0 : slRule?.ScreenLockTemplate?.InactivityTimeoutSecs,
                ConfiguredMonitorTimeoutAcMinutes: slRule?.IsResetRule == true ? null : slRule?.ScreenLockTemplate?.MonitorTimeoutAcMinutes,
                ConfiguredMonitorTimeoutDcMinutes: slRule?.IsResetRule == true ? null : slRule?.ScreenLockTemplate?.MonitorTimeoutDcMinutes,
                DesktopStatus: desktopStatus,
                LockScreenStatus: lockScreenStatus,
                ScreenLockStatus: screenLockStatus,
                DetectedOsEdition: st?.DetectedOsEdition,
                AppliedInactivityTimeoutSecs: st?.AppliedInactivityTimeoutSecs,
                AppliedMonitorTimeoutAcMinutes: st?.AppliedMonitorTimeoutAcMinutes,
                AppliedMonitorTimeoutDcMinutes: st?.AppliedMonitorTimeoutDcMinutes,
                DesktopErrorMessage: st?.DesktopErrorMessage,
                LockScreenErrorMessage: st?.LockScreenErrorMessage,
                ScreenLockErrorMessage: st?.ScreenLockErrorMessage,
                PolicyConflictDetected: st?.PolicyConflictDetected ?? false,
                ConflictDetails: st?.ConflictDetails,
                LastCheckedAtUtc: st?.LastCheckedAtUtc,
                LastAppliedAtUtc: st?.LastAppliedAtUtc,
                AttemptCount: st?.AttemptCount ?? 0,
                IsOnline: isOnline,
                OsBuild: d.OsBuild,
                AgentVersion: d.AgentVersion,
                LastHeartbeatUtc: d.LastHeartbeatUtc,
                EffectiveRuleTargetType: wpRule?.TargetType ?? slRule?.TargetType,
                ExpectedVersionHash: expectedWpHash,
                AppliedVersionHash: appliedWpHash,
                IsOutOfSync: isOutOfSync,
                IsOverriddenByResetRule: isOverriddenByReset,
                ScheduledAtUtc: futureWpRule?.ScheduledAtUtc ?? futureSlRule?.ScheduledAtUtc,
                DesktopReason: desktopReason,
                LockScreenReason: lockReason,
                ScreenLockReason: slReason
            );
        }).ToList();

        return new PagedDevicePolicyStatusResult(rows, total, safePage, safePageSize);
    }

    public async Task<List<DepartmentLookupDto>> GetDepartmentsAsync(CancellationToken ct = default)
    {
        RequireReadAccess();
        var tenantId = RequireTenantId();

        return await _db.Departments
            .AsNoTracking()
            .Where(d => d.TenantId == tenantId)
            .OrderBy(d => d.Name)
            .Select(d => new DepartmentLookupDto(d.Id, d.Name, d.Code))
            .ToListAsync(ct);
    }

    public async Task<AgentEffectivePolicyResponse?> GetEffectivePolicyForDeviceAsync(Device device, CancellationToken ct = default)
    {
        var departmentId = await ResolveDeviceDepartmentIdAsync(device, ct);
        var now = DateTime.UtcNow;

        var rules = await _db.DeviceConfigurationRules
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Include(r => r.WallpaperTemplate)
            .Include(r => r.ScreenLockTemplate)
            .Where(r => r.TenantId == device.TenantId && r.IsActive && (r.ScheduledAtUtc == null || r.ScheduledAtUtc <= now))
            .ToListAsync(ct);

        var wpRule = ResolveWinningRule(rules, ConfigurationRuleType.Wallpaper, device.Id, departmentId);
        var slRule = ResolveWinningRule(rules, ConfigurationRuleType.ScreenLock, device.Id, departmentId);

        if (wpRule == null && slRule == null)
            return null;

        AgentEffectiveWallpaperConfig? wpConfig = null;
        if (wpRule != null)
        {
            if (wpRule.IsResetRule)
            {
                wpConfig = new AgentEffectiveWallpaperConfig(
                    RuleId: wpRule.Id,
                    TemplateId: null,
                    VersionHash: ComputeSha256($"RESET:{wpRule.Id}:{wpRule.UpdatedAtUtc ?? wpRule.CreatedAtUtc:O}"),
                    WallpaperStyle: WallpaperStyle.Fill,
                    DesktopDownloadPath: null,
                    DesktopSha256Hash: null,
                    ApplyLockScreen: false,
                    LockScreenDownloadPath: null,
                    LockScreenSha256Hash: null,
                    ResetDesktop: true,
                    ResetLockScreen: true
                );
            }
            else if (wpRule.WallpaperTemplate is { IsDeleted: false, IsActive: true } tpl && tpl.TenantId == device.TenantId)
            {
                var hasDedicatedLock = !string.IsNullOrWhiteSpace(tpl.LockScreenStoragePath) && !string.IsNullOrWhiteSpace(tpl.LockScreenSha256Hash);
                var applyLock = tpl.UseDesktopImageForLockScreen || hasDedicatedLock;
                var lockKind = tpl.UseDesktopImageForLockScreen ? "desktop" : "lockscreen";
                var lockHash = tpl.UseDesktopImageForLockScreen ? tpl.DesktopSha256Hash : tpl.LockScreenSha256Hash;

                var tplStamp = (tpl.UpdatedAtUtc ?? tpl.CreatedAtUtc).ToString("O");
                var ruleStamp = (wpRule.UpdatedAtUtc ?? wpRule.CreatedAtUtc).ToString("O");
                var versionHash = ComputeSha256(
                    $"{tpl.Id}:{tpl.WallpaperStyle}:{tpl.DesktopSha256Hash}:{tpl.UseDesktopImageForLockScreen}:{lockHash}:{tplStamp}:{wpRule.Id}:{ruleStamp}");

                wpConfig = new AgentEffectiveWallpaperConfig(
                    RuleId: wpRule.Id,
                    TemplateId: tpl.Id,
                    VersionHash: versionHash,
                    WallpaperStyle: tpl.WallpaperStyle,
                    DesktopDownloadPath: $"/api/v1/agent/wallpapers/templates/{tpl.Id}/download/desktop",
                    DesktopSha256Hash: tpl.DesktopSha256Hash,
                    ApplyLockScreen: applyLock,
                    LockScreenDownloadPath: applyLock ? $"/api/v1/agent/wallpapers/templates/{tpl.Id}/download/{lockKind}" : null,
                    LockScreenSha256Hash: applyLock ? lockHash : null,
                    ResetDesktop: false,
                    ResetLockScreen: false
                );
            }
        }

        AgentEffectiveScreenLockConfig? slConfig = null;
        if (slRule != null)
        {
            if (slRule.IsResetRule)
            {
                slConfig = new AgentEffectiveScreenLockConfig(
                    RuleId: slRule.Id,
                    TemplateId: null,
                    VersionHash: ComputeSha256($"RESET_SL:{slRule.Id}:{slRule.UpdatedAtUtc ?? slRule.CreatedAtUtc:O}"),
                    InactivityTimeoutSecs: 0,
                    MonitorTimeoutAcMinutes: null,
                    MonitorTimeoutDcMinutes: null,
                    ResetScreenLockTimeout: true
                );
            }
            else if (slRule.ScreenLockTemplate is { IsDeleted: false, IsActive: true } slTpl && slTpl.TenantId == device.TenantId)
            {
                var slStamp = (slRule.UpdatedAtUtc ?? slRule.CreatedAtUtc).ToString("O");
                var versionHash = ComputeSha256(
                    $"{slTpl.Id}:{slTpl.InactivityTimeoutSecs}:{slTpl.MonitorTimeoutAcMinutes}:{slTpl.MonitorTimeoutDcMinutes}:{slRule.Id}:{slStamp}");

                slConfig = new AgentEffectiveScreenLockConfig(
                    RuleId: slRule.Id,
                    TemplateId: slTpl.Id,
                    VersionHash: versionHash,
                    InactivityTimeoutSecs: slTpl.InactivityTimeoutSecs,
                    MonitorTimeoutAcMinutes: slTpl.MonitorTimeoutAcMinutes,
                    MonitorTimeoutDcMinutes: slTpl.MonitorTimeoutDcMinutes,
                    ResetScreenLockTimeout: false
                );
            }
        }

        if (wpConfig == null && slConfig == null)
            return null;

        return new AgentEffectivePolicyResponse(wpConfig, slConfig);
    }

    public async Task<(Stream Stream, string ContentType, string FileName)> OpenTemplateDownloadForDeviceAsync(
        Device device,
        Guid templateId,
        string kind,
        CancellationToken ct = default)
    {
        var effective = await GetEffectivePolicyForDeviceAsync(device, ct);
        if (effective?.Wallpaper == null || effective.Wallpaper.TemplateId != templateId)
        {
            throw new TenantIsolationException("Template is not currently assigned to this device.");
        }

        var template = await _db.WallpaperTemplates
            .IgnoreQueryFilters()
            .AsNoTracking()
            .FirstOrDefaultAsync(t => t.Id == templateId && t.TenantId == device.TenantId && !t.IsDeleted && t.IsActive, ct)
            ?? throw new NotFoundException(nameof(WallpaperTemplate), templateId);

        return await OpenTemplateFileInternalAsync(template, kind, ct);
    }

    public async Task<WallpaperStatusBroadcastDto> ReportDeviceStatusAsync(
        Device device,
        AgentWallpaperStatusReportRequest request,
        CancellationToken ct = default)
    {
        var now = DateTime.UtcNow;
        var status = await _db.DevicePolicyStatuses
            .IgnoreQueryFilters()
            .FirstOrDefaultAsync(s => s.TenantId == device.TenantId && s.DeviceId == device.Id, ct);

        if (status == null)
        {
            status = new DevicePolicyStatus
            {
                Id = Guid.NewGuid(),
                TenantId = device.TenantId,
                DeviceId = device.Id,
                CreatedAtUtc = now
            };
            _db.DevicePolicyStatuses.Add(status);
        }

        status.EffectiveWallpaperRuleId = request.EffectiveWallpaperRuleId;
        status.EffectiveWallpaperTemplateId = request.EffectiveWallpaperTemplateId;
        status.WallpaperVersionHash = request.WallpaperVersionHash;
        status.EffectiveScreenLockRuleId = request.EffectiveScreenLockRuleId;
        status.EffectiveScreenLockTemplateId = request.EffectiveScreenLockTemplateId;
        status.ScreenLockVersionHash = request.ScreenLockVersionHash;
        status.DesktopStatus = request.DesktopStatus;
        status.LockScreenStatus = request.LockScreenStatus;
        status.ScreenLockStatus = request.ScreenLockStatus;
        status.DetectedOsEdition = request.DetectedOsEdition;
        status.AppliedInactivityTimeoutSecs = request.AppliedInactivityTimeoutSecs;
        status.AppliedMonitorTimeoutAcMinutes = request.AppliedMonitorTimeoutAcMinutes;
        status.AppliedMonitorTimeoutDcMinutes = request.AppliedMonitorTimeoutDcMinutes;
        status.DesktopErrorMessage = request.DesktopErrorMessage;
        status.LockScreenErrorMessage = request.LockScreenErrorMessage;
        status.ScreenLockErrorMessage = request.ScreenLockErrorMessage;
        status.PolicyConflictDetected = request.PolicyConflictDetected;
        status.ConflictDetails = request.ConflictDetails;
        status.LastCheckedAtUtc = now;
        status.AttemptCount += 1;

        if (request.DesktopStatus == WallpaperApplyStatus.Applied ||
            request.ScreenLockStatus == ScreenLockApplyStatus.Applied ||
            request.DesktopStatus == WallpaperApplyStatus.Reset ||
            request.ScreenLockStatus == ScreenLockApplyStatus.Reset)
        {
            status.LastAppliedAtUtc = now;
        }

        await _db.SaveChangesAsync(ct);

        if (request.PolicyConflictDetected)
        {
            await _auditService.LogTenantActivityAsync(
                "PolicyConflictDetected",
                nameof(DevicePolicyStatus),
                device.Id.ToString(),
                null,
                new { device.Hostname, request.DetectedOsEdition, request.ConflictDetails });
        }

        return new WallpaperStatusBroadcastDto(
            TenantId: device.TenantId,
            DeviceId: device.Id,
            Hostname: device.Hostname,
            DesktopStatus: status.DesktopStatus,
            LockScreenStatus: status.LockScreenStatus,
            ScreenLockStatus: status.ScreenLockStatus,
            DetectedOsEdition: status.DetectedOsEdition,
            PolicyConflictDetected: status.PolicyConflictDetected,
            ConflictDetails: status.ConflictDetails,
            LastCheckedAtUtc: status.LastCheckedAtUtc,
            LastAppliedAtUtc: status.LastAppliedAtUtc
        );
    }

    private async Task<(Stream Stream, string ContentType, string FileName)> OpenTemplateFileInternalAsync(
        WallpaperTemplate template,
        string kind,
        CancellationToken ct)
    {
        if (string.Equals(kind, "desktop", StringComparison.OrdinalIgnoreCase))
        {
            var stream = await _storage.OpenReadAsync(template.DesktopStoragePath, ct);
            return (stream, template.DesktopContentType, template.DesktopFileName);
        }

        if (string.Equals(kind, "lockscreen", StringComparison.OrdinalIgnoreCase))
        {
            if (template.UseDesktopImageForLockScreen || string.IsNullOrWhiteSpace(template.LockScreenStoragePath))
            {
                var stream = await _storage.OpenReadAsync(template.DesktopStoragePath, ct);
                return (stream, template.DesktopContentType, template.DesktopFileName);
            }

            var lockStream = await _storage.OpenReadAsync(template.LockScreenStoragePath, ct);
            return (lockStream, template.LockScreenContentType ?? "image/png", template.LockScreenFileName ?? "lockscreen.png");
        }

        throw new ValidationException("Invalid image kind. Expected 'desktop' or 'lockscreen'.");
    }

    private async Task<Guid?> ResolveDeviceDepartmentIdAsync(Device device, CancellationToken ct)
    {
        if (device.Asset?.Employee != null)
            return device.Asset.Employee.DepartmentId;

        if (!device.AssetId.HasValue)
            return null;

        return await _db.Assets
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(a => a.Id == device.AssetId.Value && a.TenantId == device.TenantId && !a.IsDeleted && a.Employee != null && !a.Employee.IsDeleted)
            .Select(a => a.Employee!.DepartmentId)
            .FirstOrDefaultAsync(ct);
    }

    private async Task DeactivateExistingRulesAsync(
        Guid tenantId,
        ConfigurationRuleType ruleType,
        ConfigurationTargetType targetType,
        Guid? targetDeviceId,
        Guid? targetDepartmentId,
        CancellationToken ct)
    {
        var existing = await _db.DeviceConfigurationRules
            .Where(r => r.TenantId == tenantId
                     && r.IsActive
                     && r.RuleType == ruleType
                     && r.TargetType == targetType
                     && r.TargetDeviceId == targetDeviceId
                     && r.TargetDepartmentId == targetDepartmentId)
            .ToListAsync(ct);

        foreach (var rule in existing)
        {
            rule.IsActive = false;
            rule.UpdatedAtUtc = DateTime.UtcNow;
        }
    }

    private async Task DeactivateResetRulesAsync(
        Guid tenantId,
        ConfigurationRuleType ruleType,
        CancellationToken ct)
    {
        var resetRules = await _db.DeviceConfigurationRules
            .Where(r => r.TenantId == tenantId && r.IsActive && r.IsResetRule && r.RuleType == ruleType)
            .ToListAsync(ct);

        foreach (var rule in resetRules)
        {
            rule.IsActive = false;
            rule.UpdatedAtUtc = DateTime.UtcNow;
        }
    }

    private async Task DeactivateDepartmentResetRulesAsync(
        Guid tenantId,
        ConfigurationRuleType ruleType,
        Guid departmentId,
        CancellationToken ct)
    {
        var deptDeviceIds = await _db.Devices
            .AsNoTracking()
            .Where(d => d.TenantId == tenantId && d.Asset != null && d.Asset.Employee != null && d.Asset.Employee.DepartmentId == departmentId)
            .Select(d => d.Id)
            .ToListAsync(ct);

        if (deptDeviceIds.Count == 0)
            return;

        var resetRules = await _db.DeviceConfigurationRules
            .Where(r => r.TenantId == tenantId
                     && r.IsActive
                     && r.IsResetRule
                     && r.RuleType == ruleType
                     && r.TargetType == ConfigurationTargetType.IndividualDevice
                     && r.TargetDeviceId != null
                     && deptDeviceIds.Contains(r.TargetDeviceId.Value))
            .ToListAsync(ct);

        foreach (var rule in resetRules)
        {
            rule.IsActive = false;
            rule.UpdatedAtUtc = DateTime.UtcNow;
        }
    }

    private async Task DeactivateAllOverridesForRuleTypeAsync(
        Guid tenantId,
        ConfigurationRuleType ruleType,
        CancellationToken ct)
    {
        var overrides = await _db.DeviceConfigurationRules
            .Where(r => r.TenantId == tenantId
                     && r.IsActive
                     && r.RuleType == ruleType
                     && r.TargetType != ConfigurationTargetType.AllTenantDevices)
            .ToListAsync(ct);

        foreach (var rule in overrides)
        {
            rule.IsActive = false;
            rule.UpdatedAtUtc = DateTime.UtcNow;
        }
    }

    private async Task DeactivateDepartmentDeviceOverridesAsync(
        Guid tenantId,
        ConfigurationRuleType ruleType,
        Guid departmentId,
        CancellationToken ct)
    {
        var deptDeviceIds = await _db.Devices
            .AsNoTracking()
            .Where(d => d.TenantId == tenantId && d.Asset != null && d.Asset.Employee != null && d.Asset.Employee.DepartmentId == departmentId)
            .Select(d => d.Id)
            .ToListAsync(ct);

        if (deptDeviceIds.Count == 0)
            return;

        var overrides = await _db.DeviceConfigurationRules
            .Where(r => r.TenantId == tenantId
                     && r.IsActive
                     && r.RuleType == ruleType
                     && r.TargetType == ConfigurationTargetType.IndividualDevice
                     && r.TargetDeviceId != null
                     && deptDeviceIds.Contains(r.TargetDeviceId.Value))
            .ToListAsync(ct);

        foreach (var rule in overrides)
        {
            rule.IsActive = false;
            rule.UpdatedAtUtc = DateTime.UtcNow;
        }
    }

    private async Task MarkAffectedDeviceStatusesPendingAsync(
        Guid tenantId,
        ConfigurationRuleType ruleType,
        ConfigurationTargetType targetType,
        Guid? targetDeviceId,
        Guid? targetDepartmentId,
        CancellationToken ct)
    {
        var statusQuery = _db.DevicePolicyStatuses.Where(s => s.TenantId == tenantId);
        if (targetType == ConfigurationTargetType.IndividualDevice && targetDeviceId.HasValue)
        {
            statusQuery = statusQuery.Where(s => s.DeviceId == targetDeviceId.Value);
        }
        else if (targetType == ConfigurationTargetType.Department && targetDepartmentId.HasValue)
        {
            var deptDeviceIds = await _db.Devices
                .AsNoTracking()
                .Where(d => d.TenantId == tenantId && d.Asset != null && d.Asset.Employee != null && d.Asset.Employee.DepartmentId == targetDepartmentId.Value)
                .Select(d => d.Id)
                .ToListAsync(ct);

            if (deptDeviceIds.Count == 0)
                return;

            statusQuery = statusQuery.Where(s => deptDeviceIds.Contains(s.DeviceId));
        }

        var statuses = await statusQuery.ToListAsync(ct);
        ApplyPendingStatus(statuses, ruleType);
    }

    private async Task MarkTemplateDeviceStatusesPendingAsync(
        Guid tenantId,
        ConfigurationRuleType ruleType,
        Guid templateId,
        CancellationToken ct)
    {
        var activeRules = await _db.DeviceConfigurationRules
            .AsNoTracking()
            .Where(r => r.TenantId == tenantId
                     && r.IsActive
                     && r.RuleType == ruleType
                     && (ruleType == ConfigurationRuleType.Wallpaper ? r.WallpaperTemplateId == templateId : r.ScreenLockTemplateId == templateId))
            .ToListAsync(ct);

        foreach (var r in activeRules)
        {
            await MarkAffectedDeviceStatusesPendingAsync(tenantId, ruleType, r.TargetType, r.TargetDeviceId, r.TargetDepartmentId, ct);
        }
    }

    private static void ApplyPendingStatus(List<DevicePolicyStatus> statuses, ConfigurationRuleType ruleType)
    {
        const string msg = "Rule replaced – waiting for next agent poll";
        foreach (var st in statuses)
        {
            if (ruleType == ConfigurationRuleType.Wallpaper)
            {
                st.DesktopStatus = WallpaperApplyStatus.Pending;
                st.LockScreenStatus = WallpaperApplyStatus.Pending;
                st.WallpaperVersionHash = null;
                st.DesktopErrorMessage = msg;
                st.LockScreenErrorMessage = null;
            }
            else
            {
                st.ScreenLockStatus = ScreenLockApplyStatus.Pending;
                st.ScreenLockVersionHash = null;
                st.ScreenLockErrorMessage = msg;
            }
        }
    }

    private static DeviceConfigurationRule? ResolveWinningRule(
        List<DeviceConfigurationRule> activeDueRules,
        ConfigurationRuleType ruleType,
        Guid deviceId,
        Guid? departmentId)
    {
        var typed = activeDueRules.Where(r => r.RuleType == ruleType).ToList();

        var deviceRule = typed
            .Where(r => r.TargetType == ConfigurationTargetType.IndividualDevice && r.TargetDeviceId == deviceId)
            .OrderByDescending(r => r.UpdatedAtUtc ?? r.CreatedAtUtc)
            .FirstOrDefault();
        if (deviceRule != null)
            return deviceRule;

        if (departmentId.HasValue)
        {
            var deptRule = typed
                .Where(r => r.TargetType == ConfigurationTargetType.Department && r.TargetDepartmentId == departmentId.Value)
                .OrderByDescending(r => r.UpdatedAtUtc ?? r.CreatedAtUtc)
                .FirstOrDefault();
            if (deptRule != null)
                return deptRule;
        }

        return typed
            .Where(r => r.TargetType == ConfigurationTargetType.AllTenantDevices)
            .OrderByDescending(r => r.UpdatedAtUtc ?? r.CreatedAtUtc)
            .FirstOrDefault();
    }

    private static void ValidateScreenLockBounds(string name, int inactivityTimeoutSecs, int? acMinutes, int? dcMinutes)
    {
        if (string.IsNullOrWhiteSpace(name))
            throw new ValidationException("Screen lock template name is required.");

        if (inactivityTimeoutSecs != 0 && (inactivityTimeoutSecs < 60 || inactivityTimeoutSecs > 599940))
            throw new ValidationException("InactivityTimeoutSecs must be 0 (disabled) or between 60 and 599940 seconds.");

        if (acMinutes.HasValue && acMinutes.Value < 0)
            throw new ValidationException("MonitorTimeoutAcMinutes cannot be negative.");

        if (dcMinutes.HasValue && dcMinutes.Value < 0)
            throw new ValidationException("MonitorTimeoutDcMinutes cannot be negative.");
    }

    private static DateTime? NormalizeUtc(DateTime? dt)
    {
        if (!dt.HasValue) return null;
        return dt.Value.Kind == DateTimeKind.Utc ? dt.Value : DateTime.SpecifyKind(dt.Value, DateTimeKind.Utc);
    }

    private static string ComputeSha256(string input)
    {
        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(input));
        return Convert.ToHexString(bytes).ToLowerInvariant();
    }

    private static WallpaperTemplateDto MapWallpaperDto(WallpaperTemplate t, List<DeviceConfigurationRule> activeRules) => new(
        t.Id,
        t.Name,
        t.Description,
        t.DesktopFileName,
        t.DesktopContentType,
        t.DesktopFileSizeBytes,
        t.DesktopSha256Hash,
        t.DesktopWidth,
        t.DesktopHeight,
        t.WallpaperStyle,
        t.LockScreenFileName,
        t.LockScreenContentType,
        t.LockScreenFileSizeBytes,
        t.LockScreenSha256Hash,
        t.LockScreenWidth,
        t.LockScreenHeight,
        t.UseDesktopImageForLockScreen,
        t.IsActive,
        activeRules.Any(r => r.TargetType == ConfigurationTargetType.AllTenantDevices),
        activeRules.Count,
        t.CreatedAtUtc,
        t.UpdatedAtUtc
    );

    private static ScreenLockTemplateDto MapScreenLockDto(ScreenLockTemplate t, List<DeviceConfigurationRule> activeRules) => new(
        t.Id,
        t.Name,
        t.Description,
        t.InactivityTimeoutSecs,
        t.MonitorTimeoutAcMinutes,
        t.MonitorTimeoutDcMinutes,
        t.IsActive,
        activeRules.Any(r => r.TargetType == ConfigurationTargetType.AllTenantDevices),
        activeRules.Count,
        t.CreatedAtUtc,
        t.UpdatedAtUtc
    );

    private static DeviceConfigurationRuleDto MapRuleDto(DeviceConfigurationRule r) => new(
        r.Id,
        r.RuleType,
        r.TargetType,
        r.TargetDeviceId,
        r.TargetDevice?.Hostname,
        r.TargetDepartmentId,
        r.TargetDepartment?.Name,
        r.WallpaperTemplateId,
        r.WallpaperTemplate?.Name,
        r.ScreenLockTemplateId,
        r.ScreenLockTemplate?.Name,
        r.IsResetRule,
        r.ScheduledAtUtc,
        r.IsActive,
        r.CreatedAtUtc,
        r.UpdatedAtUtc
    );

    private static string? ComputeExpectedWallpaperHash(DeviceConfigurationRule? wpRule)
    {
        if (wpRule == null) return null;
        if (wpRule.IsResetRule)
            return ComputeSha256($"RESET:{wpRule.Id}:{wpRule.UpdatedAtUtc ?? wpRule.CreatedAtUtc:O}");
        if (wpRule.WallpaperTemplate is not { IsDeleted: false, IsActive: true } tpl)
            return null;

        var lockHash = tpl.UseDesktopImageForLockScreen ? tpl.DesktopSha256Hash : tpl.LockScreenSha256Hash;
        var tplStamp = (tpl.UpdatedAtUtc ?? tpl.CreatedAtUtc).ToString("O");
        var ruleStamp = (wpRule.UpdatedAtUtc ?? wpRule.CreatedAtUtc).ToString("O");
        return ComputeSha256(
            $"{tpl.Id}:{tpl.WallpaperStyle}:{tpl.DesktopSha256Hash}:{tpl.UseDesktopImageForLockScreen}:{lockHash}:{tplStamp}:{wpRule.Id}:{ruleStamp}");
    }

    private static string? BuildWallpaperReason(
        DeviceConfigurationRule? wpRule,
        DeviceConfigurationRule? futureWpRule,
        WallpaperApplyStatus status,
        string? errorMsg,
        bool conflictDetected,
        string? conflictDetails,
        bool isOnline,
        string? expectedHash,
        string? appliedHash,
        DateTime? lastCheckedAtUtc)
    {
        if (wpRule?.IsResetRule == true)
            return "Overridden – Reset rule is active on this device";
        if (status == WallpaperApplyStatus.Applied && string.Equals(expectedHash, appliedHash, StringComparison.OrdinalIgnoreCase))
            return null;
        if (conflictDetected && status == WallpaperApplyStatus.ConflictDetected)
            return errorMsg ?? conflictDetails ?? "ConflictDetected – Locked by external policy key";
        if (status == WallpaperApplyStatus.Failed)
            return errorMsg ?? "Failed – Agent reported an error";
        if (wpRule != null && !string.Equals(expectedHash, appliedHash, StringComparison.OrdinalIgnoreCase))
        {
            if (!string.IsNullOrWhiteSpace(errorMsg) && status == WallpaperApplyStatus.Pending)
                return errorMsg;
            if (!isOnline)
                return "Offline – Waiting for device to come online and sync";
            return lastCheckedAtUtc == null
                ? "Pending – Waiting for first agent check-in"
                : "Pending – Rule updated; waiting for next agent poll";
        }
        if (wpRule == null && futureWpRule != null)
            return $"Scheduled – Due at {futureWpRule.ScheduledAtUtc:yyyy-MM-dd HH:mm} UTC";
        if (wpRule == null)
            return "Not configured";
        return errorMsg;
    }

    private static string? BuildLockScreenReason(
        DeviceConfigurationRule? wpRule,
        DeviceConfigurationRule? futureWpRule,
        WallpaperApplyStatus status,
        string? errorMsg,
        bool conflictDetected,
        string? conflictDetails,
        bool isOnline,
        string? expectedHash,
        string? appliedHash,
        DateTime? lastCheckedAtUtc)
    {
        if (wpRule?.IsResetRule == true)
            return "Overridden – Reset rule is active on this device";
        if (status == WallpaperApplyStatus.Applied && string.Equals(expectedHash, appliedHash, StringComparison.OrdinalIgnoreCase))
            return errorMsg; // e.g. user-level note on Pro/Home
        if (status == WallpaperApplyStatus.Unsupported)
            return errorMsg ?? "Unsupported – Lock screen policy lock requires Enterprise/Education";
        if (conflictDetected && status == WallpaperApplyStatus.ConflictDetected)
            return errorMsg ?? conflictDetails ?? "ConflictDetected – Locked by external policy key";
        if (status == WallpaperApplyStatus.Failed)
            return errorMsg ?? "Failed – Lock screen apply error";
        if (wpRule != null && wpRule.WallpaperTemplate is { UseDesktopImageForLockScreen: false, LockScreenStoragePath: null })
            return "Not configured on template";
        if (wpRule != null && !string.Equals(expectedHash, appliedHash, StringComparison.OrdinalIgnoreCase))
        {
            if (!isOnline)
                return "Offline – Waiting for device to come online and sync";
            return lastCheckedAtUtc == null
                ? "Pending – Waiting for first agent check-in"
                : "Pending – Waiting for next agent poll";
        }
        if (wpRule == null && futureWpRule != null)
            return $"Scheduled – Due at {futureWpRule.ScheduledAtUtc:yyyy-MM-dd HH:mm} UTC";
        return errorMsg;
    }

    private static string? BuildScreenLockReason(
        DeviceConfigurationRule? slRule,
        DeviceConfigurationRule? futureSlRule,
        ScreenLockApplyStatus status,
        string? errorMsg,
        bool conflictDetected,
        string? conflictDetails,
        bool isOnline,
        DateTime? lastCheckedAtUtc)
    {
        if (slRule?.IsResetRule == true)
            return "Overridden – Reset rule is active on this device";
        if (status == ScreenLockApplyStatus.Applied)
            return null;
        if (conflictDetected && status == ScreenLockApplyStatus.ConflictDetected)
            return errorMsg ?? conflictDetails ?? "ConflictDetected – Locked by external policy key";
        if (status == ScreenLockApplyStatus.Failed)
            return errorMsg ?? "Failed – Screen lock policy error";
        if (slRule != null && status == ScreenLockApplyStatus.Pending)
        {
            if (!string.IsNullOrWhiteSpace(errorMsg))
                return errorMsg;
            if (!isOnline)
                return "Offline – Waiting for device to come online and sync";
            return lastCheckedAtUtc == null
                ? "Pending – Waiting for first agent check-in"
                : "Pending – Waiting for next agent poll";
        }
        if (slRule == null && futureSlRule != null)
            return $"Scheduled – Due at {futureSlRule.ScheduledAtUtc:yyyy-MM-dd HH:mm} UTC";
        if (slRule == null)
            return "Not configured";
        return errorMsg;
    }
}
