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
    [string]$EmployeeName,
    [string]$EmployeeEmail,
    [string]$EmployeeId,
    [string]$Department,
    [string]$OfficeLocation,
    [string]$AssetTag,
    [string]$Notes,
    [switch]$NonInteractive
)

$ErrorActionPreference = "Stop"

function Format-EmailList {
    param([string]$Raw)
    if ([string]::IsNullOrWhiteSpace($Raw)) { return $null }
    $seen = New-Object 'System.Collections.Generic.HashSet[string]' ([System.StringComparer]::OrdinalIgnoreCase)
    $list = New-Object 'System.Collections.Generic.List[string]'
    foreach ($part in ($Raw -split ',')) {
        $trimmed = $part.Trim()
        if (-not [string]::IsNullOrWhiteSpace($trimmed) -and $seen.Add($trimmed)) {
            $list.Add($trimmed)
        }
    }
    if ($list.Count -eq 0) { return $null }
    return ($list -join ', ')
}

function Test-ServerTcpReachable {
    param([string]$Url)
    try {
        $uri = [System.Uri]$Url.Trim()
        $port = if ($uri.IsDefaultPort) { if ($uri.Scheme -eq 'https') { 443 } else { 80 } } else { $uri.Port }
    } catch {
        return @{ Ok = $false; Host = $Url; Port = 0; Error = $_.Exception.Message }
    }

    $client = $null
    try {
        $client = New-Object System.Net.Sockets.TcpClient
        $task = $client.ConnectAsync($uri.Host, $port)
        $completed = $task.Wait(5000)
        $ok = $completed -and $client.Connected
        return @{ Ok = $ok; Host = $uri.Host; Port = $port; Error = $(if (-not $completed) { "Timed out after 5s" } else { $null }) }
    } catch {
        $msg = if ($_.Exception.InnerException) { $_.Exception.InnerException.Message } else { $_.Exception.Message }
        return @{ Ok = $false; Host = $uri.Host; Port = $port; Error = $msg }
    } finally {
        if ($client) { $client.Dispose() }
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

# Unblock downloaded package files silently (handles Mark-of-the-Web from browser ZIP downloads)
foreach ($dir in @($PSScriptRoot, $SourceDir) | Select-Object -Unique) {
    if (Test-Path $dir) {
        Get-ChildItem -Path $dir -File -ErrorAction SilentlyContinue |
            Where-Object { $_.Extension -in @('.ps1', '.exe', '.dll') } |
            ForEach-Object { try { Unblock-File -Path $_.FullName -ErrorAction SilentlyContinue } catch {} }
    }
}

$AgentSrc = Join-Path $SourceDir "OmniAsset.Agent.exe"
if (-not (Test-Path $AgentSrc)) {
    Write-Error "OmniAsset.Agent.exe not found in '$SourceDir'."
    exit 1
}

$HelperSrc = Join-Path $SourceDir "OmniAsset.WallpaperHelper.exe"
if (-not (Test-Path $HelperSrc)) {
    Write-Error "OmniAsset.WallpaperHelper.exe not found in '$SourceDir'. Re-download the complete Windows Agent (.zip)."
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

# Language-independent SIDs: SYSTEM (S-1-5-18), Administrators (S-1-5-32-544), Users (S-1-5-32-545)
$SystemSid = New-Object System.Security.Principal.SecurityIdentifier("S-1-5-18")
$AdminsSid = New-Object System.Security.Principal.SecurityIdentifier("S-1-5-32-544")
$UsersSid  = New-Object System.Security.Principal.SecurityIdentifier("S-1-5-32-545")

# Restrict Program Files\OmniAsset\Agent ACLs (SYSTEM & Admins FullControl; Users ReadAndExecute)
$Acl = Get-Acl $InstallDir
$Acl.SetAccessRuleProtection($true, $false)
$Acl.SetAccessRule((New-Object System.Security.AccessControl.FileSystemAccessRule($SystemSid, "FullControl", "ContainerInherit,ObjectInherit", "None", "Allow")))
$Acl.AddAccessRule((New-Object System.Security.AccessControl.FileSystemAccessRule($AdminsSid, "FullControl", "ContainerInherit,ObjectInherit", "None", "Allow")))
$Acl.AddAccessRule((New-Object System.Security.AccessControl.FileSystemAccessRule($UsersSid, "ReadAndExecute", "ContainerInherit,ObjectInherit", "None", "Allow")))
Set-Acl -Path $InstallDir -AclObject $Acl

# Ensure ProgramData\OmniAsset\Wallpapers and Logs directories exist with explicit SID ACLs
$ProgramDataOmni = Join-Path $env:ProgramData "OmniAsset"
$WallpapersDir = Join-Path $ProgramDataOmni "Wallpapers"
$LogsDir = Join-Path $ProgramDataOmni "Logs"
New-Item -ItemType Directory -Path $WallpapersDir -Force | Out-Null
New-Item -ItemType Directory -Path $LogsDir -Force | Out-Null

$WpAcl = Get-Acl $WallpapersDir
$WpAcl.SetAccessRuleProtection($true, $false)
$WpAcl.SetAccessRule((New-Object System.Security.AccessControl.FileSystemAccessRule($SystemSid, "FullControl", "ContainerInherit,ObjectInherit", "None", "Allow")))
$WpAcl.AddAccessRule((New-Object System.Security.AccessControl.FileSystemAccessRule($AdminsSid, "FullControl", "ContainerInherit,ObjectInherit", "None", "Allow")))
$WpAcl.AddAccessRule((New-Object System.Security.AccessControl.FileSystemAccessRule($UsersSid, "ReadAndExecute", "ContainerInherit,ObjectInherit", "None", "Allow")))
Set-Acl -Path $WallpapersDir -AclObject $WpAcl

$LogAcl = Get-Acl $LogsDir
$LogAcl.SetAccessRuleProtection($true, $false)
$LogAcl.SetAccessRule((New-Object System.Security.AccessControl.FileSystemAccessRule($SystemSid, "FullControl", "ContainerInherit,ObjectInherit", "None", "Allow")))
$LogAcl.AddAccessRule((New-Object System.Security.AccessControl.FileSystemAccessRule($AdminsSid, "FullControl", "ContainerInherit,ObjectInherit", "None", "Allow")))
Set-Acl -Path $LogsDir -AclObject $LogAcl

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
            $targetUri = $null
            try { $targetUri = [System.Uri]$targetUrl } catch {}
            $isLoopbackHost = $targetUri -and ($targetUri.Host -in @('localhost', '127.0.0.1', '::1'))
            $allowInsecure = [bool]$Cfg.AllowInsecureHttpInDev

            if ($targetUri -and $targetUri.Scheme -eq 'http' -and -not $isLoopbackHost -and -not $allowInsecure) {
                $httpsCandidate = "https://$($targetUri.Host)$(if (-not $targetUri.IsDefaultPort) { ":$($targetUri.Port)" })"
                Write-Warning "ServerUrl '$targetUrl' uses HTTP, but HTTPS is required in production. Checking '$httpsCandidate'..."
                $httpsProbe = Test-ServerTcpReachable -Url $httpsCandidate
                if ($httpsProbe.Ok) {
                    $targetUrl = $httpsCandidate
                    $Cfg.ServerUrl = $httpsCandidate
                    $Cfg | Add-Member -NotePropertyName "AllowInsecureHttpInDev" -NotePropertyValue $false -Force
                    $Cfg | ConvertTo-Json -Depth 5 | Set-Content -Path $AppSettingsPath -Encoding UTF8
                    Write-Host "Updated appsettings.json ServerUrl to '$httpsCandidate'."
                } elseif (-not $NonInteractive) {
                    $overrideHttps = Read-Host "Enter reachable HTTPS OmniAsset Server URL (e.g. $httpsCandidate) or press Enter to abort"
                    if ([string]::IsNullOrWhiteSpace($overrideHttps)) {
                        Write-Error "Installation aborted because HTTPS ServerUrl is required."
                        exit 1
                    }
                    $overrideHttps = $overrideHttps.Trim().TrimEnd('/')
                    $probeHttps = Test-ServerTcpReachable -Url $overrideHttps
                    if (-not $probeHttps.Ok) {
                        Write-Error "Entered Server URL '$overrideHttps' is unreachable. Aborting installation."
                        exit 1
                    }
                    $targetUrl = $overrideHttps
                    $Cfg.ServerUrl = $overrideHttps
                    $Cfg | Add-Member -NotePropertyName "AllowInsecureHttpInDev" -NotePropertyValue $false -Force
                    $Cfg | ConvertTo-Json -Depth 5 | Set-Content -Path $AppSettingsPath -Encoding UTF8
                }
            }

            $probe = Test-ServerTcpReachable -Url $targetUrl
            if (-not $probe.Ok) {
                $detail = if ($probe.Error) { " - $($probe.Error)" } else { "" }
                Write-Warning "Cannot reach OmniAsset API at '$targetUrl' (TCP $($probe.Host):$($probe.Port) failed$detail)."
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
                        } elseif ($overrideUrl.StartsWith("https://", [System.StringComparison]::OrdinalIgnoreCase)) {
                            $Cfg | Add-Member -NotePropertyName "AllowInsecureHttpInDev" -NotePropertyValue $false -Force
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

            if (-not $NonInteractive) {
                Write-Host ""
                Write-Host "Optional User / Assignment Details (press Enter to skip):"
                if ([string]::IsNullOrWhiteSpace($EmployeeName))   { $EmployeeName   = Read-Host "  1. Employee Name / Assigned User (press Enter to skip)" }
                if ([string]::IsNullOrWhiteSpace($EmployeeEmail))  { $EmployeeEmail  = Read-Host "  2. Employee Email(s) (comma-separated, e.g. a@company.com, b@company.com, press Enter to skip)" }
                if ([string]::IsNullOrWhiteSpace($EmployeeId))     { $EmployeeId     = Read-Host "  3. Employee ID (press Enter to skip)" }
                if ([string]::IsNullOrWhiteSpace($Department))     { $Department     = Read-Host "  4. Department (press Enter to skip)" }
                if ([string]::IsNullOrWhiteSpace($OfficeLocation)) { $OfficeLocation = Read-Host "  5. Office Location / Branch (press Enter to skip)" }
                if ([string]::IsNullOrWhiteSpace($AssetTag))       { $AssetTag       = Read-Host "  6. Asset Tag (press Enter to skip)" }
                if ([string]::IsNullOrWhiteSpace($Notes))          { $Notes          = Read-Host "  7. Notes (press Enter to skip)" }
            }

            $NormalizedEmail = Format-EmailList -Raw $EmployeeEmail
            $AutoEnrollArgs = @("auto-enroll")
            if (-not [string]::IsNullOrWhiteSpace($EmployeeName))   { $AutoEnrollArgs += @("--employee-name", $EmployeeName.Trim()) }
            if (-not [string]::IsNullOrWhiteSpace($NormalizedEmail)) { $AutoEnrollArgs += @("--employee-email", $NormalizedEmail) }
            if (-not [string]::IsNullOrWhiteSpace($EmployeeId))     { $AutoEnrollArgs += @("--employee-id", $EmployeeId.Trim()) }
            if (-not [string]::IsNullOrWhiteSpace($Department))     { $AutoEnrollArgs += @("--department", $Department.Trim()) }
            if (-not [string]::IsNullOrWhiteSpace($OfficeLocation)) { $AutoEnrollArgs += @("--office-location", $OfficeLocation.Trim()) }
            if (-not [string]::IsNullOrWhiteSpace($AssetTag))       { $AutoEnrollArgs += @("--asset-tag", $AssetTag.Trim()) }
            if (-not [string]::IsNullOrWhiteSpace($Notes))          { $AutoEnrollArgs += @("--notes", $Notes.Trim()) }

            & "$AgentExe" @AutoEnrollArgs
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

$SvcCheck = Get-Service -Name "OmniAssetAgent" -ErrorAction Stop
$SvcCheck.WaitForStatus('Running', [TimeSpan]::FromSeconds(15))
if ($SvcCheck.Status -ne 'Running') {
    Write-Error "OmniAssetAgent service is not running (status: $($SvcCheck.Status))."
    exit 1
}

Write-Host "OmniAsset Endpoint Agent installed and running silently as Windows Service 'OmniAssetAgent'."
Write-Host "Note: Ensure Windows Settings -> Privacy & security -> Location is ON for Wi-Fi-level location accuracy."
