# OmniAsset — Universal Multi-Tenant IT Asset Management & Endpoint Monitoring Platform

[![.NET 10](https://img.shields.io/badge/.NET-10.0-512bd4.svg)](https://dotnet.microsoft.com/)
[![Angular](https://img.shields.io/badge/Angular-20-dd0031.svg)](https://angular.dev/)
[![SQL Server](https://img.shields.io/badge/Database-SQL%20Server%20%2F%20LocalDB-CC292B.svg)](https://www.microsoft.com/sql-server)
[![Multi-Tenant](https://img.shields.io/badge/Architecture-Universal%20Multi--Tenant-blue.svg)]()
[![License](https://img.shields.io/badge/License-Commercial%20Enterprise-success.svg)]()

---

## 1. Product Overview
**OmniAsset** is a carrier-grade, commercial IT Asset Management (ITAM) and Endpoint Monitoring system built from the ground up for strict multi-tenancy.

### Key Capabilities
- **Universal Multi-Tenancy**: Dynamic onboarding of organizations via platform administration APIs and web interface without code recompilation or dedicated branches.
- **Enterprise Asset Lifecycle**: Configurable Asset Tagging rules (e.g., `CORP/BLR/00123` mapped to OS hostnames), hardware assignment, custodian transfer history, and warranties.
- **Universal Windows Agent (`ITAssetAgent`)**: Generic, zero-config agent packaged once and distributed to all tenants. Secure DPAPI-protected enrollment tokens bind devices directly to customer tenants.
- **Endpoint Telemetry & Health**: CPU, RAM, per-drive capacity/filesystem, available memory-module details, network interfaces, OS build numbers, and background heartbeats with online/offline health thresholds.
- **Privacy-Respecting Location Tracking**: Windows Location API geocoordinates with automatic IP geolocation fallback, accuracy indices, retention policies, and audited viewing logs.
- **Role-Based Access Control (RBAC)**: Platform Admins provision organization IT Managers; each IT Manager can add IT Executive and Helpdesk accounts for their organization. Existing Tenant Administrators retain IT Manager permissions.
- **Manager-Gated Changes**: IT Executive and Helpdesk asset/employee edits and deletions require IT Manager approval before they are applied. IT Manager changes apply directly; all approvals remain tenant-scoped and audited.
- **Real-Time Live Console**: SignalR-powered device heartbeat dashboards with interactive Leaflet/OpenStreetMap visual mapping.

---

## 2. Solution Structure
```
c:\Users\anoop\Sigma\Automation\
├── backend/
│   ├── OmniAsset.Domain/          # Pure Domain Entities, Enums, Value Objects
│   ├── OmniAsset.Application/     # Services, DTOs, Mappings, Business Rules
│   ├── OmniAsset.Infrastructure/  # EF Core, SQL Server, Auth, Interceptors, DPAPI
│   └── OmniAsset.Api/             # ASP.NET Core 10 Web API, Controllers, SignalR Hubs
├── agent/
│   └── OmniAsset.Agent/           # Generic Windows Service / Worker Executable
├── frontend/
│   └── omni-asset-web/            # Angular 20 SPA with Angular Material & Leaflet
├── tests/
│   └── OmniAsset.Tests/           # xUnit Integration, Security & Tenant Isolation tests
├── docs/                          # Comprehensive Architectural & Security Documentation
│   ├── ARCHITECTURE.md
│   ├── TENANCY.md
│   ├── SECURITY.md
│   └── DEPLOYMENT.md
├── PROJECT_PLAN.md                # Phase-by-phase implementation tracking
├── AGENTS.md                      # Agent architecture and enrollment specs
└── README.md                      # System documentation and getting started
```

---

## 3. Technology Stack & Prerequisites
- **Backend**: C# 13 / .NET 10 SDK, ASP.NET Core Web API, Entity Framework Core 10, ASP.NET Core Identity, JWT, SignalR, Swagger/OpenAPI.
- **Database**: Microsoft SQL Server / SQL Server LocalDB (`MSSQLLocalDB`).
- **Frontend**: Angular 20, TypeScript 5, Angular Material, Leaflet Maps, RxJS.
- **Agent**: .NET 10 Worker Service, Windows Service installer, System.Management / CIM.
- **Testing**: xUnit, FluentAssertions, Microsoft.AspNetCore.Mvc.Testing.

---

## 4. Quick Start: Local Development

### 1. Database Setup
Start SQL Server LocalDB (or standard SQL Server instance):
```powershell
sqllocaldb start MSSQLLocalDB
```
The application automatically creates and migrates the database `OmniAssetDb` upon startup with default seed data.

### 2. Run the Backend API
```powershell
cd backend/OmniAsset.Api
dotnet run
```
Swagger UI will be accessible at: `https://localhost:5001/swagger` (or `http://localhost:5000/swagger`).

### 3. Run the Angular Frontend
```powershell
cd frontend/omni-asset-web
npm install
npm start
```
Navigate to: `http://localhost:4200`

### 4. Build and Run the ITAssetAgent
```powershell
cd agent/OmniAsset.Agent
dotnet build -c Release
```
To enroll an endpoint:
```powershell
OmniAsset.Agent.exe enroll --server https://localhost:5001 --token <ENROLLMENT_TOKEN>
```
To run as a service:
```powershell
OmniAsset.Agent.exe
```

For a managed endpoint, publish/copy the Windows executable to the device, create an enrollment invitation in OmniAsset, and run these commands from an elevated PowerShell terminal:
```powershell
.\OmniAsset.Agent.exe enroll --server https://itam.example.com --token <ENROLLMENT_TOKEN>
.\OmniAsset.Agent.exe install
```
The installer registers the agent as an automatic-start Windows service running as LocalSystem. To remove it, run `.\OmniAsset.Agent.exe uninstall` from an elevated terminal.

### Endpoint monitoring and location
- Agent v1.1.0 reports hardware/OS inventory at enrollment, including per-drive capacity/free space/filesystem and accessible memory-slot module details, plus real CPU, memory, disk, uptime, and network heartbeat data while running. Some devices or firmware may not expose memory-slot details.
- Location is sampled every 5 minutes by default. Windows Location API is attempted first; it requires Windows location services/permission. If unavailable, the tenant-controlled fallback uses approximate IP geolocation through `ipapi.co`; this sends the endpoint's public IP to that provider and may identify only the network/region, not the physical device.
- Existing tenant polling values of 15 minutes are migrated to 5 minutes. Managers can change the interval (minimum 5 minutes) in Organization & Monitoring Settings.
- The endpoint list refreshes health/telemetry every minute, and the map refreshes locations every 5 minutes. Status is Online under 3 minutes, Offline from 3–10 minutes, and Never Seen/Stale after 10 minutes.
- The agent does not collect keystrokes, passwords, browser history, microphone, webcam, or personal documents.

---

## 5. Security Principles
- **No Hardcoded Tenants**: No company name is baked into code, tables, migrations, or frontend dropdowns.
- **Server-Side Tenant Isolation**: EF Core Query Filters + Application Service validation guarantees Tenant A cannot read, modify, or delete Tenant B assets or locations.
- **Cryptographic Credentialing**: Device enrollment issues a DPAPI-encrypted hardware secret. Revoking the device in the web console instantly blocks future telemetry submissions.
- **Restricted Agent Vault**: Device credentials are protected with machine-scope DPAPI and a ProgramData ACL limited to LocalSystem and local Administrators.
