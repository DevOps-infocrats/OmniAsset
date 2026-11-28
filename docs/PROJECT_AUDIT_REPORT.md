# Enterprise Asset Management System (OmniAsset) — Comprehensive Project Audit Report

**Date**: November 16, 2026  
**Auditor**: Senior Software Architect, Senior .NET Backend Developer, Senior Angular Developer, Database Architect, QA & DevOps Engineer  
**Project Root**: `c:\Users\anoop\Sigma\Automation`  

---

## 1. Executive Summary

A comprehensive architectural and code audit of the **Enterprise Asset Management System (EAMS) / OmniAsset** codebase was conducted across all solution layers:
- Windows Endpoint Agent (`agent/`)
- ASP.NET Core Backend Solution (`backend/`)
- Angular 20 Frontend SPA (`frontend/`)
- Architectural Documentation (`docs/`)
- Automated Test Suite (`tests/`)

The existing codebase is structurally sound, adheres to clean separation of concerns, and features strict multi-tenant isolation using EF Core global query filters. All 21 existing automated tests pass (100%), and both the backend and frontend compile with zero build errors.

The primary issues and gaps identified are:
1. **Login Redirect Defect**: Angular signals reactive tracking bug in `AuthService` and `App` component where `isAuthenticated` and `isAuthPage` computed signals read non-signal `localStorage` and `Router.url`, preventing automatic navigation to the dashboard upon successful authentication.
2. **Asset Management Extensions**: Existing asset schema requires enterprise fields (Categories, Brands/Vendors, Purchase Cost, Locations, Specifications, Maintenance, Disposal, Asset Requests).
3. **AssetTiger Data Migration Module**: Enterprise migration pipeline for ~13,000 assets from AssetTiger exports (batching, column mapping, validation, dry-run, progress tracking, and error retry) is currently missing.

---

## 2. Technology Stack & Framework Detection

| Component | Framework / Technology | Version | Detection Source |
|:---|:---|:---|:---|
| **Backend Runtime** | .NET SDK / C# 13 | `net10.0` (10.0.12) | `backend/OmniAsset.Api/OmniAsset.Api.csproj` |
| **Backend Web Framework** | ASP.NET Core 10 | 10.0.12 | `backend/OmniAsset.Api/OmniAsset.Api.csproj` |
| **ORM / Data Access** | Entity Framework Core 10 | 10.0.12 | `Microsoft.EntityFrameworkCore.SqlServer` |
| **Relational Database** | Microsoft SQL Server / LocalDB | SQL Server 2022 / LocalDB `MSSQLLocalDB` | `appsettings.json`, `ApiIntegrationTests.cs` |
| **Real-Time Communication** | ASP.NET Core SignalR | 10.0.12 | `Microsoft.AspNetCore.SignalR` |
| **Frontend Framework** | Angular (Standalone Components) | 20.3.0 (`@angular/core`: `^20.3.0`) | `frontend/omni-asset-web/package.json` |
| **Frontend Language** | TypeScript | 5.9.2 (`~5.9.2`) | `package.json` |
| **Frontend Mapping** | Leaflet / OpenStreetMap | 1.9.4 | `package.json`, `location-map.component.ts` |
| **Endpoint Agent** | .NET 10 Worker Service | `net10.0-windows` | `agent/OmniAsset.Agent/OmniAsset.Agent.csproj` |
| **Testing Framework** | xUnit, FluentAssertions, MVC Testing | xUnit 2.9.3, FluentAssertions 8.11.0 | `tests/OmniAsset.Tests/OmniAsset.Tests.csproj` |

---

## 3. Database Architecture & Existing Schema

The solution uses a **Shared Database, Shared Schema with Tenant Scoping** model (`AppDbContext`). Every tenant-scoped entity implements `ITenantScoped` with an indexed `TenantId (Guid, NOT NULL)`.

### Existing Database Tables & Entities:
1. **Platform Level**:
   - `Tenants`: Multi-tenant companies (`TenantKey`, `Name`, `DisplayName`, `Status`, `DedicatedConnectionString`, etc.).
   - `TenantSettings`: Configurable asset prefix, regex patterns, heartbeat/location intervals, retention days.
   - `FeatureSettings`: Toggleable feature flags per tenant (Endpoint monitoring, location tracking, CSV exports, SignalR).
   - `PlatformUsers`: Platform Super Administrators (`PlatformRole`: `PlatformOwner`, `PlatformAdmin`, `SupportOperator`).
   - `PlatformAuditLogs`: System-wide operator audit actions.
   - `LicensePlans` & `TenantSubscriptions`: Subscription tiering and asset/device quotas.
2. **Users & Authentication**:
   - `Users`: Tenant personnel user accounts.
   - `TenantUserMemberships`: Link between `User` and `Tenant` with `TenantRole` (`TenantAdmin`, `ItManager`, `ItSupport`, `Director`, `Hr`, `Auditor`, `Viewer`).
   - `RefreshTokens`: Cryptographically secure rolling refresh tokens.
3. **Organization Structure**:
   - `Departments`: Department directory scoped by `TenantId`.
   - `Projects`: Project and cost center tracking scoped by `TenantId`.
   - `Employees`: Workforce custodians (`EmployeeCode`, `FullName`, `OfficialEmail`, `Designation`, `OfficeLocation`, `PhoneNumber`, `Status`).
4. **Asset Management**:
   - `Assets`: Hardware records (`AssetId`, `NormalizedHostname`, `AssetType`, `Manufacturer`, `Model`, `SerialNumber`, `Condition`, `Status`, `PurchaseDate`, `WarrantyExpiry`, `Remarks`, `EmployeeId`, `ProjectId`, `DeviceId`).
   - `AssetAssignmentHistories`: Historical custody trail recording asset assignment and return timestamps with audit user IDs and remarks.
5. **Endpoint Monitoring & Telemetry**:
   - `Devices`: Enrolled endpoint specifications (CPU, RAM, Disk, MAC, Serial, OS Build, Agent Version, Status, Heartbeats).
   - `DeviceEnrollments`: Single-use, short-lived enrollment tokens (`EnrollmentToken`, `ExpiresAtUtc`, `Status`).
   - `DeviceCredentials`: Cryptographic device secrets stored with salt and SHA-256 hash.
   - `DeviceHeartbeats`: Periodic performance telemetry (CPU %, RAM %, Disk %, Active IP, Uptime).
   - `DeviceLocations`: Geocoordinates (Windows Location API + IP geolocation fallback, accuracy indices).
   - `AuditLogs`: Detailed tenant activity audit trail.

---

## 4. Authentication & Authorization Implementation

- **JWT Tokens**:
  - `JwtTokenService` generates HMAC-SHA256 tokens.
  - Tenant users receive claims: `sub`, `email`, `name`, `tenant_id`, `role`, `is_platform_admin = false`.
  - Platform administrators receive claims: `sub`, `email`, `name`, `role`, `platform_role`, `is_platform_admin = true`.
- **Tenant Context Pipeline**:
  - `TenantResolutionMiddleware` intercepts authenticated HTTP requests.
  - Validates `tenant_id` claim against the database, checks tenant status (`Active`), sets `ITenantContext`.
  - Rejects suspended or inactive tenants with `403 Forbidden`.
- **EF Core Global Query Filters**:
  - Automatically applied in `AppDbContext` to all `ITenantScoped` entities:
    `e.TenantId == CurrentTenantId || IsPlatformAdmin`
  - Guarantees zero cross-tenant data leakage at database query time.

---

## 5. Existing API Endpoints

- **Auth**: `POST /api/v1/auth/login`, `POST /api/v1/auth/platform-login`, `POST /api/v1/auth/refresh-token`, `GET /api/v1/auth/me`
- **Assets**: `GET /api/v1/assets`, `GET /api/v1/assets/{id}`, `POST /api/v1/assets`, `PUT /api/v1/assets/{id}`, `POST /api/v1/assets/{id}/assign`, `POST /api/v1/assets/{id}/return`, `GET /api/v1/assets/{id}/history`, `DELETE /api/v1/assets/{id}`
- **Employees**: `GET /api/v1/employees`, `GET /api/v1/employees/{id}`, `POST /api/v1/employees`, `PUT /api/v1/employees/{id}`, `DELETE /api/v1/employees/{id}`, `POST /api/v1/employees/import-csv`, `GET /api/v1/employees/export-csv`
- **Devices**: `GET /api/v1/devices`, `GET /api/v1/devices/{id}`, `POST /api/v1/devices/{id}/revoke`, `POST /api/v1/devices/{id}/reactivate`
- **Device Enrollment**: `GET /api/v1/device-enrollment/invitations`, `POST /api/v1/device-enrollment/invitation`
- **Agent Telemetry**: `GET /api/v1/agent/validate-token`, `GET /api/v1/agent/companies`, `POST /api/v1/agent/enroll`, `POST /api/v1/agent/heartbeat`
- **Dashboard & Location**: `GET /api/v1/dashboard/stats`, `GET /api/v1/dashboard/audit-logs`, `GET /api/v1/locations/latest`, `GET /api/v1/locations/devices/{deviceId}`
- **Platform Admin**: `GET /api/v1/platform/tenants`, `GET /api/v1/platform/tenants/{id}`, `POST /api/v1/platform/tenants`, `PUT /api/v1/platform/tenants/{id}`, `POST /api/v1/platform/tenants/{id}/status`, `POST /api/v1/platform/tenants/{id}/users`
- **Tenant Settings**: `GET /api/v1/tenant/settings`, `PUT /api/v1/tenant/settings`

---

## 6. Existing Angular Routes & Guards

Defined in `frontend/omni-asset-web/src/app/app.routes.ts`:
- `/login` -> `LoginComponent` (Unprotected)
- `/dashboard` -> `DashboardComponent` (`canActivate: [authGuard]`)
- `/assets` -> `AssetsComponent` (`canActivate: [authGuard]`)
- `/employees` -> `EmployeesComponent` (`canActivate: [authGuard]`)
- `/devices` -> `DevicesComponent` (`canActivate: [authGuard]`)
- `/enrollment` -> `EnrollmentComponent` (`canActivate: [authGuard]`)
- `/location-map` -> `LocationMapComponent` (`canActivate: [authGuard]`)
- `/audit-logs` -> `AuditLogsComponent` (`canActivate: [authGuard]`)
- `/settings` -> `SettingsComponent` (`canActivate: [authGuard]`)
- `/platform` -> `PlatformAdminComponent` (`canActivate: [platformGuard]`)

---

## 7. Analysis of the Login Redirect Issue (Root Cause)

### The Defect:
When a user logs in, authentication succeeds and tokens are saved in `localStorage`, but Angular does not automatically navigate to `/dashboard`. When the user manually types `/dashboard` or refreshes the page, the dashboard opens correctly.

### Root Cause Analysis:
1. **Stale Signal Dependency in `AuthService`**:
   ```typescript
   // auth.service.ts
   isAuthenticated = computed(() => !!this.getToken());
   getToken(): string | null {
     return localStorage.getItem('omni_token');
   }
   ```
   In Angular, `computed()` only recomputes when an **Angular Signal** read inside the computation changes. `localStorage.getItem` is NOT an Angular Signal.
   - When the app boots on `/login`, `isAuthenticated` evaluates to `false` and caches `false`.
   - When `login()` executes, it writes to `localStorage` and updates `currentUser` and `activeTenant` signals, but `isAuthenticated` does not depend on those signals.
   - `this.router.navigate(['/dashboard'])` triggers `authGuard`.
   - `authGuard` calls `auth.isAuthenticated()`. Since no tracked signal changed, Angular returns the cached `false`.
   - `authGuard` cancels navigation and returns `createUrlTree(['/login'])`.
   - When the user manually navigates in the address bar or reloads, Angular bootstraps from scratch, reads `localStorage` upon initialization, and `isAuthenticated` initializes to `true`.
2. **Non-Reactive Route Tracking in `App` Component**:
   ```typescript
   // app.ts
   isAuthPage = computed(() => {
     return !this.auth.isAuthenticated() || this.router.url.includes('/login');
   });
   ```
   `this.router.url` is a standard string property on `Router`, not an Angular signal. Reading it inside `computed()` does not establish a reactive subscription to router navigation events.
3. **Role-Based Post-Login Navigation**:
   The current `login.component.ts` hardcodes navigation to `/dashboard` for all tenant users, without steering different roles (Employee self-service vs IT Admin vs Platform Admin) to their appropriate dashboards.

---

## 8. Missing Modules & Scope for Extension

1. **Asset Management Module (Phase 3 Requirements)**:
   - Asset Categories entity & catalog (`Category`, `Brand`, `Vendor`, `PurchaseCost`, `Specifications`, `Location`, `Department`).
   - Extended lifecycle actions: Asset transfer, Asset maintenance records, Asset disposal, Employee asset requests.
   - Detailed Asset reports and dashboard metrics.
2. **AssetTiger Data Migration Module (Phase 4 Requirements)**:
   - Dedicated migration subsystem to ingest enterprise AssetTiger CSV/Excel exports (~13,000 assets).
   - Ingestion workflow: File upload -> Header inspection -> Column mapping -> Validation & duplicate detection -> Import preview -> Chunked batch execution (500 records/batch) -> Progress monitoring -> Error reporting & row-level retry.
   - Security: Tenant isolation, spreadsheet formula injection prevention, row-level validation.

---

## 9. Current Build and Test Status

- **.NET 10 Solution Build**: `PASSED` (0 errors, 0 warnings).
- **Automated Tests**: `PASSED` (21 / 21 tests passed, 100% pass rate).
- **Angular 20 Production Build**: `PASSED` (0 compilation errors, bundle generation complete in 12.9s).
- **Windows Agent Build**: `PASSED` (0 errors, 0 warnings).

---

## 10. Recommended Implementation Sequence

1. **Step 2**: Present this audit report and review with the project plan.
2. **Step 3 & 4 (Phase 2)**: Fix the login redirect issue by converting authentication state to a proper Angular signal (`token = signal<string | null>(...)`), tracking router events reactively, and implementing role-based dashboard navigation.
3. **Step 5 (Phase 3)**: Extend the Asset Management entities, DTOs, services, and frontend UI to support complete asset lifecycle (Categories, Brands, Vendors, Maintenance, Disposal, Requests).
4. **Step 6, 7, 8, 9 (Phase 4)**: Design and build the AssetTiger Data Migration Module (backend pipeline with chunked transactions, column mapping, dry-run validation, and Angular migration screens).
5. **Step 10, 11, 12**: Multi-tenant security verification, comprehensive automated testing, and documentation updates.
