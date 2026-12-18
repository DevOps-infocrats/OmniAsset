<#
.SYNOPSIS
    Idempotently installs or uninstalls the OmniAsset User-Session Wallpaper Helper Scheduled Task.
.DESCRIPTION
    Registers a Windows Scheduled Task triggered At Logon of Any User so that every interactive
    Windows user session (current and future logins) applies the active OmniAsset wallpaper.
#>
param(
    [switch]$Uninstall,
    [string]$HelperExePath = (Join-Path $PSScriptRoot "OmniAsset.WallpaperHelper.exe")
)

$TaskName = "OmniAsset Wallpaper Helper"

if ($Uninstall) {
    if (Get-ScheduledTask -TaskName $TaskName -ErrorAction SilentlyContinue) {
        Unregister-ScheduledTask -TaskName $TaskName -Confirm:$false
        Write-Host "Removed Scheduled Task '$TaskName'."
    } else {
        Write-Host "Scheduled Task '$TaskName' is not installed."
    }
    exit 0
}

if (-not (Test-Path $HelperExePath)) {
    Write-Error "OmniAsset.WallpaperHelper.exe not found at '$HelperExePath'. Publish/copy it alongside this script first."
    exit 1
}

$Action = New-ScheduledTaskAction -Execute $HelperExePath -Argument "--apply-current-user"
$Trigger = New-ScheduledTaskTrigger -AtLogOn
$Principal = New-ScheduledTaskPrincipal -GroupId "BUILTIN\Users" -RunLevel Limited
$Settings = New-ScheduledTaskSettingsSet -AllowStartIfOnBatteries -DontStopIfGoingOnBatteries -MultipleInstances Parallel -Hidden

Register-ScheduledTask `
    -TaskName $TaskName `
    -Action $Action `
    -Trigger $Trigger `
    -Principal $Principal `
    -Settings $Settings `
    -Description "Applies OmniAsset managed desktop wallpaper for each logging-in Windows user." `
    -Force | Out-Null

Write-Host "Registered Scheduled Task '$TaskName' for all Windows users."
