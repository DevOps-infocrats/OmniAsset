# Multi-Tenancy Architecture & Isolation Model

## 1. Multi-Tenant Philosophy
In OmniAsset, multi-tenancy is a first-class architectural concern, not an afterthought. The platform enforces multi-tenant isolation across all tiers: data storage, application logic, caching, real-time communication, and auditing.

### 1.1 Tenant vs Platform Operator Separation
- **Platform Operators**: System administrators who provision tenants, monitor platform health, manage global subscription tiers, and audit platform events. Platform roles **cannot** arbitrarily browse private tenant operational records (such as employee details, device locations, or internal assets) without explicit, time-bounded, audited support consent.
- **Tenants**: Independent customer accounts (e.g. Acme Corp, Globex, etc.). A tenant is isolated from all other tenants.
- **Tenant Users**: Users belonging to a specific tenant with tenant-specific roles (Tenant Admin, IT Manager, IT Support, HR, Auditor, Viewer).

---

## 2. Multi-Tenancy Data Model

### 2.1 The `Tenant` Entity
```csharp
public class Tenant : BaseAuditableEntity
{
    public Guid Id { get; set; }
    public string TenantKey { get; set; } = string.Empty; // Immutable or validated slug
    public string Name { get; set; } = string.Empty;
    public string DisplayName { get; set; } = string.Empty;
    public TenantStatus Status { get; set; } // Pending, Active, Suspended, Deactivated
    public string? LogoUrl { get; set; }
    public string? PrimaryDomain { get; set; }
    public string TimeZone { get; set; } = "UTC";
    public string Locale { get; set; } = "en-US";
    public string? DedicatedConnectionString { get; set; } // Null for shared DB
    public TenantSettings Settings { get; set; } = new();
}
```

### 2.2 The `ITenantScoped` Interface
Every tenant-owned entity in the system implements:
```csharp
public interface ITenantScoped
{
    Guid TenantId { get; set; }
}
```

Entities implementing `ITenantScoped`:
- `User` & `TenantUserMembership`
- `Employee`
- `Asset`
- `AssetAssignmentHistory`
- `Device`
- `DeviceEnrollment`
- `DeviceCredential`
- `DeviceHeartbeat`
- `DeviceLocation`
- `Project`
- `Department`
- `AuditLog`
- `TenantSetting`

---

## 3. Enforcement Strategy

### 3.1 Tier 1: EF Core Global Query Filters
In `AppDbContext.OnModelCreating()`:
```csharp
foreach (var entityType in modelBuilder.Model.GetEntityTypes())
{
    if (typeof(ITenantScoped).IsAssignableFrom(entityType.ClrType))
    {
        var method = SetGlobalQueryFilterMethod.MakeGenericMethod(entityType.ClrType);
        method.Invoke(this, new object[] { modelBuilder });
    }
}
```
Query filter expression:
```csharp
e => _tenantContext.IsPlatformAdmin || e.TenantId == _tenantContext.CurrentTenantId
```
This guarantees that standard queries (`_dbContext.Assets.ToList()`) automatically append `WHERE TenantId = @tenantId` at the SQL level.

### 3.2 Tier 2: Application Service Layer Validation
Global query filters protect queries, but cannot completely prevent accidental foreign-key tampering (e.g., creating an asset in Tenant A with an `EmployeeId` belonging to Tenant B).
Therefore, all service commands perform cross-entity tenant verification:
```csharp
var employee = await _employeeRepo.GetByIdAsync(dto.EmployeeId);
if (employee.TenantId != _tenantContext.CurrentTenantId)
{
    throw new SecurityException("Cross-tenant assignment is strictly forbidden.");
}
```

### 3.3 Tier 3: Database Composite Foreign Keys
Where appropriate, composite unique keys and foreign keys `(TenantId, Id)` ensure that relational integrity cannot be violated across tenant boundaries.

### 3.4 Tier 4: SignalR Group Isolation
Live telemetry transmitted over WebSockets routes through `DeviceHub`:
```csharp
public override async Task OnConnectedAsync()
{
    var tenantId = Context.User?.GetTenantId();
    if (tenantId != null)
    {
        await Groups.AddToGroupAsync(Context.ConnectionId, $"Tenant_{tenantId}");
    }
}
```
Cross-tenant broadcasting is impossible as broadcasts target `Clients.Group($"Tenant_{tenantId}")`.

---

## 4. Tenant Provisioning Workflow
1. Platform Operator calls `POST /api/v1/platform/tenants`.
2. Validates uniqueness of `TenantKey` across the platform.
3. Inserts `Tenant` record with `TenantStatus.Active`.
4. Initializes default `TenantSettings` (Asset tag prefix, heartbeat intervals, privacy options).
5. Creates initial `TenantAdmin` user invitation with single-use activation token.
6. Records immutable entry in `PlatformAuditLogs`.
