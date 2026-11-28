# Security, Authorization, and Privacy Architecture

## 1. Threat Model & Mitigation Matrix

| Threat Category | Potential Attack Vector | OmniAsset Countermeasure |
|:---|:---|:---|
| **Cross-Tenant Data Leakage** | Tenant A attempts to fetch Tenant B assets via forged IDs | EF Core Global Query Filter + Service-level validation + Composite FK constraints. |
| **Spoofed Telemetry / Agent Forgery** | Attacker impersonates an ITAssetAgent | Cryptographically strong `DeviceSecret` issued upon single-use token enrollment; validated on every heartbeat; DPAPI local storage. |
| **Elevation of Privilege** | Tenant Admin attempts to create Platform Admin account | Strict role hierarchy; Platform Admin claims validated via separate claim type `PlatformRole`; Tenant role APIs scoped to tenant. |
| **Tampered Tenant Header** | Attacker injects `X-Tenant-Key: victim` in HTTP headers | Tenant header is only used for unauthenticated routing discovery; authenticated operations derive tenant context strictly from cryptographically signed JWT claims. |
| **Credential Hijacking** | Device credentials stolen from disk | Stored using Windows Data Protection API (DPAPI) with `DataProtectionScope.LocalMachine` or `CurrentUser`, restricted filesystem ACLs. |
| **Brute Force / Credential Stuffing** | Login dictionary attacks | IP and account-based rate limiting via ASP.NET Core RateLimiter. |
| **Employee Surveillance Abuse** | Excessive or secret tracking of workforce | Clear employee disclosure, Windows Location consent logging, configurable location polling intervals, audited location history queries. |

---

## 2. Authentication & Credential Architecture

### 2.1 JWT Access & Refresh Token Flow
- Access Tokens: Short-lived (15 minutes), containing:
  - `sub`: User ID
  - `email`: User official email
  - `tenant_id`: Current active Tenant ID
  - `roles`: Assigned roles within current tenant
  - `is_platform_admin`: Boolean flag for platform operators
- Refresh Tokens: Long-lived (7 days), stored hashed in database, rotated upon each exchange. Revocable per user, per device, or globally.

### 2.2 Device Credential Flow
- Endpoint enrollment produces:
  - `DeviceId`: System Guid
  - `DeviceSecret`: 64-character high-entropy cryptographic token
- Agent passes:
  - `X-Device-Id`: Device Guid
  - `X-Device-Secret`: Secret token
- Server validates:
  - Device exists
  - Device status is not `Revoked` or `Suspended`
  - Associated Tenant is in `Active` status
  - Hashes match stored PBKDF2 hash of secret

---

## 3. Role-Based Access Control (RBAC)

### 3.1 Platform Roles
- **Platform Owner**: Full access to platform settings, tenant provisioning, system billing.
- **Platform Administrator**: Tenant provisioning, tenant suspension, global audit logs.
- **Support Operator**: Audited access for tenant troubleshooting with explicit time limits.

### 3.2 Tenant Roles
- **Tenant Administrator**: Full configuration of tenant users, roles, settings, asset rules, enrollment invitations.
- **IT Manager**: Asset lifecycle, employee management, device enrollment, inventory reports.
- **IT Support**: Device health monitoring, asset assignment/return, troubleshooting.
- **HR**: Employee directory management, employee status tracking.
- **Auditor**: Read-only access to assets, assignment history, and compliance audit logs.
- **Viewer**: Read-only access to non-sensitive asset metrics.

---

## 4. Privacy & Location Governance
- Geolocation coordinates are captured exclusively for enterprise inventory asset tracking.
- System maintains an audit log whenever an administrative user views device location history (`Action: ViewDeviceLocation`).
- Location history retention is configurable per tenant (e.g., 30 days, 90 days, or instant purge).
