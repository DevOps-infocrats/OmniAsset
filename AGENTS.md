# Universal IT Asset Agent (`ITAssetAgent`) Specification

## 1. Role and Principles
The `ITAssetAgent` is a generic, tenant-agnostic Windows Background Service / Worker Service executable built in .NET 10.
- **Universal Binary**: Never compile tenant IDs, API secrets, customer company names, or URLs into the executable.
- **Enterprise Safety**:
  - Does NOT collect keystrokes, passwords, browser history, microphone, webcam, or personal documents.
  - Exclusively gathers hardware specifications, Windows OS version and build, network/adapter configuration, and authorized location (with fallback to IP geolocation).
- **Graceful Lifecycle**:
  - Resilient to network outages via jittered exponential backoff retries.
  - Runs with least privilege as a Windows Service (`NT AUTHORITY\LocalSystem` or `NetworkService`).
  - Supports clean SIGTERM / service stop handling without state corruption.

## 2. Enrollment & Identity Workflow
```
[ IT Administrator in Web UI ]
               │
               ▼
   Creates Enrollment Invitation
   (Generates short-lived, single-use Enrollment Token)
               │
               ▼
   [ Run ITAssetAgent with Token ]
   ITAssetAgent.exe enroll --server https://itam.example.com --token <ENROLLMENT_TOKEN>
               │
               ▼
   Server validates token & binds Device to TenantId
               │
               ▼
   Issues unique DeviceId & cryptographic DeviceSecret
               │
               ▼
   Agent securely stores credentials using Windows DPAPI (ProtectedData)
   in %ProgramData%\OmniAsset\agent_vault.dat (Restricted ACLs)
               │
               ▼
   Subsequent Heartbeats & Inventory updates authenticate via:
   Header: X-Device-Id: <Guid>
   Header: X-Device-Secret: <Secret>
```

## 3. Inventory Payload Schema
The agent collects and transmits the following structured system information:
- **Hostname**: Machine NetBIOS and DNS name
- **Operating System**: OS Caption (e.g., Windows 11 Enterprise), Version, Build Number, Architecture (x64/ARM64)
- **Processor**: CPU Name, Number of Cores, Logical Processors, Architecture
- **Memory**: Total Installed RAM (Bytes and GB), Memory Slot information where accessible
- **Storage**: Fixed Disks, Drive Letters, Total Capacity (GB), Available Free Space (GB), File System
- **Network Interfaces**: Primary IP Address, MAC Address, Gateway, DNS Servers, DHCP status
- **System Serial**: BIOS / Motherboard serial number (via WMI/CIM where permitted)
- **Agent Metadata**: Installed Agent Version, Boot Time, Last Scan Timestamp

## 4. Heartbeat & Location Reporting
- Heartbeat interval defaults to 60 seconds (configurable per tenant).
- Reports:
  - Online status and uptime
  - Memory & Disk utilization percentages
  - Active network IP address
  - Location sample: Latitude, Longitude, Accuracy (meters), Provider (`WindowsLocationApi` or `IpGeolocationFallback`)
- Server evaluates heartbeats:
  - `< 3 mins`: **Online** (Green)
  - `3 - 10 mins`: **Offline** (Yellow)
  - `> 10 mins`: **Never Seen / Stale** (Red)

## 5. Security & Revocation
- If an administrator revokes a device in the web console, the server invalidates `DeviceSecret`.
- On next heartbeat, API returns `401 Unauthorized` / `403 Revoked`.
- Agent terminates reporting, logs the revocation event, and switches to dormant status until re-enrolled with a new invitation token.
