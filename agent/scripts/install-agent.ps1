<#
.SYNOPSIS
    Idempotently installs or upgrades the OmniAsset Endpoint Agent Windows Service and Wallpaper Helper.
.DESCRIPTION
    Copies OmniAsset.Agent.exe, OmniAsset.WallpaperHelper.exe, and appsettings.json to
    C:\Program Files\OmniAsset\Agent\, verifies API reachability, enrolls automatically using
    OrgEnrollmentKey (or explicit -ServerUrl / -EnrollmentToken), registers & starts OmniAssetAgent,
    and registers the hidden logon Wallpaper Helper Scheduled Task.
#>
param(
    [string]$ServerUrl,
    [string]$EnrollmentToken,
    [string]$InstallDir = "$env:ProgramFiles\OmniAsset\Agent",
    [switch]$NonInteractive
)

$ErrorActionPreference = "Stop"

function Test-ServerTcpReachable {
    param([string]$Url)
    try {
        $uri = [System.Uri]$Url
        $port = if ($uri.IsDefaultPort) { if ($uri.Scheme -eq 'https') { 443 } else { 80 } } else { $uri.Port }
        $client = New-Object System.Net.Sockets.TcpClient
        $task = $client.ConnectAsync($uri.Host, $port)
        $ok = $task.Wait(5000) -and $client.Connected
        $client.Close()
        return @{ Ok = $ok; Host = $uri.Host; Port = $port }
    } catch {
        return @{ Ok = $false; Host = $Url; Port = 0 }
    }
}

$Principal = New-Object Security.Principal.WindowsPrincipal([Security.Principal.WindowsIdentity]::GetCurrent())
if (-not $Principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) {
    Write-Error "Run install-agent.ps1 from an elevated Administrator PowerShell prompt."
    exit 1
}

$SourceDir = Split-Path -Parent $PSScriptRoot
if (-not (Test-Path (Join-Path $SourceDir "OmniAsset.Agent.exe"))) {
    $SourceDir = $PSScriptRoot
}

$AgentSrc = Join-Path $SourceDir "OmniAsset.Agent.exe"
if (-not (Test-Path $AgentSrc)) {
    Write-Error "OmniAsset.Agent.exe not found in '$SourceDir'."
    exit 1
}

# Stop existing service if upgrading
$ExistingSvc = Get-Service -Name "OmniAssetAgent" -ErrorAction SilentlyContinue
if ($ExistingSvc -and $ExistingSvc.Status -eq 'Running') {
    Stop-Service -Name "OmniAssetAgent" -Force
    $ExistingSvc.WaitForStatus('Stopped', [TimeSpan]::FromSeconds(15))
}

New-Item -ItemType Directory -Path $InstallDir -Force | Out-Null
Get-ChildItem -Path $SourceDir -File | ForEach-Object {
    Copy-Item -Path $_.FullName -Destination (Join-Path $InstallDir $_.Name) -Force
}

# Restrict Program Files\OmniAsset\Agent ACLs (SYSTEM & Admins FullControl; Users ReadAndExecute)
$Acl = Get-Acl $InstallDir
$Acl.SetAccessRuleProtection($true, $false)
$Acl.SetAccessRule((New-Object System.Security.AccessControl.FileSystemAccessRule("NT AUTHORITY\SYSTEM", "FullControl", "ContainerInherit,ObjectInherit", "None", "Allow")))
$Acl.AddAccessRule((New-Object System.Security.AccessControl.FileSystemAccessRule("BUILTIN\Administrators", "FullControl", "ContainerInherit,ObjectInherit", "None", "Allow")))
$Acl.AddAccessRule((New-Object System.Security.AccessControl.FileSystemAccessRule("BUILTIN\Users", "ReadAndExecute", "ContainerInherit,ObjectInherit", "None", "Allow")))
Set-Acl -Path $InstallDir -AclObject $Acl

$AgentExe = Join-Path $InstallDir "OmniAsset.Agent.exe"
$AppSettingsPath = Join-Path $InstallDir "appsettings.json"

if (-not [string]::IsNullOrWhiteSpace($ServerUrl) -and -not [string]::IsNullOrWhiteSpace($EnrollmentToken)) {
    & "$AgentExe" enroll --server "$ServerUrl" --token "$EnrollmentToken"
    if ($LASTEXITCODE -ne 0) {
        Write-Error "Enrollment failed with exit code $LASTEXITCODE."
        exit $LASTEXITCODE
    }
} else {
    if (Test-Path $AppSettingsPath) {
        $Cfg = Get-Content $AppSettingsPath -Raw | ConvertFrom-Json
        if (-not [string]::IsNullOrWhiteSpace($ServerUrl)) {
            $Cfg.ServerUrl = $ServerUrl.Trim().TrimEnd('/')
            $Cfg | ConvertTo-Json -Depth 5 | Set-Content -Path $AppSettingsPath -Encoding UTF8
        }

        if ($Cfg.AutoEnroll -and -not [string]::IsNullOrWhiteSpace($Cfg.OrgEnrollmentKey) -and -not [string]::IsNullOrWhiteSpace($Cfg.ServerUrl)) {
            $targetUrl = [string]$Cfg.ServerUrl
            $probe = Test-ServerTcpReachable -Url $targetUrl
            if (-not $probe.Ok) {
                Write-Warning "Cannot reach OmniAsset API at '$targetUrl' (TCP $($probe.Host):$($probe.Port) failed)."
                if ($probe.Host -eq 'localhost' -or $probe.Host -eq '127.0.0.1') {
                    Write-Warning "'localhost' points to THIS Windows PC, not your OmniAsset server. Either start OmniAsset API on this machine, re-download the ZIP after configuring AgentPackaging:PublicServerUrl, or re-run with -ServerUrl http://<SERVER_LAN_IP>:5117."
                } else {
                    Write-Warning "Ensure OmniAsset API is running and Windows Firewall on the server allows inbound TCP port $($probe.Port)."
                }

                if (-not $NonInteractive) {
                    $overrideUrl = Read-Host "Enter reachable OmniAsset Server URL (e.g. http://192.168.1.10:5117) or press Enter to abort"
                    if (-not [string]::IsNullOrWhiteSpace($overrideUrl)) {
                        $overrideUrl = $overrideUrl.Trim().TrimEnd('/')
                        $probe2 = Test-ServerTcpReachable -Url $overrideUrl
                        if (-not $probe2.Ok) {
                            Write-Error "Entered Server URL '$overrideUrl' is also unreachable. Aborting installation."
                            exit 1
                        }
                        $Cfg.ServerUrl = $overrideUrl
                        if ($overrideUrl.StartsWith("http://", [System.StringComparison]::OrdinalIgnoreCase)) {
                            $Cfg | Add-Member -NotePropertyName "AllowInsecureHttpInDev" -NotePropertyValue $true -Force
                        }
                        $Cfg | ConvertTo-Json -Depth 5 | Set-Content -Path $AppSettingsPath -Encoding UTF8
                    } else {
                        Write-Error "Installation aborted because OmniAsset API is unreachable."
                        exit 1
                    }
                } else {
                    Write-Error "Installation aborted because OmniAsset API '$targetUrl' is unreachable."
                    exit 1
                }
            }

            & "$AgentExe" auto-enroll
            if ($LASTEXITCODE -ne 0) {
                Write-Error "Zero-token auto-enrollment failed with exit code $LASTEXITCODE."
                exit $LASTEXITCODE
            }
        }
    }
}

if (-not $ExistingSvc) {
    & "$AgentExe" install
    if ($LASTEXITCODE -ne 0) {
        Write-Error "Service installation failed with exit code $LASTEXITCODE."
        exit $LASTEXITCODE
    }
} else {
    Start-Service -Name "OmniAssetAgent"
}

$HelperExe = Join-Path $InstallDir "OmniAsset.WallpaperHelper.exe"
if (Test-Path $HelperExe) {
    $Action = New-ScheduledTaskAction -Execute "`"$HelperExe`"" -Argument "--apply-current-user"
    $Trigger = New-ScheduledTaskTrigger -AtLogOn
    $TaskPrincipal = New-ScheduledTaskPrincipal -GroupId "BUILTIN\Users" -RunLevel Limited
    $Settings = New-ScheduledTaskSettingsSet -AllowStartIfOnBatteries -DontStopIfGoingOnBatteries -MultipleInstances Parallel -Hidden
    Register-ScheduledTask -TaskName "OmniAsset Wallpaper Helper" -Action $Action -Trigger $Trigger -Principal $TaskPrincipal -Settings $Settings -Force | Out-Null
}

Write-Host "OmniAsset Endpoint Agent installed and running silently as Windows Service 'OmniAssetAgent'."
