using Microsoft.EntityFrameworkCore;
using OmniAsset.Application.Common;
using OmniAsset.Domain.Entities;
using OmniAsset.Domain.Enums;

namespace OmniAsset.Infrastructure.Data;

public static class DbSeeder
{
    public static async Task SeedAsync(AppDbContext db, IPasswordHasher hasher)
    {
        // 1. One-time Platform Owner bootstrap (only executes if no platform user exists and explicit env vars are set)
        if (!await db.PlatformUsers.AnyAsync())
        {
            var envEmail = Environment.GetEnvironmentVariable("OMNIASSET_BOOTSTRAP_EMAIL");
            var envPass = Environment.GetEnvironmentVariable("OMNIASSET_BOOTSTRAP_PASSWORD");
            var envName = Environment.GetEnvironmentVariable("OMNIASSET_BOOTSTRAP_NAME");

            if (!string.IsNullOrWhiteSpace(envEmail) && !string.IsNullOrWhiteSpace(envPass))
            {
                var email = envEmail.Trim().ToLowerInvariant();
                var password = envPass.Trim();
                var fullName = !string.IsNullOrWhiteSpace(envName) ? envName.Trim() : "Platform Administrator";

                var platformOwner = new PlatformUser
                {
                    Id = Guid.NewGuid(),
                    Email = email,
                    FullName = fullName,
                    PasswordHash = hasher.HashPassword(password),
                    Role = PlatformRole.PlatformOwner,
                    IsActive = true,
                    CreatedAtUtc = DateTime.UtcNow
                };

                db.PlatformUsers.Add(platformOwner);

                var audit = new PlatformAuditLog
                {
                    Id = Guid.NewGuid(),
                    PlatformUserId = platformOwner.Id,
                    PlatformUserEmail = platformOwner.Email,
                    Action = "BootstrapPlatformOwner",
                    Details = $"One-time platform owner account initialized securely for '{email}'.",
                    CreatedAtUtc = DateTime.UtcNow
                };
                db.PlatformAuditLogs.Add(audit);
            }
        }

        // 2. Seed Default License Plans if none exist
        if (!await db.LicensePlans.AnyAsync())
        {
            db.LicensePlans.AddRange(
                new LicensePlan
                {
                    Id = Guid.NewGuid(),
                    Name = "Starter Tier",
                    Code = "STARTER",
                    MaxDevices = 50,
                    MaxAssets = 100,
                    MaxUsers = 10,
                    IsActive = true,
                    CreatedAtUtc = DateTime.UtcNow
                },
                new LicensePlan
                {
                    Id = Guid.NewGuid(),
                    Name = "Enterprise Tier",
                    Code = "ENTERPRISE",
                    MaxDevices = 1000,
                    MaxAssets = 2500,
                    MaxUsers = 100,
                    IsActive = true,
                    CreatedAtUtc = DateTime.UtcNow
                }
            );
        }

        await db.SaveChangesAsync();
    }
}
