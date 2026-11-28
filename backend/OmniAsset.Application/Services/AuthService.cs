using Microsoft.EntityFrameworkCore;
using OmniAsset.Application.Common;
using OmniAsset.Application.DTOs;
using OmniAsset.Domain.Entities;
using OmniAsset.Domain.Enums;

namespace OmniAsset.Application.Services;

public interface IAuthService
{
    Task<LoginResponse> LoginAsync(LoginRequest request);
    Task<PlatformLoginResponse> PlatformLoginAsync(PlatformLoginRequest request);
    Task<LoginResponse> RefreshTokenAsync(RefreshTokenRequest request);
    Task<UserDto> GetCurrentUserProfileAsync();
}

public class AuthService : IAuthService
{
    private readonly IAppDbContext _db;
    private readonly IPasswordHasher _passwordHasher;
    private readonly IJwtTokenService _jwtTokenService;
    private readonly ITenantContext _tenantContext;
    private readonly IAuditService _auditService;

    public AuthService(
        IAppDbContext db,
        IPasswordHasher passwordHasher,
        IJwtTokenService jwtTokenService,
        ITenantContext tenantContext,
        IAuditService auditService)
    {
        _db = db;
        _passwordHasher = passwordHasher;
        _jwtTokenService = jwtTokenService;
        _tenantContext = tenantContext;
        _auditService = auditService;
    }

    public async Task<LoginResponse> LoginAsync(LoginRequest request)
    {
        var email = request.Email.Trim().ToLowerInvariant();
        var user = await _db.Users
            .IgnoreQueryFilters()
            .Include(u => u.Memberships)
                .ThenInclude(m => m.Tenant)
            .FirstOrDefaultAsync(u => u.Email == email && u.IsActive);

        if (user == null || !_passwordHasher.VerifyPassword(request.Password, user.PasswordHash))
            throw new UnauthorizedException("Invalid email or password.");

        var activeMemberships = user.Memberships
            .Where(m => m.IsActive && m.Tenant.Status == TenantStatus.Active)
            .ToList();

        if (activeMemberships.Count == 0)
            throw new UnauthorizedException("User has no active tenant memberships.");

        TenantUserMembership selectedMembership;
        if (!string.IsNullOrWhiteSpace(request.TenantKey))
        {
            var requestedKey = request.TenantKey.Trim().ToLowerInvariant();
            selectedMembership = activeMemberships.FirstOrDefault(m => m.Tenant.TenantKey.ToLower() == requestedKey)
                ?? throw new UnauthorizedException($"You are not a member of tenant '{request.TenantKey}'.");
        }
        else
        {
            selectedMembership = activeMemberships.First();
        }

        var accessToken = _jwtTokenService.GenerateAccessToken(user, selectedMembership.TenantId, selectedMembership.Role);
        var refreshTokenString = _jwtTokenService.GenerateRefreshToken();

        var refreshToken = new RefreshToken
        {
            Id = Guid.NewGuid(),
            UserId = user.Id,
            Token = refreshTokenString,
            ExpiresAtUtc = DateTime.UtcNow.AddDays(7),
            IsRevoked = false,
            CreatedAtUtc = DateTime.UtcNow
        };
        _db.RefreshTokens.Add(refreshToken);

        user.LastLoginUtc = DateTime.UtcNow;
        await _db.SaveChangesAsync();

        var activeTenantSummary = new TenantSummaryDto(
            selectedMembership.Tenant.Id,
            selectedMembership.Tenant.TenantKey,
            selectedMembership.Tenant.Name,
            selectedMembership.Tenant.DisplayName,
            selectedMembership.Tenant.Status,
            selectedMembership.Role
        );

        var availableTenants = activeMemberships.Select(m => new TenantSummaryDto(
            m.Tenant.Id,
            m.Tenant.TenantKey,
            m.Tenant.Name,
            m.Tenant.DisplayName,
            m.Tenant.Status,
            m.Role
        )).ToList();

        var userDto = new UserDto(user.Id, user.Email, user.FullName, user.PhoneNumber, selectedMembership.Role);

        return new LoginResponse(
            accessToken,
            refreshTokenString,
            DateTime.UtcNow.AddMinutes(15),
            userDto,
            activeTenantSummary,
            availableTenants
        );
    }

    public async Task<PlatformLoginResponse> PlatformLoginAsync(PlatformLoginRequest request)
    {
        var email = request.Email.Trim().ToLowerInvariant();
        var platformUser = await _db.PlatformUsers
            .FirstOrDefaultAsync(u => u.Email == email && u.IsActive);

        if (platformUser == null || !_passwordHasher.VerifyPassword(request.Password, platformUser.PasswordHash))
            throw new UnauthorizedException("Invalid platform operator credentials.");

        var accessToken = _jwtTokenService.GeneratePlatformAccessToken(platformUser);
        var refreshTokenString = _jwtTokenService.GenerateRefreshToken();

        platformUser.LastLoginUtc = DateTime.UtcNow;
        await _db.SaveChangesAsync();

        await _auditService.LogPlatformActivityAsync("PlatformLogin", null, $"Platform operator '{platformUser.Email}' authenticated.");

        return new PlatformLoginResponse(
            accessToken,
            refreshTokenString,
            DateTime.UtcNow.AddHours(2),
            platformUser.Email,
            platformUser.FullName,
            platformUser.Role
        );
    }

    public async Task<LoginResponse> RefreshTokenAsync(RefreshTokenRequest request)
    {
        var tokenRecord = await _db.RefreshTokens
            .IgnoreQueryFilters()
            .Include(t => t.User)
                .ThenInclude(u => u.Memberships)
                    .ThenInclude(m => m.Tenant)
            .FirstOrDefaultAsync(t => t.Token == request.RefreshToken && !t.IsRevoked);

        if (tokenRecord == null || tokenRecord.ExpiresAtUtc < DateTime.UtcNow)
            throw new UnauthorizedException("Refresh token is invalid or expired.");

        var user = tokenRecord.User;
        if (!user.IsActive)
            throw new UnauthorizedException("User account is inactive.");

        var activeMemberships = user.Memberships
            .Where(m => m.IsActive && m.Tenant.Status == TenantStatus.Active)
            .ToList();

        if (activeMemberships.Count == 0)
            throw new UnauthorizedException("No active tenant memberships available.");

        // Revoke current refresh token and issue new one
        tokenRecord.IsRevoked = true;
        var newRefreshToken = _jwtTokenService.GenerateRefreshToken();
        tokenRecord.ReplacedByToken = newRefreshToken;

        var newRefreshTokenRecord = new RefreshToken
        {
            Id = Guid.NewGuid(),
            UserId = user.Id,
            Token = newRefreshToken,
            ExpiresAtUtc = DateTime.UtcNow.AddDays(7),
            IsRevoked = false,
            CreatedAtUtc = DateTime.UtcNow
        };
        _db.RefreshTokens.Add(newRefreshTokenRecord);

        // Default to first active membership or tenant context if available
        var selectedMembership = activeMemberships.First();
        var accessToken = _jwtTokenService.GenerateAccessToken(user, selectedMembership.TenantId, selectedMembership.Role);

        await _db.SaveChangesAsync();

        var activeTenantSummary = new TenantSummaryDto(
            selectedMembership.Tenant.Id,
            selectedMembership.Tenant.TenantKey,
            selectedMembership.Tenant.Name,
            selectedMembership.Tenant.DisplayName,
            selectedMembership.Tenant.Status,
            selectedMembership.Role
        );

        var availableTenants = activeMemberships.Select(m => new TenantSummaryDto(
            m.Tenant.Id,
            m.Tenant.TenantKey,
            m.Tenant.Name,
            m.Tenant.DisplayName,
            m.Tenant.Status,
            m.Role
        )).ToList();

        return new LoginResponse(
            accessToken,
            newRefreshToken,
            DateTime.UtcNow.AddMinutes(15),
            new UserDto(user.Id, user.Email, user.FullName, user.PhoneNumber, selectedMembership.Role),
            activeTenantSummary,
            availableTenants
        );
    }

    public async Task<UserDto> GetCurrentUserProfileAsync()
    {
        if (_tenantContext.CurrentUserId == null)
            throw new UnauthorizedException();

        var user = await _db.Users.FirstOrDefaultAsync(u => u.Id == _tenantContext.CurrentUserId);
        if (user == null)
            throw new NotFoundException(nameof(User), _tenantContext.CurrentUserId);

        return new UserDto(user.Id, user.Email, user.FullName, user.PhoneNumber, _tenantContext.CurrentTenantRole);
    }
}
