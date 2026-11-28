# OmniAsset — Universal Multi-Tenant IT Asset Management & Endpoint Monitoring Platform
## Master Project Plan & Execution Checklist

---

### Product Overview
**OmniAsset** is a high-security, commercially reusable, SaaS-ready IT Asset Management (ITAM) and Endpoint Monitoring product built with ASP.NET Core (.NET 10), Angular 20, SQL Server, and a lightweight Windows Service Agent (`ITAssetAgent`).

The platform guarantees strict **multi-tenant isolation**, dynamic tenant provisioning without code changes or recompilations, hardware/OS asset inventory collection, heartbeats, location auditing, role-based access control (RBAC), live device monitoring via SignalR, and dynamic company lifecycle management.

---

### Implementation Milestones & Status Checklist

| Milestone | Scope | Status | Verification Target |
|:---|:---|:---:|:---|
| **Milestone 1** | Workspace inspection, Solution architecture, Documentation, .NET 10 solution setup | **COMPLETED** | Solution builds cleanly (0 warnings, 0 errors), documentation in place |
| **Milestone 2** | Multi-tenant domain model, EF Core DbContext, Global Query Filters, SQL Server / LocalDB persistence, Tenant Provisioning API & seeder | **COMPLETED** | Database schema created, Tenant CRUD + TenantKey unique constraints passing |
| **Milestone 3** | Authentication & Authorization: JWT access + refresh tokens, Platform Roles vs Tenant Roles, Tenant Membership validation, TenantContext resolution | **COMPLETED** | User login, role assignment, platform operator vs tenant admin separation |
| **Milestone 4** | Employee & IT Asset Management: CRUD, CSV import/export, asset assignment lifecycle, transfer history, configurable Asset ID validation | **COMPLETED** | Asset assignment to employee with historical trail, search/filter |
| **Milestone 5** | Tenant-Aware Angular 20 Frontend: Angular Material, auth interceptors, tenant branding, navigation guards, responsive dashboard | **COMPLETED** | UI compiles and renders dashboard, tenant settings, assets, employees, company console |
| **Milestone 6** | Device Enrollment & Inventory: Short-lived token invitations, agent credential issuance, hardware/OS inventory schema, heartbeats | **COMPLETED** | Device token exchange returns device secret, inventory parsed and saved |
| **Milestone 7** | Universal Windows Service Agent (`ITAssetAgent`): Worker Service, WMI/OS collector, DPAPI secret storage, HTTPS heartbeat loop with backoff | **COMPLETED** | Agent builds, collects real system specs, submits heartbeat, status CLI working |
| **Milestone 8** | Geolocation & Leaflet Maps: Windows Location API + IP fallback, accuracy tracking, privacy auditing, historical tracking, map UI | **COMPLETED** | Leaflet rendering points, location timeline, privacy controls |
| **Milestone 9** | Live SignalR Monitoring, Reports, Platform & Tenant Audit Logs, License/Subscription tier management | **COMPLETED** | Real-time device status update on dashboard, audit trail recorded |
| **Milestone 10** | Tenant Isolation Automated Test Suite, xUnit tests, Security hardening, Company flexibility suite | **COMPLETED** | **21/21 .NET xUnit tests passing (100%)**, Angular tests passing |

---

### Automated Test Verification Summary

| Test Category | Test File | Test Method | Result |
|:---|:---|:---|:---:|
| **Multi-Company Flexibility** | `CompanyManagementAndFlexibilityTests.cs` | `Dynamic_CompanyCreation_Preserves_Exact_LegalName_And_Enforces_UniqueTenantKey` | **PASSED** |
| **Multi-Company Flexibility** | `CompanyManagementAndFlexibilityTests.cs` | `CompanyDetails_And_Modules_CanBeEdited_Dynamically` | **PASSED** |
| **Multi-Company Flexibility** | `CompanyManagementAndFlexibilityTests.cs` | `Company_Deactivation_Blocks_TenantUser_Authentication_Immediately` | **PASSED** |
| **Multi-Company Flexibility** | `CompanyManagementAndFlexibilityTests.cs` | `PlatformAdmin_CanAssign_TenantAdministrators_To_Specific_Companies` | **PASSED** |
| **Multi-Company Flexibility** | `CompanyManagementAndFlexibilityTests.cs` | `Company_Search_Filter_And_Pagination_Works_Accurately` | **PASSED** |
| **Multi-Company Flexibility** | `CompanyManagementAndFlexibilityTests.cs` | `DevCompanySeeder_Deduplicates_And_Explicitly_Excludes_XYZ_Technologies` | **PASSED** |
| **Tenant Isolation** | `TenantIsolationTests.cs` | `TenantA_Cannot_Read_TenantB_Assets` | **PASSED** |
| **Tenant Isolation** | `TenantIsolationTests.cs` | `CrossTenant_EmployeeAssignment_IsStrictlyPrevented` | **PASSED** |
| **Tenant Isolation** | `TenantIsolationTests.cs` | `TenantA_Cannot_Access_Or_Revoke_TenantB_Devices` | **PASSED** |
| **Tenant Isolation** | `TenantIsolationTests.cs` | `TenantA_Cannot_Access_TenantB_Locations_Or_AuditLogs` | **PASSED** |
| **Tenant Isolation** | `TenantIsolationTests.cs` | `Employee_CsvExport_Never_Leaks_Other_Tenants` | **PASSED** |
| **Tenant Lifecycle** | `TenantLifecycleAndProvisioningTests.cs` | `Dynamic_TenantProvisioning_Initializes_Tenant_And_Admin_Without_Code_Change` | **PASSED** |
| **Tenant Lifecycle** | `TenantLifecycleAndProvisioningTests.cs` | `Duplicate_TenantKey_IsRejected_WithConflictException` | **PASSED** |
| **Tenant Lifecycle** | `TenantLifecycleAndProvisioningTests.cs` | `Suspended_Tenant_Users_Are_Denied_Authentication` | **PASSED** |
| **Agent Telemetry** | `AgentEnrollmentAndTelemetryTests.cs` | `Complete_Device_Enrollment_And_Heartbeat_Lifecycle` | **PASSED** |
| **Asset & Employee** | `AssetAndEmployeeLifecycleTests.cs` | `Exact_AssetId_Preserved_And_Hostname_Normalized_Separately` | **PASSED** |
| **Asset & Employee** | `AssetAndEmployeeLifecycleTests.cs` | `Asset_Assignment_And_Return_Records_Audit_History` | **PASSED** |
| **Asset & Employee** | `AssetAndEmployeeLifecycleTests.cs` | `Duplicate_EmployeeCode_In_Same_Tenant_Is_Rejected` | **PASSED** |
| **Tenant Settings** | `TenantSettingsAndSecurityTests.cs` | `TenantSettings_CanBeRetrieved_AndUpdated_ByTenantAdmin` | **PASSED** |
| **Tenant Settings** | `TenantSettingsAndSecurityTests.cs` | `Invalid_TenantKey_Or_Password_Rejects_Login` | **PASSED** |
| **End-to-End API** | `ApiIntegrationTests.cs` | `EndToEnd_Api_Workflow_PlatformBootstrap_TenantProvision_DeviceEnroll_Heartbeat` | **PASSED** |
| **Angular Karma** | `app.spec.ts` | `should create the app` | **PASSED** |

---

### Company Directory Seeding & Exclusion Policy
- **Zero Hardcoding**: Company names are never hardcoded in backend business logic, enums, dropdown constants, database migrations, or Windows agent binaries.
- **Dynamic Creation**: Companies can be dynamically onboarded through the Web UI and persisted via API into SQL Server.
- **Candidate Seeder (Development Only)**:
  - Supports 26+ candidate company names from initial directory.
  - Automatically deduplicates and derives unique `TenantKey` and Asset Tag prefixes.
  - **Explicit Exclusion Rule**: `XYZ technologies ltd` is explicitly excluded and filtered out from candidate onboarding.

---

### Tenant Isolation Architecture Guarantee
1. **Shared Database, Shared Schema with TenantId Scoping**:
   - Every tenant-owned table features `TenantId (Guid, NOT NULL, Indexed)`.
   - EF Core dynamic query filter parameterized per request via `AppDbContext`:
     `e.TenantId == CurrentTenantId || IsPlatformAdmin`
   - Application service layer explicitly verifies tenant ownership of cross-references (e.g. employee-to-asset assignment) and throws `TenantIsolationException` if a cross-tenant ID is supplied.
2. **Dedicated Database Capability**:
   - Configuration permits routing a tenant to a dedicated connection string without code modification.
3. **Multi-Tenant Context Pipeline**:
   - Derived strictly from cryptographically signed JWT Claims (`tenant_id`), never blindly trusted from client request bodies or unauthenticated headers.
   - Device agents authenticate with unique cryptographic `X-Device-Id` and `X-Device-Secret` permanently bound to their specific tenant.

---

### Security & Privacy Rules
- Passwords hashed using ASP.NET Core PBKDF2 (SHA-256 with cryptographically secure random salt).
- Device credentials encrypted on endpoints using Windows DPAPI (`ProtectedData.Protect` with `DataProtectionScope.LocalMachine` / `CurrentUser`).
- Zero surveillance spyware: strictly limited to authorized enterprise IT hardware/OS inventory, network configuration, and device location (disclosed with audit trail).
- Timestamps stored in standard UTC.
