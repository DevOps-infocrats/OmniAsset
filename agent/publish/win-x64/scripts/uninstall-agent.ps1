<#
.SYNOPSIS
    Cleanly uninstalls the OmniAsset Endpoint Agent Windows Service and Wallpaper Helper Scheduled Task.
#>
param(
    [switch]$PurgeData,
    [string]$InstallDir = "$env:ProgramFiles\OmniAsset\Agent"
)

$ErrorActionPreference = "Stop"
$Principal = New-Object Security.Principal.WindowsPrincipal([Security.Principal.WindowsIdentity]::GetCurrent())
if (-not $Principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) {
    Write-Error "Run uninstall-agent.ps1 from an elevated Administrator PowerShell prompt."
    exit 1
}

$TaskName = "OmniAsset Wallpaper Helper"
if (Get-ScheduledTask -TaskName $TaskName -ErrorAction SilentlyContinue) {
    Unregister-ScheduledTask -TaskName $TaskName -Confirm:$false
}

$Svc = Get-Service -Name "OmniAssetAgent" -ErrorAction SilentlyContinue
if ($Svc) {
    if ($Svc.Status -eq 'Running') {
        Stop-Service -Name "OmniAssetAgent" -Force
        $Svc.WaitForStatus('Stopped', [TimeSpan]::FromSeconds(15))
    }
    & "$env:SystemRoot\System32\sc.exe" delete OmniAssetAgent | Out-Null
}

if (Test-Path $InstallDir) {
    Remove-Item -Path $InstallDir -Recurse -Force
}

if ($PurgeData) {
    $DataDir = Join-Path $env:ProgramData "OmniAsset"
    if (Test-Path $DataDir) {
        Remove-Item -Path $DataDir -Recurse -Force
    }
}

Write-Host "OmniAsset Endpoint Agent removed."
