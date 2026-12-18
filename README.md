# OmniAsset — Universal Multi-Tenant IT Asset Management & Endpoint Monitoring Platform

[![.NET 10](https://img.shields.io/badge/.NET-10.0-512bd4.svg)](https://dotnet.microsoft.com/)
[![Angular](https://img.shields.io/badge/Angular-20-dd0031.svg)](https://angular.dev/)
[![PostgreSQL](https://img.shields.io/badge/Database-PostgreSQL%20%7C%20SQL%20Server-336791.svg)](https://www.postgresql.org/)
[![Multi-Tenant](https://img.shields.io/badge/Architecture-Universal%20Multi--Tenant-blue.svg)]()
[![License](https://img.shields.io/badge/License-Commercial%20Enterprise-success.svg)]()

---

## 1. Product Overview
**OmniAsset** is a commercial, multi-tenant IT Asset Management (ITAM), Endpoint Telemetry, and Windows Policy Management platform built with Clean Architecture.

### Key Capabilities
- **Universal Multi-Tenancy**: Dynamic organization onboarding via Platform Admin APIs and web console with strict tenant isolation (`ITenantContext` + EF Core Global Query Filters).
- **Enterprise Asset Lifecycle**: Configurable Asset Tagging rules mapped to OS hostnames, hardware assignment, custodian transfer history, and warranties.
- **Wallpapers & Screen Lock Time (`/wallpapers`)**:
  - Upload **Wallpaper Templates** (Desktop image + optional Lock Screen image) and manage **Screen Lock Time Templates** (machine-wide auto-lock inactivity timeout + AC/DC display turn-off timeouts).
  - **Global Default for All Windows Devices** automatically applies to all currently enrolled and future Windows devices.
  - **Department & Individual Device Overrides** (`IndividualDevice > Department > AllTenantDevices`) with automatic fallback on removal, selective **Reset**, unlimited repeat updates (`A → B → A`), read-only GPO/MDM conflict detection, and live status rows inside **Devices → Endpoint Details**.
- **Zero-Token Pre-Configured Windows Agent (`OmniAsset-Agent-win-x64.zip`)**:
  - Download a tenant-scoped `.zip` from **Device Enrollment & Provisioning** pre-configured with `ServerUrl`, a revocable/rotatable `OrgEnrollmentKey`, `install.bat`, `scripts/install-agent.ps1`, `OmniAsset.Agent.exe`, and `OmniAsset.WallpaperHelper.exe` (`WinExe`, zero CMD popups).
  - Extract and right-click `install.bat` → **Run as administrator** to silently install the `OmniAssetAgent` Windows Service (`LocalSystem`), register the hidden logon helper task, and auto-enroll without typing tokens or CLI flags.
  - Manual single-use enrollment token CLI (`OmniAsset.Agent.exe enroll --server ... --token ...`) remains supported as a secondary workflow.
- **Endpoint Telemetry & Health**: CPU, RAM, per-drive capacity/filesystem, memory-module details, network interfaces, OS build numbers, and 60-second heartbeats (`Online < 3m`, `Offline 3–10m`, `Stale > 10m`).
- **Privacy-Respecting Location Tracking**: WinRT `Geolocator` (including interactive user-session read when Session 0 blocks location) with tenant-controlled `AllowIpGeolocationFallback`, `AccuracyMeters`, and audited viewing logs.
- **Role-Based Access Control (RBAC) & Manager-Gated Changes**: Platform Admins provision organizations; Tenant Admins / IT Managers manage policies, devices, and team members; IT Executive and Helpdesk edits go through manager approval.
- **Real-Time Live Console**: SignalR (`/hubs/devices`) updates for device enrollment, heartbeats, asset confirmations, and wallpaper/screen-lock status broadcasts, plus interactive Leaflet/OpenStreetMap device mapping.

---

## 2. Solution Structure
```
OmniAsset/
├── backend/
│   ├── OmniAsset.Domain/          # Entities, Enums, Common base types
│   ├── OmniAsset.Application/     # Services, DTOs, Interfaces, Validation & Policy Rules
│   ├── OmniAsset.Infrastructure/  # EF Core (PostgreSQL / SQL Server), Identity, JWT, DPAPI, Storage
│   └── OmniAsset.Api/             # ASP.NET Core 10 Web API, Controllers, SignalR Hubs, Middleware
├── agent/
│   ├── OmniAsset.Agent/           # Silent Windows Service (Loop A: Telemetry, Loop B: Location, Loop C: Policy)
│   ├── OmniAsset.WallpaperHelper/ # WinExe interactive-session helper (Desktop SPI/IDesktopWallpaper + Location)
│   └── scripts/                   # publish-agent.ps1, install-agent.ps1, uninstall-agent.ps1
├── frontend/
│   └── omni-asset-web/            # Angular 20 SPA (standalone components, Leaflet, SignalR)
├── tests/
│   └── OmniAsset.Tests/           # xUnit Integration, Security, Tenant Isolation, Location & Wallpaper tests
├── setup-postgres.sql             # Local PostgreSQL database setup helper
└── start.bat                      # One-click local launcher (PostgreSQL + .NET API + Angular)
```

---

## 3. Technology Stack & Prerequisites
- **Backend**: .NET 10 SDK, ASP.NET Core Web API, Entity Framework Core 10, SignalR, Swagger/OpenAPI.
- **Database**: PostgreSQL 14+ (local & production) or SQL Server / LocalDB.
- **Frontend**: Node.js, Angular 20, TypeScript, Leaflet Maps, `@microsoft/signalr`.
- **Agent**: .NET 10 Windows Worker Service (`win-x64` self-contained single-file, `0` `.pdb` files), DPAPI `LocalMachine` credential vault, Windows Service (`OmniAssetAgent`).
- **Testing**: xUnit, FluentAssertions, `Microsoft.AspNetCore.Mvc.Testing`.

---

## 4. Quick Start: Local Development

### Option A: One-Click Launcher (`start.bat`)
Ensure PostgreSQL is running locally (database `omniasset`, default port `5432`), then run from the repository root:
```cmd
start.bat
```
This verifies PostgreSQL, publishes `win-x64` agent binaries if missing, starts the API on `http://0.0.0.0:5117` (with detected LAN IP printed for multi-PC agent testing), and launches Angular at `http://localhost:4200`.

### Option B: Manual Steps

#### 1. Backend API
Configure `ConnectionStrings:DefaultConnection` and `Jwt:SecretKey` (≥ 32 chars) in `backend/OmniAsset.Api/appsettings.Development.json` (gitignored), then run:
```powershell
cd backend/OmniAsset.Api
dotnet run --urls http://0.0.0.0:5117
```
- Swagger UI: `http://localhost:5117/swagger`
- Health Check: `http://localhost:5117/health`

#### 2. Angular Frontend
```powershell
cd frontend/omni-asset-web
npm install
npm start
```
Navigate to `http://localhost:4200`.

#### 3. Build Windows `win-x64` Agent Artifacts
```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File "agent\scripts\publish-agent.ps1" -Force
```
Outputs self-contained single-file `OmniAsset.Agent.exe` and `OmniAsset.WallpaperHelper.exe` (`Subsystem=WinExe(2)`, `0` `.pdb` files) to `agent\publish\win-x64\`.

#### 4. Enroll a Windows Device
- **Zero-Token (Recommended)**: Sign in to OmniAsset → **Device Enrollment & Provisioning** → **Download Windows Agent (.zip)** → extract on the target Windows PC → right-click `install.bat` → **Run as administrator**.
- **Manual Token CLI**:
```powershell
.\OmniAsset.Agent.exe enroll --server http://<SERVER_IP>:5117 --token <ENROLLMENT_TOKEN>
.\OmniAsset.Agent.exe install
```
To uninstall from an elevated PowerShell prompt, run `scripts\uninstall-agent.ps1` or `.\OmniAsset.Agent.exe uninstall`.

---

## 5. Production Deployment & Configuration

### Build Release Artifacts
```powershell
# 1. Run all tests
dotnet test tests\OmniAsset.Tests\OmniAsset.Tests.csproj -c Release

# 2. Publish Backend API
dotnet publish backend\OmniAsset.Api\OmniAsset.Api.csproj -c Release -o backend\OmniAsset.Api\publish

# 3. Build Angular Production Bundle
cd frontend\omni-asset-web
npx ng build --configuration production

# 4. Publish Windows Agent (win-x64)
powershell -NoProfile -ExecutionPolicy Bypass -File "agent\scripts\publish-agent.ps1" -Force
```

### Required Production Environment Variables / `appsettings.Production.json`
Never commit production configs or secrets to Git. Set these on the server:
- `ASPNETCORE_ENVIRONMENT=Production`
- `ConnectionStrings__DefaultConnection`: PostgreSQL connection string
- `Jwt__SecretKey`: Cryptographically random key (≥ 32 characters)
- `AgentPackaging__PublicServerUrl`: Public HTTPS URL (e.g., `https://itam.yourdomain.com`)
- `AgentPackaging__AllowInsecureHttpInDev`: `false`
- `Cors__AllowedOrigins__0`: Public frontend origin (e.g., `https://itam.yourdomain.com`)
- `WallpaperStorage__RootPath`: Persistent directory outside the API publish folder
- `AgentArtifacts__Directory`: Directory containing `OmniAsset.Agent.exe` & `OmniAsset.WallpaperHelper.exe`
- `AgentArtifacts__ScriptsDirectory`: Directory containing `install-agent.ps1` & `uninstall-agent.ps1`
- Initial bootstrap only (first startup when `PlatformUsers` is empty): `OMNIASSET_BOOTSTRAP_EMAIL`, `OMNIASSET_BOOTSTRAP_PASSWORD`, `OMNIASSET_BOOTSTRAP_NAME`

Reverse proxies (Nginx/IIS) should forward `X-Forwarded-For`, `X-Forwarded-Proto`, and `X-Forwarded-Host`, enable WebSocket upgrades for `/hubs/devices`, and allow request bodies ≥ `15M` for wallpaper uploads.

---

## 6. Security Principles
- **Zero Hardcoded Secrets**: No tenant IDs, JWT signing keys, DB passwords, or default admin passwords are compiled into binaries or committed to Git.
- **Strict Tenant Isolation**: EF Core Global Query Filters enforce tenant boundaries across all user-authenticated queries; device-authenticated endpoints using `.IgnoreQueryFilters()` explicitly enforce `TenantId == device.TenantId` and `!IsDeleted`.
- **Cryptographic Credentialing & ACLs**: Agent credentials are encrypted with machine-scope DPAPI in `%ProgramData%\OmniAsset\agent_vault.dat` with ACLs restricted to `LocalSystem` and `Administrators`. Revoking a device in the console immediately blocks subsequent telemetry.
- **Enterprise-Safe & Legitimate Agent**: Runs visibly as `OmniAssetAgent` in `services.msc`, detects external GPO/MDM locks read-only without bypassing them, respects Windows Location permissions, and never collects keystrokes, passwords, browser history, webcam, microphone, or personal files.
