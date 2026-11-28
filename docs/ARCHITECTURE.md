# Architecture & Design Specifications

## 1. Architectural Philosophy
OmniAsset is engineered according to Clean Architecture / Hexagonal Architecture principles:
- **Domain Layer**: Contains fundamental enterprise business entities, value objects, and domain events. Completely decoupled from database frameworks, web protocols, and UI concerns.
- **Application Layer**: Contains business use cases, command/query handlers, service interfaces, DTOs, data validation rules, and tenant context resolution.
- **Infrastructure Layer**: Implements persistence via Entity Framework Core, SQL Server schema mapping, Identity security, DPAPI encryption, external geolocation providers, and email notification stubs.
- **Presentation / API Layer**: ASP.NET Core 10 Web API, JWT authentication middleware, Tenant resolution middleware, SignalR hub for real-time telemetry, and OpenAPI Swagger documentation.
- **Client Tier**: Modern Angular 20 SPA with lazy-loaded modules, stateful reactive services, Material Design, and OpenStreetMap Leaflet integration.
- **Endpoint Agent**: Lightweight .NET 10 Worker / Windows Service running continuously in the background on enrolled endpoints.

```
       ┌────────────────────────────────────────────────────────┐
       │                   Angular 20 Frontend                  │
       └──────────────┬───────────────────────────┬─────────────┘
                      │ HTTPS REST                │ WSS SignalR
                      ▼                           ▼
┌─────────────────────────────────────────────────────────────────────────┐
│                     ASP.NET Core Web API (NET 10)                       │
│  ┌───────────────────────────────────────────────────────────────────┐  │
│  │   Tenant Resolution Middleware (JWT / Verified Membership)        │  │
│  └─────────────────────────────────┬─────────────────────────────────┘  │
│                                    ▼                                    │
│  ┌───────────────────────────────────────────────────────────────────┐  │
│  │  Application Services (Tenant, Asset, Employee, Device, Audit)    │  │
│  └─────────────────────────────────┬─────────────────────────────────┘  │
│                                    ▼                                    │
│  ┌───────────────────────────────────────────────────────────────────┐  │
│  │     EF Core 10 DbContext (Global Query Filters per TenantId)       │  │
│  └─────────────────────────────────┬─────────────────────────────────┘  │
└────────────────────────────────────┼────────────────────────────────────┘
                                     │
                                     ▼
                      ┌────────────────────────────┐
                      │    SQL Server / LocalDB    │
                      └────────────────────────────┘
                                     ▲
                                     │ HTTPS (Device-Auth)
       ┌─────────────────────────────┴──────────────────────────┐
       │              Windows Service ITAssetAgent              │
       │   [ WMI / CIM Inventory ] [ DPAPI Secure Storage ]     │
       └────────────────────────────────────────────────────────┘
```

## 2. Component Breakdown

### 2.1 Backend Core
- **`TenantContext`**: Request-scoped service resolving `CurrentTenantId`, `CurrentUserId`, and `IsPlatformAdmin`.
- **`TenantResolutionMiddleware`**: Validates incoming bearer tokens and membership claims. Unauthenticated requests targeting tenant resources are rejected.
- **`AppDbContext`**: Implements `HasQueryFilter(e => e.TenantId == _tenantContext.CurrentTenantId)` on all entities implementing `ITenantScoped`.
- **`DeviceHub`**: SignalR hub accepting connection groups bound to `TenantId`. Guarantees live device metrics are strictly isolated within the authenticated tenant's group.

### 2.2 Agent Design
- Generic .NET 10 executable without baked-in secrets.
- Enrolls using a single-use, time-bounded token issued by a tenant administrator.
- Generates a local RSA/AES cryptographically random `DeviceSecret`, exchanges it with the server, and locks it into DPAPI storage.
- Periodically scans:
  - WMI (`Win32_Processor`, `Win32_OperatingSystem`, `Win32_LogicalDisk`, `Win32_NetworkAdapterConfiguration`, `Win32_ComputerSystemProduct`)
  - Memory capacity via `GlobalMemoryStatusEx`
  - Location via Windows Geolocation API with graceful IP geolocation fallback.

### 2.3 Angular Web Client
- Modular architecture with standalone components where appropriate.
- JWT Interceptor automatically attaches bearer tokens and intercepts 401/403 responses.
- Dynamic Tenant Theming: Fetches tenant display name, logo URL, and primary branding colors from `/api/v1/tenant/settings`.
