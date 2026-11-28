# Deployment and Operations Guide

## 1. Supported Deployment Topologies

### Topology A: Shared SaaS Hosting (Multi-Tenant)
- Single cluster of ASP.NET Core API nodes behind a Reverse Proxy (IIS / NGINX / Cloudflare).
- Shared SQL Server cluster hosting `OmniAssetDb`.
- High tenant density with dynamic provisioning.
- Single unified Angular 20 web client bundle.
- Central API domain: `https://api.omniasset.io`
- Portal domain: `https://app.omniasset.io`

### Topology B: Dedicated Customer Hosting (Single-Tenant)
- Dedicated ASP.NET Core API deployment and dedicated SQL Server database instance for high-security or regulated enterprise clients.
- Identical code base, identical Docker image or release artifact.
- Configured via environment variables:
  ```json
  {
    "Tenancy": {
      "Mode": "Dedicated",
      "FixedTenantKey": "ENTERPRISE_KEY"
    },
    "ConnectionStrings": {
      "DefaultConnection": "Server=sql.enterprise.internal;Database=OmniAsset_Dedicated;..."
    }
  }
  ```

---

## 2. Windows Service Deployment (`ITAssetAgent`)

### 2.1 Publishing the Agent
Publish self-contained or framework-dependent Windows executable:
```powershell
cd agent/OmniAsset.Agent
dotnet publish -c Release -r win-x64 --self-contained false -o C:\OmniAsset\Publish\Agent
```

### 2.2 Installing as a Windows Service
Run PowerShell as Administrator on target machine:
```powershell
# 1. Create service
New-Service -Name "OmniAssetAgent" `
            -BinaryPathName "C:\OmniAsset\Agent\OmniAsset.Agent.exe" `
            -DisplayName "OmniAsset IT Asset Monitoring Agent" `
            -StartupType Automatic `
            -Description "Gathers hardware inventory and transmits secure device telemetry for IT Asset Management."

# 2. Perform initial enrollment
& "C:\OmniAsset\Agent\OmniAsset.Agent.exe" enroll --server "https://itam.example.com" --token "<ENROLLMENT_TOKEN>"

# 3. Start service
Start-Service -Name "OmniAssetAgent"
```

### 2.3 Silent Enterprise GPO / Intune Deployment
Deploy MSI or PowerShell script with:
`OmniAsset.Agent.exe enroll --server https://api.yourdomain.com --token %TOKEN% --silent`

---

## 3. Database Migration and Seeding
Database migrations run automatically on startup in development, or can be executed via EF Core CLI:
```powershell
dotnet ef database update --project backend/OmniAsset.Infrastructure --startup-project backend/OmniAsset.Api
```

### Initial Platform Operator Bootstrap
A seed script or environment variable can provision the primary platform operator:
```json
{
  "PlatformBootstrap": {
    "Email": "admin@platform.omniasset.local",
    "InitialPassword": "PlatformSuperAdminSecure2026!"
  }
}
```
Upon initial launch, the system creates the platform owner and records a security audit log event.

## 4. Asset Assignment and Return Email Workflow
Asset assignment confirmation and employee return reports use SMTP. For local Development, persist the non-secret SMTP settings with User Secrets so they remain available whenever the API is launched from its project:

```powershell
dotnet user-secrets set "AssetWorkflow:Smtp:Host" "smtp.yourdomain.com" --project backend/OmniAsset.Api
dotnet user-secrets set "AssetWorkflow:Smtp:From" "itam@yourdomain.com" --project backend/OmniAsset.Api
dotnet user-secrets set "AssetWorkflow:Smtp:Port" "587" --project backend/OmniAsset.Api
dotnet user-secrets set "AssetWorkflow:Smtp:EnableSsl" "true" --project backend/OmniAsset.Api
```

User Secrets are loaded automatically in the Development environment. Keep them out of source control; User Secrets are intended for local development and are not encrypted. Configure production values in the API process environment or a secret manager:

```powershell
$env:AssetWorkflow__FrontendBaseUrl = "https://app.yourdomain.com"
$env:AssetWorkflow__Smtp__Host = "smtp.yourdomain.com"
$env:AssetWorkflow__Smtp__Port = "587" # Use 587 for STARTTLS, or 465 for implicit TLS
$env:AssetWorkflow__Smtp__EnableSsl = "true"
$env:AssetWorkflow__Smtp__From = "itam@yourdomain.com"
$env:AssetWorkflow__Smtp__Username = "itam@yourdomain.com"
$env:AssetWorkflow__Smtp__Password = "<store in a secret manager>"
```

For local Development credentials, use `dotnet user-secrets set "AssetWorkflow:Smtp:Username" "<username>"` and `dotnet user-secrets set "AssetWorkflow:Smtp:Password" "<password>"` rather than adding them to a tracked file. Port 465 uses implicit TLS; other SSL-enabled ports use STARTTLS, and the server must advertise the requested TLS capability. Do not disable TLS to work around an endpoint that does not offer it, especially when SMTP authentication is enabled. Username and password must either both be configured or both be omitted when the SMTP relay permits anonymous sending. Restart the API after changing configuration. Assignment confirmation links expire after seven days and are single-use. After accepting, the employee receives a separate return-report link. IT confirms the reported return in the asset list after inspection.
