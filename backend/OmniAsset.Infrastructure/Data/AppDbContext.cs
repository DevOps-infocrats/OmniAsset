using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
using OmniAsset.Application.Common;
using OmniAsset.Domain.Common;
using OmniAsset.Domain.Entities;
using OmniAsset.Domain.Enums;

namespace OmniAsset.Infrastructure.Data;

public class AppDbContext : DbContext, IAppDbContext
{
    private readonly ITenantContext _tenantContext;

    public AppDbContext(DbContextOptions<AppDbContext> options, ITenantContext tenantContext)
        : base(options)
    {
        _tenantContext = tenantContext;
    }

    // Platform-level sets
    public DbSet<Tenant> Tenants => Set<Tenant>();
    public DbSet<TenantSettings> TenantSettings => Set<TenantSettings>();
    public DbSet<FeatureSettings> FeatureSettings => Set<FeatureSettings>();
    public DbSet<PlatformUser> PlatformUsers => Set<PlatformUser>();
    public DbSet<PlatformAuditLog> PlatformAuditLogs => Set<PlatformAuditLog>();
    public DbSet<LicensePlan> LicensePlans => Set<LicensePlan>();
    public DbSet<TenantSubscription> TenantSubscriptions => Set<TenantSubscription>();

    // Users and Memberships
    public DbSet<User> Users => Set<User>();
    public DbSet<TenantUserMembership> TenantUserMemberships => Set<TenantUserMembership>();
    public DbSet<RefreshToken> RefreshTokens => Set<RefreshToken>();

    // Organization entities
    public DbSet<Department> Departments => Set<Department>();
    public DbSet<Project> Projects => Set<Project>();
    public DbSet<Employee> Employees => Set<Employee>();
    public DbSet<ChangeApprovalRequest> ChangeApprovalRequests => Set<ChangeApprovalRequest>();

    // Asset entities
    public DbSet<Asset> Assets => Set<Asset>();
    public DbSet<AssetAssignmentHistory> AssetAssignmentHistories => Set<AssetAssignmentHistory>();

    // Endpoint monitoring & telemetry
    public DbSet<Device> Devices => Set<Device>();
    public DbSet<DeviceEnrollment> DeviceEnrollments => Set<DeviceEnrollment>();
    public DbSet<DeviceCredential> DeviceCredentials => Set<DeviceCredential>();
    public DbSet<DeviceHeartbeat> DeviceHeartbeats => Set<DeviceHeartbeat>();
    public DbSet<DeviceLocation> DeviceLocations => Set<DeviceLocation>();
    public DbSet<AuditLog> AuditLogs => Set<AuditLog>();

    // Wallpaper & Screen Lock Policy entities
    public DbSet<WallpaperTemplate> WallpaperTemplates => Set<WallpaperTemplate>();
    public DbSet<ScreenLockTemplate> ScreenLockTemplates => Set<ScreenLockTemplate>();
    public DbSet<DeviceConfigurationRule> DeviceConfigurationRules => Set<DeviceConfigurationRule>();
    public DbSet<DevicePolicyStatus> DevicePolicyStatuses => Set<DevicePolicyStatus>();

    // Inactivity Lock & Offline Unlock Key entities
    public DbSet<InactivityLockPolicy> InactivityLockPolicies => Set<InactivityLockPolicy>();
    public DbSet<DeviceInactivityLockState> DeviceInactivityLockStates => Set<DeviceInactivityLockState>();
    public DbSet<DeviceUnlockKeyLog> DeviceUnlockKeyLogs => Set<DeviceUnlockKeyLog>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        // 1. Unique and composite constraints
        modelBuilder.Entity<Tenant>(b =>
        {
            b.HasKey(t => t.Id);
            b.HasIndex(t => t.TenantKey).IsUnique();
            b.Property(t => t.TenantKey).HasMaxLength(64).IsRequired();
            b.Property(t => t.Name).HasMaxLength(128).IsRequired();
            b.Property(t => t.DisplayName).HasMaxLength(128).IsRequired();

            b.HasOne(t => t.Settings)
                .WithOne(s => s.Tenant)
                .HasForeignKey<TenantSettings>(s => s.TenantId)
                .OnDelete(DeleteBehavior.Cascade);

            b.HasOne(t => t.Features)
                .WithOne(f => f.Tenant)
                .HasForeignKey<FeatureSettings>(f => f.TenantId)
                .OnDelete(DeleteBehavior.Cascade);

            b.HasOne(t => t.Subscription)
                .WithOne(s => s.Tenant)
                .HasForeignKey<TenantSubscription>(s => s.TenantId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<PlatformUser>(b =>
        {
            b.HasKey(p => p.Id);
            b.HasIndex(p => p.Email).IsUnique();
            b.Property(p => p.Email).HasMaxLength(256).IsRequired();
        });

        modelBuilder.Entity<ChangeApprovalRequest>(b =>
        {
            b.HasKey(request => request.Id);
            b.HasIndex(request => new { request.TenantId, request.Status, request.CreatedAtUtc });
            b.HasIndex(request => new { request.TenantId, request.EntityType, request.EntityId, request.Status });
            b.Property(request => request.EntityType).HasMaxLength(32).IsRequired();
            b.Property(request => request.EntityDisplayName).HasMaxLength(256).IsRequired();
            b.Property(request => request.Action).HasMaxLength(32).IsRequired();
            b.Property(request => request.Status).HasMaxLength(32).IsRequired();
            b.Property(request => request.RequestedByEmail).HasMaxLength(256).IsRequired();
            b.Property(request => request.ReviewedByEmail).HasMaxLength(256);
            b.Property(request => request.ReviewComment).HasMaxLength(2000);
            b.HasOne(request => request.Tenant)
                .WithMany()
                .HasForeignKey(request => request.TenantId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<User>(b =>
        {
            b.HasKey(u => u.Id);
            b.HasIndex(u => u.Email).IsUnique();
            b.Property(u => u.Email).HasMaxLength(256).IsRequired();
        });

        modelBuilder.Entity<TenantUserMembership>(b =>
        {
            b.HasKey(m => m.Id);
            b.HasIndex(m => new { m.TenantId, m.UserId }).IsUnique();
        });

        modelBuilder.Entity<Employee>(b =>
        {
            b.HasKey(e => e.Id);
            b.HasIndex(e => new { e.TenantId, e.EmployeeCode }).IsUnique();
            b.HasIndex(e => new { e.TenantId, e.OfficialEmail }).IsUnique();
            b.Property(e => e.EmployeeCode).HasMaxLength(64).IsRequired();
            b.Property(e => e.OfficialEmail).HasMaxLength(256).IsRequired();
            b.Property(e => e.Prefix).HasMaxLength(32);
            b.Property(e => e.FirstName).HasMaxLength(128);
            b.Property(e => e.MiddleName).HasMaxLength(128);
            b.Property(e => e.LastName).HasMaxLength(128);
            b.Property(e => e.BiometricId).HasMaxLength(128);
            b.Property(e => e.Gender).HasMaxLength(64);
            b.Property(e => e.BloodGroup).HasMaxLength(32);
            b.Property(e => e.Nationality).HasMaxLength(128);
            b.Property(e => e.EmploymentType).HasMaxLength(128);
            b.Property(e => e.EmploymentStatusText).HasMaxLength(128);
            b.Property(e => e.Company).HasMaxLength(256);
            b.Property(e => e.BusinessUnit).HasMaxLength(256);
            b.Property(e => e.DepartmentName).HasMaxLength(256);
            b.Property(e => e.SubDepartment).HasMaxLength(256);
            b.Property(e => e.Region).HasMaxLength(256);
            b.Property(e => e.Branch).HasMaxLength(256);
            b.Property(e => e.SubBranch).HasMaxLength(256);
            b.Property(e => e.JobRole).HasMaxLength(256);
            b.Property(e => e.Level).HasMaxLength(128);
            b.Property(e => e.SkillType).HasMaxLength(128);
            b.Property(e => e.ReportingManagerName).HasMaxLength(256);
            b.Property(e => e.FunctionalManagerName).HasMaxLength(256);
            b.Property(e => e.EmployeeOtherStatusId).HasMaxLength(128);
            b.Property(e => e.ISDCode).HasMaxLength(16);
            b.Property(e => e.EmployeeSeparationReason).HasMaxLength(512);
            b.Property(e => e.OrganizationSeparationReason).HasMaxLength(512);
            b.Property(e => e.SettlementSeparationReason).HasMaxLength(512);
            b.Property(e => e.UniquePositionCode).HasMaxLength(128);
            b.Property(e => e.OriginalUniquePositionCode).HasMaxLength(128);
            b.Property(e => e.BlacklistReason).HasMaxLength(512);
            b.Property(e => e.OtherStatusRemarks).HasMaxLength(4000);
            b.Property(e => e.BlacklistComments).HasMaxLength(4000);

            b.HasOne(e => e.Department)
                .WithMany(d => d.Employees)
                .HasForeignKey(e => e.DepartmentId)
                .OnDelete(DeleteBehavior.SetNull);

            b.HasOne(e => e.Project)
                .WithMany(p => p.Employees)
                .HasForeignKey(e => e.ProjectId)
                .OnDelete(DeleteBehavior.SetNull);
        });

        modelBuilder.Entity<Asset>(b =>
        {
            b.HasKey(a => a.Id);
            b.HasIndex(a => new { a.TenantId, a.AssetId }).IsUnique();
            b.Property(a => a.AssetId).HasMaxLength(64).IsRequired();
            b.Property(a => a.NormalizedHostname).HasMaxLength(64).IsRequired();
            b.Property(a => a.AssetType).HasMaxLength(100).IsRequired();
            b.Property(a => a.Manufacturer).HasMaxLength(200);
            b.Property(a => a.Model).HasMaxLength(200);
            b.Property(a => a.SerialNumber).HasMaxLength(200);
            b.Property(a => a.AssetSubType).HasMaxLength(200);
            b.Property(a => a.Location).HasMaxLength(300);
            b.Property(a => a.RackPosition).HasMaxLength(100);
            b.Property(a => a.MACAddress).HasMaxLength(50);
            b.Property(a => a.IPAddress).HasMaxLength(45);
            b.Property(a => a.FirmwareVersion).HasMaxLength(100);
            b.Property(a => a.SoftwareVersion).HasMaxLength(100);
            b.Property(a => a.Capacity).HasMaxLength(100);
            b.Property(a => a.PowerRating).HasMaxLength(100);
            b.Property(a => a.PartNumber).HasMaxLength(200);
            b.Property(a => a.Vendor).HasMaxLength(200);
            b.Property(a => a.PurchaseOrderNumber).HasMaxLength(100);
            b.Property(a => a.Currency).HasMaxLength(10);
            b.Property(a => a.PurchaseCost).HasPrecision(18, 2);

            b.HasOne(a => a.Employee)
                .WithMany(e => e.AssignedAssets)
                .HasForeignKey(a => a.EmployeeId)
                .OnDelete(DeleteBehavior.SetNull);

            b.HasOne(a => a.Device)
                .WithOne(d => d.Asset)
                .HasForeignKey<Asset>(a => a.DeviceId)
                .OnDelete(DeleteBehavior.SetNull);
        });

        modelBuilder.Entity<AssetAssignmentHistory>(b =>
        {
            var isNpgsql = Database.ProviderName?.Contains("Npgsql", StringComparison.OrdinalIgnoreCase) == true;
            var assignFilter = isNpgsql ? "\"AssignmentConfirmationTokenHash\" IS NOT NULL" : "[AssignmentConfirmationTokenHash] IS NOT NULL";
            var returnFilter = isNpgsql ? "\"ReturnTokenHash\" IS NOT NULL" : "[ReturnTokenHash] IS NOT NULL";

            b.HasKey(h => h.Id);
            b.HasIndex(h => h.AssignmentConfirmationTokenHash)
                .IsUnique()
                .HasFilter(assignFilter);
            b.HasIndex(h => h.ReturnTokenHash)
                .IsUnique()
                .HasFilter(returnFilter);
            b.Property(h => h.AssignmentConfirmationTokenHash).HasMaxLength(64);
            b.Property(h => h.ReturnTokenHash).HasMaxLength(64);
            b.Property(h => h.ReturnRemarks).HasMaxLength(2000);
        });

        modelBuilder.Entity<Device>(b =>
        {
            b.HasKey(d => d.Id);
            b.HasIndex(d => new { d.TenantId, d.Hostname });
            b.HasIndex(d => new { d.TenantId, d.SystemSerialNumber });
            b.Property(d => d.AssignedEmployeeName).HasMaxLength(200);
            b.Property(d => d.AssignedEmployeeEmail).HasMaxLength(500);
            b.Property(d => d.AssignedEmployeeId).HasMaxLength(100);
            b.Property(d => d.Department).HasMaxLength(150);
            b.Property(d => d.OfficeLocation).HasMaxLength(200);
            b.Property(d => d.AssetTag).HasMaxLength(100);
            b.Property(d => d.InstallNotes).HasMaxLength(1000);

            b.HasOne(d => d.Credential)
                .WithOne(c => c.Device)
                .HasForeignKey<DeviceCredential>(c => c.DeviceId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<DeviceEnrollment>(b =>
        {
            b.HasKey(e => e.Id);
            b.HasIndex(e => e.EnrollmentToken).IsUnique();
        });

        modelBuilder.Entity<DeviceHeartbeat>(b =>
        {
            b.HasKey(h => h.Id);
            b.HasIndex(h => new { h.TenantId, h.DeviceId, h.TimestampUtc });
        });

        modelBuilder.Entity<DeviceLocation>(b =>
        {
            b.HasKey(l => l.Id);
            b.HasIndex(l => new { l.TenantId, l.DeviceId, l.TimestampUtc });
        });

        modelBuilder.Entity<AuditLog>(b =>
        {
            b.HasKey(a => a.Id);
            b.HasIndex(a => new { a.TenantId, a.CreatedAtUtc });
        });

        modelBuilder.Entity<TenantSettings>(b =>
        {
            b.HasIndex(s => s.OrgEnrollmentKeyHash);
            b.Property(s => s.OrgEnrollmentKeyHash).HasMaxLength(64);
            b.Property(s => s.OrgEnrollmentKeyPrefix).HasMaxLength(16);
        });

        modelBuilder.Entity<WallpaperTemplate>(b =>
        {
            b.HasKey(w => w.Id);
            b.HasIndex(w => new { w.TenantId, w.IsDeleted });
            b.Property(w => w.Name).HasMaxLength(150).IsRequired();
            b.Property(w => w.Description).HasMaxLength(500);
            b.Property(w => w.DesktopFileName).HasMaxLength(256).IsRequired();
            b.Property(w => w.DesktopStoragePath).HasMaxLength(512).IsRequired();
            b.Property(w => w.DesktopContentType).HasMaxLength(64).IsRequired();
            b.Property(w => w.DesktopSha256Hash).HasMaxLength(64).IsRequired();
            b.Property(w => w.LockScreenFileName).HasMaxLength(256);
            b.Property(w => w.LockScreenStoragePath).HasMaxLength(512);
            b.Property(w => w.LockScreenContentType).HasMaxLength(64);
            b.Property(w => w.LockScreenSha256Hash).HasMaxLength(64);
        });

        modelBuilder.Entity<ScreenLockTemplate>(b =>
        {
            b.HasKey(s => s.Id);
            b.HasIndex(s => new { s.TenantId, s.IsDeleted });
            b.Property(s => s.Name).HasMaxLength(150).IsRequired();
            b.Property(s => s.Description).HasMaxLength(500);
        });

        modelBuilder.Entity<DeviceConfigurationRule>(b =>
        {
            b.HasKey(r => r.Id);
            b.HasIndex(r => new { r.TenantId, r.RuleType, r.TargetType, r.IsActive });
            b.HasIndex(r => new { r.TenantId, r.TargetDepartmentId });

            b.HasOne(r => r.TargetDevice)
                .WithMany()
                .HasForeignKey(r => r.TargetDeviceId)
                .OnDelete(DeleteBehavior.Cascade);

            b.HasOne(r => r.TargetDepartment)
                .WithMany()
                .HasForeignKey(r => r.TargetDepartmentId)
                .OnDelete(DeleteBehavior.Cascade);

            b.HasOne(r => r.WallpaperTemplate)
                .WithMany()
                .HasForeignKey(r => r.WallpaperTemplateId)
                .OnDelete(DeleteBehavior.Restrict);

            b.HasOne(r => r.ScreenLockTemplate)
                .WithMany()
                .HasForeignKey(r => r.ScreenLockTemplateId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<DevicePolicyStatus>(b =>
        {
            b.HasKey(p => p.Id);
            b.HasIndex(p => new { p.TenantId, p.DeviceId }).IsUnique();
            b.Property(p => p.WallpaperVersionHash).HasMaxLength(64);
            b.Property(p => p.ScreenLockVersionHash).HasMaxLength(64);
            b.Property(p => p.DetectedOsEdition).HasMaxLength(128);
            b.Property(p => p.DesktopErrorMessage).HasMaxLength(1000);
            b.Property(p => p.LockScreenErrorMessage).HasMaxLength(1000);
            b.Property(p => p.ScreenLockErrorMessage).HasMaxLength(1000);
            b.Property(p => p.ConflictDetails).HasMaxLength(1000);

            b.HasOne(p => p.Device)
                .WithMany()
                .HasForeignKey(p => p.DeviceId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<InactivityLockPolicy>(b =>
        {
            b.HasKey(p => p.Id);
            b.HasIndex(p => new { p.TenantId, p.DeviceId });
            b.Property(p => p.UpdatedByEmail).HasMaxLength(256);
            b.HasOne(p => p.Device)
                .WithMany()
                .HasForeignKey(p => p.DeviceId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<DeviceInactivityLockState>(b =>
        {
            b.HasKey(s => s.Id);
            b.HasIndex(s => new { s.TenantId, s.DeviceId }).IsUnique();
            b.Property(s => s.UnlockSecretProtected).IsRequired();
            b.Property(s => s.LastUnlockReason).HasMaxLength(500);
            b.HasOne(s => s.Device)
                .WithMany()
                .HasForeignKey(s => s.DeviceId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<DeviceUnlockKeyLog>(b =>
        {
            b.HasKey(l => l.Id);
            b.HasIndex(l => new { l.TenantId, l.DeviceId, l.GeneratedAtUtc });
            b.Property(l => l.GeneratedByEmail).HasMaxLength(256).IsRequired();
            b.Property(l => l.UnlockNotes).HasMaxLength(500);
            b.HasOne(l => l.Device)
                .WithMany()
                .HasForeignKey(l => l.DeviceId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        // 2. Apply EF Core Global Query Filter for all entities implementing ITenantScoped
        var filterMethod = typeof(AppDbContext).GetMethod(nameof(ConfigureTenantFilter), System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
        foreach (var entityType in modelBuilder.Model.GetEntityTypes())
        {
            if (typeof(ITenantScoped).IsAssignableFrom(entityType.ClrType))
            {
                var genericMethod = filterMethod!.MakeGenericMethod(entityType.ClrType);
                genericMethod.Invoke(this, new object[] { modelBuilder });
            }
        }
    }

    public Guid? CurrentTenantId => _tenantContext.CurrentTenantId;
    public bool IsPlatformAdmin => _tenantContext.IsPlatformAdmin;

    private void ConfigureTenantFilter<TEntity>(ModelBuilder modelBuilder) where TEntity : class, ITenantScoped
    {
        if (typeof(Asset).IsAssignableFrom(typeof(TEntity))
            || typeof(Employee).IsAssignableFrom(typeof(TEntity))
            || typeof(WallpaperTemplate).IsAssignableFrom(typeof(TEntity))
            || typeof(ScreenLockTemplate).IsAssignableFrom(typeof(TEntity)))
        {
            modelBuilder.Entity<TEntity>().HasQueryFilter(e =>
                !EF.Property<bool>(e, "IsDeleted")
                && (IsPlatformAdmin || (CurrentTenantId != null && e.TenantId == CurrentTenantId)));
            return;
        }

        modelBuilder.Entity<TEntity>().HasQueryFilter(e =>
            IsPlatformAdmin || (CurrentTenantId != null && e.TenantId == CurrentTenantId));
    }

    public override Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
    {
        var entries = ChangeTracker.Entries<BaseEntity>();
        var currentTenantId = _tenantContext.CurrentTenantId;

        foreach (var entry in entries)
        {
            if (entry.State == EntityState.Added)
            {
                if (entry.Entity.CreatedAtUtc == default)
                    entry.Entity.CreatedAtUtc = DateTime.UtcNow;

                // Auto-stamp TenantId if entity is ITenantScoped and TenantId was not explicitly set
                if (entry.Entity is ITenantScoped tenantScoped && tenantScoped.TenantId == Guid.Empty && currentTenantId.HasValue)
                {
                    tenantScoped.TenantId = currentTenantId.Value;
                }
            }
            else if (entry.State == EntityState.Modified)
            {
                entry.Entity.UpdatedAtUtc = DateTime.UtcNow;
            }
        }

        return base.SaveChangesAsync(cancellationToken);
    }
}
