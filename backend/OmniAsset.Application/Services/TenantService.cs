using Microsoft.EntityFrameworkCore;
using OmniAsset.Application.Common;
using OmniAsset.Application.DTOs;
using OmniAsset.Domain.Entities;
using OmniAsset.Domain.Enums;

namespace OmniAsset.Application.Services;

public interface ITenantService
{
    Task<TenantDetailDto> CreateTenantAsync(CreateTenantRequest request);
    Task<TenantDetailDto> UpdateTenantAsync(Guid id, UpdateTenantRequest request);
    Task<TenantDetailDto> GetTenantByIdAsync(Guid id);
    Task<TenantDetailDto?> GetTenantByKeyAsync(string tenantKey);
    Task<List<TenantSummaryDto>> GetAllTenantsAsync();
    Task<PagedResult<TenantDetailDto>> GetTenantsPagedAsync(TenantQueryParameters query);
    Task<TenantSettingsDto> GetTenantSettingsAsync(Guid tenantId);
    Task<TenantSettingsDto> UpdateTenantSettingsAsync(Guid tenantId, UpdateTenantSettingsRequest request);
    Task SetTenantStatusAsync(Guid id, TenantStatus status);
    Task<TenantUserDto> AssignTenantAdminAsync(Guid tenantId, AssignTenantAdminRequest request);
    Task<List<TenantUserDto>> GetTenantUsersAsync(Guid tenantId);
    Task<TenantUserDto> AddTenantTeamMemberAsync(AddTenantTeamMemberRequest request);
    Task<List<TenantUserDto>> GetCurrentTenantTeamAsync();
    Task<FeatureSettingsDto> UpdateTenantFeaturesAsync(Guid tenantId, FeatureSettingsDto features);
    Task<List<TenantDetailDto>> SeedDevelopmentCompaniesAsync();
}

public class TenantService : ITenantService
{
    private readonly IAppDbContext _db;
    private readonly IPasswordHasher _passwordHasher;
    private readonly IAuditService _auditService;
    private readonly ITenantContext _tenantContext;

    public TenantService(
        IAppDbContext db,
        IPasswordHasher passwordHasher,
        IAuditService auditService,
        ITenantContext tenantContext)
    {
        _db = db;
        _passwordHasher = passwordHasher;
        _auditService = auditService;
        _tenantContext = tenantContext;
    }

    public async Task<TenantDetailDto> CreateTenantAsync(CreateTenantRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.TenantKey))
            throw new ValidationException("Tenant key is required.");

        var normalizedKey = request.TenantKey.Trim().ToLowerInvariant();
        var exists = await _db.Tenants.AnyAsync(t => t.TenantKey.ToLower() == normalizedKey);
        if (exists)
            throw new ConflictException($"Tenant key '{request.TenantKey}' is already taken.");

        var tenantId = Guid.NewGuid();

        var tenant = new Tenant
        {
            Id = tenantId,
            TenantKey = normalizedKey,
            Name = request.Name.Trim(),
            DisplayName = request.DisplayName.Trim(),
            Status = TenantStatus.Active,
            LogoUrl = request.LogoUrl,
            PrimaryDomain = request.PrimaryDomain,
            TimeZone = string.IsNullOrWhiteSpace(request.TimeZone) ? "UTC" : request.TimeZone,
            Locale = string.IsNullOrWhiteSpace(request.Locale) ? "en-US" : request.Locale,
            CreatedAtUtc = DateTime.UtcNow
        };

        var settings = new TenantSettings
        {
            Id = Guid.NewGuid(),
            TenantId = tenantId,
            AssetTagPrefix = string.IsNullOrWhiteSpace(request.AssetTagPrefix) ? "ASSET" : request.AssetTagPrefix.Trim(),
            HeartbeatIntervalSeconds = request.HeartbeatIntervalSeconds > 0 ? request.HeartbeatIntervalSeconds : 60,
            LocationPollingIntervalMinutes = 5,
            DataRetentionDays = 90,
            AllowIpGeolocationFallback = true,
            NotifyOnDeviceOffline = true,
            PrimaryContactEmail = request.AdminEmail.Trim(),
            CreatedAtUtc = DateTime.UtcNow
        };

        var features = new FeatureSettings
        {
            Id = Guid.NewGuid(),
            TenantId = tenantId,
            EnableEndpointMonitoring = true,
            EnableLocationTracking = true,
            EnableEmployeeDirectory = true,
            EnableCsvExport = true,
            EnableSignalRLiveUpdates = true,
            CreatedAtUtc = DateTime.UtcNow
        };

        // Create initial Tenant Administrator
        var adminUser = new User
        {
            Id = Guid.NewGuid(),
            Email = request.AdminEmail.Trim().ToLowerInvariant(),
            FullName = request.AdminFullName.Trim(),
            PasswordHash = _passwordHasher.HashPassword(request.AdminPassword),
            IsActive = true,
            CreatedAtUtc = DateTime.UtcNow
        };

        var membership = new TenantUserMembership
        {
            Id = Guid.NewGuid(),
            TenantId = tenantId,
            UserId = adminUser.Id,
            Role = TenantRole.TenantAdmin,
            IsActive = true,
            JoinedAtUtc = DateTime.UtcNow
        };

        _db.Tenants.Add(tenant);
        _db.TenantSettings.Add(settings);
        _db.FeatureSettings.Add(features);
        _db.Users.Add(adminUser);
        _db.TenantUserMemberships.Add(membership);

        await _db.SaveChangesAsync();

        await _auditService.LogPlatformActivityAsync(
            "CreateTenant",
            tenantId,
            $"Provisioned new tenant '{tenant.DisplayName}' ({tenant.TenantKey}) with admin '{adminUser.Email}'"
        );

        return new TenantDetailDto(
            tenant.Id,
            tenant.TenantKey,
            tenant.Name,
            tenant.DisplayName,
            tenant.Status,
            tenant.LogoUrl,
            tenant.PrimaryDomain,
            tenant.TimeZone,
            tenant.Locale,
            tenant.CreatedAtUtc,
            MapSettings(settings),
            MapFeatures(features),
            0, 0, 0
        );
    }

    public async Task<TenantDetailDto> UpdateTenantAsync(Guid id, UpdateTenantRequest request)
    {
        var tenant = await _db.Tenants
            .Include(t => t.Settings)
            .Include(t => t.Features)
            .FirstOrDefaultAsync(t => t.Id == id);

        if (tenant == null)
            throw new NotFoundException(nameof(Tenant), id);

        if (!string.IsNullOrWhiteSpace(request.Name))
            tenant.Name = request.Name.Trim();

        tenant.DisplayName = request.DisplayName.Trim();
        tenant.LogoUrl = request.LogoUrl;
        tenant.PrimaryDomain = request.PrimaryDomain;
        tenant.TimeZone = request.TimeZone;
        tenant.Locale = request.Locale;
        tenant.Status = request.Status;
        tenant.UpdatedAtUtc = DateTime.UtcNow;

        if (request.Features != null && tenant.Features != null)
        {
            tenant.Features.EnableEndpointMonitoring = request.Features.EnableEndpointMonitoring;
            tenant.Features.EnableLocationTracking = request.Features.EnableLocationTracking;
            tenant.Features.EnableEmployeeDirectory = request.Features.EnableEmployeeDirectory;
            tenant.Features.EnableCsvExport = request.Features.EnableCsvExport;
            tenant.Features.EnableSignalRLiveUpdates = request.Features.EnableSignalRLiveUpdates;
            tenant.Features.UpdatedAtUtc = DateTime.UtcNow;
        }

        await _db.SaveChangesAsync();

        await _auditService.LogPlatformActivityAsync("UpdateTenant", id, $"Updated tenant '{tenant.TenantKey}'");

        return await GetTenantByIdAsync(id);
    }

    public async Task<TenantDetailDto> GetTenantByIdAsync(Guid id)
    {
        var tenant = await _db.Tenants
            .Include(t => t.Settings)
            .Include(t => t.Features)
            .FirstOrDefaultAsync(t => t.Id == id);

        if (tenant == null)
            throw new NotFoundException(nameof(Tenant), id);

        var deviceCount = await _db.Devices.CountAsync(d => d.TenantId == id);
        var assetCount = await _db.Assets.CountAsync(a => a.TenantId == id);
        var empCount = await _db.Employees.CountAsync(e => e.TenantId == id);

        return new TenantDetailDto(
            tenant.Id,
            tenant.TenantKey,
            tenant.Name,
            tenant.DisplayName,
            tenant.Status,
            tenant.LogoUrl,
            tenant.PrimaryDomain,
            tenant.TimeZone,
            tenant.Locale,
            tenant.CreatedAtUtc,
            MapSettings(tenant.Settings),
            MapFeatures(tenant.Features),
            deviceCount,
            assetCount,
            empCount
        );
    }

    public async Task<TenantDetailDto?> GetTenantByKeyAsync(string tenantKey)
    {
        var tenant = await _db.Tenants
            .Include(t => t.Settings)
            .Include(t => t.Features)
            .FirstOrDefaultAsync(t => t.TenantKey.ToLower() == tenantKey.ToLower());

        if (tenant == null) return null;
        return await GetTenantByIdAsync(tenant.Id);
    }

    public async Task<List<TenantSummaryDto>> GetAllTenantsAsync()
    {
        return await _db.Tenants
            .Select(t => new TenantSummaryDto(
                t.Id,
                t.TenantKey,
                t.Name,
                t.DisplayName,
                t.Status,
                TenantRole.TenantAdmin
            ))
            .ToListAsync();
    }

    public async Task<PagedResult<TenantDetailDto>> GetTenantsPagedAsync(TenantQueryParameters query)
    {
        var q = _db.Tenants
            .Include(t => t.Settings)
            .Include(t => t.Features)
            .AsQueryable();

        if (!string.IsNullOrWhiteSpace(query.Search))
        {
            var search = query.Search.Trim().ToLower();
            q = q.Where(t => t.Name.ToLower().Contains(search) ||
                             t.DisplayName.ToLower().Contains(search) ||
                             t.TenantKey.ToLower().Contains(search) ||
                             (t.PrimaryDomain != null && t.PrimaryDomain.ToLower().Contains(search)));
        }

        if (query.Status.HasValue)
        {
            q = q.Where(t => t.Status == query.Status.Value);
        }

        q = (query.SortBy?.ToLower()) switch
        {
            "name" => query.SortDescending ? q.OrderByDescending(t => t.Name) : q.OrderBy(t => t.Name),
            "displayname" => query.SortDescending ? q.OrderByDescending(t => t.DisplayName) : q.OrderBy(t => t.DisplayName),
            "tenantkey" => query.SortDescending ? q.OrderByDescending(t => t.TenantKey) : q.OrderBy(t => t.TenantKey),
            "status" => query.SortDescending ? q.OrderByDescending(t => t.Status) : q.OrderBy(t => t.Status),
            _ => query.SortDescending ? q.OrderBy(t => t.CreatedAtUtc) : q.OrderByDescending(t => t.CreatedAtUtc)
        };

        var totalCount = await q.CountAsync();
        var page = query.Page > 0 ? query.Page : 1;
        var pageSize = query.PageSize > 0 ? query.PageSize : 50;
        var totalPages = (int)Math.Ceiling((double)totalCount / pageSize);

        var tenants = await q.Skip((page - 1) * pageSize).Take(pageSize).ToListAsync();

        var tenantIds = tenants.Select(t => t.Id).ToList();
        var deviceCounts = await _db.Devices.Where(d => tenantIds.Contains(d.TenantId)).GroupBy(d => d.TenantId).Select(g => new { TenantId = g.Key, Count = g.Count() }).ToDictionaryAsync(g => g.TenantId, g => g.Count);
        var assetCounts = await _db.Assets.Where(a => tenantIds.Contains(a.TenantId)).GroupBy(a => a.TenantId).Select(g => new { TenantId = g.Key, Count = g.Count() }).ToDictionaryAsync(g => g.TenantId, g => g.Count);
        var employeeCounts = await _db.Employees.Where(e => tenantIds.Contains(e.TenantId)).GroupBy(e => e.TenantId).Select(g => new { TenantId = g.Key, Count = g.Count() }).ToDictionaryAsync(g => g.TenantId, g => g.Count);

        var dtos = tenants.Select(t => new TenantDetailDto(
            t.Id,
            t.TenantKey,
            t.Name,
            t.DisplayName,
            t.Status,
            t.LogoUrl,
            t.PrimaryDomain,
            t.TimeZone,
            t.Locale,
            t.CreatedAtUtc,
            MapSettings(t.Settings),
            MapFeatures(t.Features),
            deviceCounts.GetValueOrDefault(t.Id, 0),
            assetCounts.GetValueOrDefault(t.Id, 0),
            employeeCounts.GetValueOrDefault(t.Id, 0)
        )).ToList();

        return new PagedResult<TenantDetailDto>(dtos, totalCount, page, pageSize, totalPages);
    }

    public async Task<TenantSettingsDto> GetTenantSettingsAsync(Guid tenantId)
    {
        var s = await _db.TenantSettings.FirstOrDefaultAsync(ts => ts.TenantId == tenantId);
        if (s == null)
            throw new NotFoundException(nameof(TenantSettings), tenantId);

        return MapSettings(s);
    }

    public async Task<TenantSettingsDto> UpdateTenantSettingsAsync(Guid tenantId, UpdateTenantSettingsRequest req)
    {
        if (req.LocationPollingIntervalMinutes is < 5 or > 1440)
            throw new ValidationException("Location polling interval must be between 5 and 1440 minutes.");

        var s = await _db.TenantSettings.FirstOrDefaultAsync(ts => ts.TenantId == tenantId);
        if (s == null)
            throw new NotFoundException(nameof(TenantSettings), tenantId);

        s.AssetTagPrefix = req.AssetTagPrefix;
        s.AssetIdRegexPattern = req.AssetIdRegexPattern;
        s.EnforceHostnameNormalization = req.EnforceHostnameNormalization;
        s.HeartbeatIntervalSeconds = req.HeartbeatIntervalSeconds;
        s.LocationPollingIntervalMinutes = req.LocationPollingIntervalMinutes;
        s.DataRetentionDays = req.DataRetentionDays;
        s.AllowIpGeolocationFallback = req.AllowIpGeolocationFallback;
        s.NotifyOnDeviceOffline = req.NotifyOnDeviceOffline;
        s.PrimaryContactEmail = req.PrimaryContactEmail;
        s.UpdatedAtUtc = DateTime.UtcNow;

        await _db.SaveChangesAsync();
        return MapSettings(s);
    }

    public async Task SetTenantStatusAsync(Guid id, TenantStatus status)
    {
        var tenant = await _db.Tenants.FirstOrDefaultAsync(t => t.Id == id);
        if (tenant == null)
            throw new NotFoundException(nameof(Tenant), id);

        tenant.Status = status;
        tenant.UpdatedAtUtc = DateTime.UtcNow;
        await _db.SaveChangesAsync();

        await _auditService.LogPlatformActivityAsync("SetTenantStatus", id, $"Tenant '{tenant.TenantKey}' status changed to {status}");
    }

    public async Task<TenantUserDto> AssignTenantAdminAsync(Guid tenantId, AssignTenantAdminRequest request)
    {
        var tenant = await _db.Tenants.FirstOrDefaultAsync(t => t.Id == tenantId);
        if (tenant == null)
            throw new NotFoundException(nameof(Tenant), tenantId);

        var email = request.Email.Trim().ToLowerInvariant();
        var user = await _db.Users
            .IgnoreQueryFilters()
            .FirstOrDefaultAsync(u => u.Email == email);

        if (user == null)
        {
            user = new User
            {
                Id = Guid.NewGuid(),
                Email = email,
                FullName = request.FullName.Trim(),
                PasswordHash = _passwordHasher.HashPassword(request.Password),
                IsActive = true,
                CreatedAtUtc = DateTime.UtcNow
            };
            _db.Users.Add(user);
        }

        var membership = await _db.TenantUserMemberships
            .IgnoreQueryFilters()
            .FirstOrDefaultAsync(m => m.TenantId == tenantId && m.UserId == user.Id);

        if (membership == null)
        {
            membership = new TenantUserMembership
            {
                Id = Guid.NewGuid(),
                TenantId = tenantId,
                UserId = user.Id,
                Role = request.Role,
                IsActive = true,
                JoinedAtUtc = DateTime.UtcNow
            };
            _db.TenantUserMemberships.Add(membership);
        }
        else
        {
            membership.Role = request.Role;
            membership.IsActive = true;
        }

        await _db.SaveChangesAsync();

        await _auditService.LogPlatformActivityAsync(
            "AssignTenantAdmin",
            tenantId,
            $"Assigned user '{user.Email}' as {request.Role} in tenant '{tenant.DisplayName}'"
        );

        return new TenantUserDto(
            user.Id,
            user.Email,
            user.FullName,
            membership.Role,
            user.IsActive && membership.IsActive,
            membership.JoinedAtUtc
        );
    }

    public async Task<List<TenantUserDto>> GetTenantUsersAsync(Guid tenantId)
    {
        var memberships = await _db.TenantUserMemberships
            .IgnoreQueryFilters()
            .Include(m => m.User)
            .Where(m => m.TenantId == tenantId)
            .ToListAsync();

        return memberships.Select(m => new TenantUserDto(
            m.User.Id,
            m.User.Email,
            m.User.FullName,
            m.Role,
            m.User.IsActive && m.IsActive,
            m.JoinedAtUtc
        )).ToList();
    }

    public async Task<TenantUserDto> AddTenantTeamMemberAsync(AddTenantTeamMemberRequest request)
    {
        var tenantId = RequireTenantManager();
        if (request.Role is not (TenantRole.ItExecutive or TenantRole.ItSupport))
            throw new ValidationException("IT Managers can add only IT Executive or Helpdesk users.");
        if (string.IsNullOrWhiteSpace(request.Email) ||
            string.IsNullOrWhiteSpace(request.FullName) ||
            string.IsNullOrWhiteSpace(request.Password))
            throw new ValidationException("Name, email, and a temporary password are required.");

        var email = request.Email.Trim().ToLowerInvariant();
        var user = await _db.Users.IgnoreQueryFilters().FirstOrDefaultAsync(item => item.Email == email);
        if (user is null)
        {
            user = new User
            {
                Id = Guid.NewGuid(),
                Email = email,
                FullName = request.FullName.Trim(),
                PasswordHash = _passwordHasher.HashPassword(request.Password),
                IsActive = true,
                CreatedAtUtc = DateTime.UtcNow
            };
            _db.Users.Add(user);
        }

        var existingMembership = await _db.TenantUserMemberships.IgnoreQueryFilters()
            .FirstOrDefaultAsync(membership => membership.TenantId == tenantId && membership.UserId == user.Id);
        if (existingMembership is not null)
            throw new ConflictException("This email already belongs to a user in the organization.");

        var membership = new TenantUserMembership
        {
            Id = Guid.NewGuid(),
            TenantId = tenantId,
            UserId = user.Id,
            Role = request.Role,
            IsActive = true,
            JoinedAtUtc = DateTime.UtcNow
        };
        _db.TenantUserMemberships.Add(membership);
        await _db.SaveChangesAsync();

        await _auditService.LogTenantActivityAsync(
            "AddTenantTeamMember",
            nameof(TenantUserMembership),
            membership.Id.ToString(),
            null,
            new { user.Email, Role = request.Role });

        return new TenantUserDto(
            user.Id,
            user.Email,
            user.FullName,
            membership.Role,
            user.IsActive && membership.IsActive,
            membership.JoinedAtUtc);
    }

    public Task<List<TenantUserDto>> GetCurrentTenantTeamAsync()
    {
        var tenantId = RequireTenantManager();
        return GetTenantUsersAsync(tenantId);
    }

    public async Task<FeatureSettingsDto> UpdateTenantFeaturesAsync(Guid tenantId, FeatureSettingsDto req)
    {
        var f = await _db.FeatureSettings.FirstOrDefaultAsync(fs => fs.TenantId == tenantId);
        if (f == null)
            throw new NotFoundException(nameof(FeatureSettings), tenantId);

        f.EnableEndpointMonitoring = req.EnableEndpointMonitoring;
        f.EnableLocationTracking = req.EnableLocationTracking;
        f.EnableEmployeeDirectory = req.EnableEmployeeDirectory;
        f.EnableCsvExport = req.EnableCsvExport;
        f.EnableSignalRLiveUpdates = req.EnableSignalRLiveUpdates;
        f.UpdatedAtUtc = DateTime.UtcNow;

        await _db.SaveChangesAsync();

        await _auditService.LogPlatformActivityAsync("UpdateTenantFeatures", tenantId, $"Updated module features for tenant");

        return MapFeatures(f);
    }

    public async Task<List<TenantDetailDto>> SeedDevelopmentCompaniesAsync()
    {
        // Example list of companies for initial dev configuration.
        // Explicitly excludes "XYZ technologies ltd" per non-negotiable requirement.
        var candidateCompanies = new[]
        {
            "Beckhaul Digital Technologies Private Limited",
            "Bluecrats India Private Limited",
            "Corsis Industries Private Limited",
            "Fiber Force Private Limited",
            "Infocrats Private Limited",
            "Maan-Pratap Mobilities Private Limited",
            "NexGen Digital Infrastructures Pvt Ltd",
            "Nexgen Energies Private Limited",
            "PRATAP NEXGEN CARS PRIVATE LIMITED",
            "Pratap Academy of Learning and Science",
            "Pratap Autocom Private Limited",
            "Pratap Cars Private Limited",
            "Pratap Corsis Technologies Private Limited",
            "Pratap Diesels Private Limited",
            "Pratap Digital Communications Private Limited",
            "Pratap Energy Solutions Private Limited",
            "Pratap Foundations Private Limited",
            "Pratap Globezone Technologies Private Limited",
            "Pratap Industries Private Limited",
            "Pratap Infracreations Private Limited",
            "Pratap Life Science Technologies Private Limited",
            "Pratap Motorrad Private Limited",
            "Pratap Technocrats Private Limited",
            "Pratap Voitures Private Limited",
            "Telecrats India Private Limited",
            "Voltters Technologies Private Limited"
        };

        var createdTenants = new List<TenantDetailDto>();

        // Distinct check
        var uniqueNames = candidateCompanies
            .Where(name => !name.Contains("XYZ", StringComparison.OrdinalIgnoreCase))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        foreach (var legalName in uniqueNames)
        {
            // Derive a unique clean TenantKey
            var tenantKey = GenerateTenantKey(legalName);

            // Skip if tenant key or legal name already exists
            var exists = await _db.Tenants.AnyAsync(t => t.TenantKey.ToLower() == tenantKey || t.Name.ToLower() == legalName.ToLower());
            if (exists)
            {
                var existing = await _db.Tenants.FirstOrDefaultAsync(t => t.TenantKey.ToLower() == tenantKey || t.Name.ToLower() == legalName.ToLower());
                if (existing != null)
                {
                    createdTenants.Add(await GetTenantByIdAsync(existing.Id));
                }
                continue;
            }

            var displayName = DeriveDisplayName(legalName);
            var req = new CreateTenantRequest(
                TenantKey: tenantKey,
                Name: legalName,
                DisplayName: displayName,
                AdminEmail: $"admin@{tenantKey}.local",
                AdminFullName: $"{displayName} Admin",
                AdminPassword: "DevCompanySecure2026!",
                AssetTagPrefix: DerivePrefix(displayName),
                HeartbeatIntervalSeconds: 60
            );

            var created = await CreateTenantAsync(req);
            createdTenants.Add(created);
        }

        return createdTenants;
    }

    private static string GenerateTenantKey(string name)
    {
        var cleaned = name
            .Replace("Private Limited", "", StringComparison.OrdinalIgnoreCase)
            .Replace("Pvt Ltd", "", StringComparison.OrdinalIgnoreCase)
            .Replace("Pvt. Ltd.", "", StringComparison.OrdinalIgnoreCase)
            .Replace("Ltd.", "", StringComparison.OrdinalIgnoreCase)
            .Replace("Ltd", "", StringComparison.OrdinalIgnoreCase)
            .Trim();

        var words = cleaned.Split(new[] { ' ', '-', '_' }, StringSplitOptions.RemoveEmptyEntries);
        var key = string.Join("-", words).ToLowerInvariant();

        // Keep alphanumeric and dash only
        var validChars = key.Where(c => char.IsLetterOrDigit(c) || c == '-').ToArray();
        var result = new string(validChars).Trim('-');
        return string.IsNullOrWhiteSpace(result) ? "company-" + Guid.NewGuid().ToString("N")[..6] : result;
    }

    private static string DeriveDisplayName(string name)
    {
        var cleaned = name
            .Replace("Private Limited", "", StringComparison.OrdinalIgnoreCase)
            .Replace("Pvt Ltd", "", StringComparison.OrdinalIgnoreCase)
            .Replace("Pvt. Ltd.", "", StringComparison.OrdinalIgnoreCase)
            .Replace("Ltd.", "", StringComparison.OrdinalIgnoreCase)
            .Replace("Ltd", "", StringComparison.OrdinalIgnoreCase)
            .Trim();

        return string.IsNullOrWhiteSpace(cleaned) ? name : cleaned;
    }

    private static string DerivePrefix(string displayName)
    {
        var words = displayName.Split(new[] { ' ', '-' }, StringSplitOptions.RemoveEmptyEntries);
        if (words.Length == 1)
        {
            var w = words[0];
            return w.Length >= 4 ? w[..4].ToUpperInvariant() : w.ToUpperInvariant();
        }
        var initials = new string(words.Take(4).Select(w => char.ToUpperInvariant(w[0])).ToArray());
        return initials.Length >= 2 ? initials : "ASSET";
    }

    private static TenantSettingsDto MapSettings(TenantSettings? s)
    {
        if (s == null)
            return new("ASSET", "^[A-Za-z0-9/_-]+$", true, 60, 5, 90, true, true, "admin@omniasset.local");

        return new(s.AssetTagPrefix, s.AssetIdRegexPattern, s.EnforceHostnameNormalization,
            s.HeartbeatIntervalSeconds, s.LocationPollingIntervalMinutes, s.DataRetentionDays,
            s.AllowIpGeolocationFallback, s.NotifyOnDeviceOffline, s.PrimaryContactEmail);
    }

    private static FeatureSettingsDto MapFeatures(FeatureSettings? f)
    {
        if (f == null)
            return new(true, true, true, true, true);

        return new(f.EnableEndpointMonitoring, f.EnableLocationTracking, f.EnableEmployeeDirectory,
            f.EnableCsvExport, f.EnableSignalRLiveUpdates);
    }

    private Guid RequireTenantManager()
    {
        if (_tenantContext.IsPlatformAdmin ||
            _tenantContext.CurrentTenantRole is not (TenantRole.TenantAdmin or TenantRole.ItManager))
            throw new TenantIsolationException("IT Manager access is required.");

        return _tenantContext.CurrentTenantId
            ?? throw new TenantIsolationException("Tenant context is required.");
    }
}
