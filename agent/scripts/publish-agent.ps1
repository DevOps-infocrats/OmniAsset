<#
.SYNOPSIS
    Publishes OmniAsset.Agent and OmniAsset.WallpaperHelper as self-contained single-file win-x64 executables.
#>
param(
    [string]$Configuration = "Release",
    [string]$OutputDir,
    [switch]$IfStale,
    [switch]$Force
)

$ErrorActionPreference = "Stop"
$RepoRoot = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
if ([string]::IsNullOrWhiteSpace($OutputDir)) {
    $OutputDir = Join-Path $RepoRoot "agent\publish\win-x64"
}

$AgentExe = Join-Path $OutputDir "OmniAsset.Agent.exe"
$HelperExe = Join-Path $OutputDir "OmniAsset.WallpaperHelper.exe"

if ($IfStale -and -not $Force -and (Test-Path $AgentExe) -and (Test-Path $HelperExe)) {
    $exeTime = (Get-Item $AgentExe).LastWriteTimeUtc
    $latestSrc = Get-ChildItem -Path (Join-Path $RepoRoot "agent\OmniAsset.Agent"), (Join-Path $RepoRoot "agent\OmniAsset.WallpaperHelper") `
        -Include *.cs, *.csproj -Recurse -File | Sort-Object LastWriteTimeUtc -Descending | Select-Object -First 1
    if ($latestSrc -and $latestSrc.LastWriteTimeUtc -le $exeTime) {
        Write-Host "Agent win-x64 binaries are up-to-date (no source changes newer than $exeTime)."
        exit 0
    }
    Write-Host "Agent source code changed; rebuilding win-x64 binaries..."
}

$DotnetExe = "dotnet"
if (-not (Get-Command dotnet -ErrorAction SilentlyContinue)) {
    $Fallback = "C:\Program Files\dotnet\dotnet.exe"
    if (Test-Path $Fallback) { $DotnetExe = $Fallback }
}

if (Test-Path $OutputDir) {
    Remove-Item -Path $OutputDir -Recurse -Force
}
New-Item -ItemType Directory -Path $OutputDir -Force | Out-Null

Write-Host "Publishing OmniAsset.Agent (win-x64, self-contained single-file, no PDBs)..."
& $DotnetExe publish (Join-Path $RepoRoot "agent\OmniAsset.Agent\OmniAsset.Agent.csproj") `
    -c $Configuration `
    -r win-x64 `
    --self-contained true `
    -p:PublishSingleFile=true `
    -p:IncludeNativeLibrariesForSelfExtract=true `
    -p:DebugType=none `
    -p:DebugSymbols=false `
    -o $OutputDir
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

$HelperProj = Join-Path $RepoRoot "agent\OmniAsset.WallpaperHelper\OmniAsset.WallpaperHelper.csproj"
if (Test-Path $HelperProj) {
    Write-Host "Publishing OmniAsset.WallpaperHelper (win-x64, self-contained single-file WinExe, no PDBs)..."
    & $DotnetExe publish $HelperProj `
        -c $Configuration `
        -r win-x64 `
        --self-contained true `
        -p:PublishSingleFile=true `
        -p:IncludeNativeLibrariesForSelfExtract=true `
        -p:DebugType=none `
        -p:DebugSymbols=false `
        -o $OutputDir
    if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
}

# Remove any residual .pdb files if produced by dependencies
Get-ChildItem -Path $OutputDir -Filter "*.pdb" -File -ErrorAction SilentlyContinue | Remove-Item -Force

# Optional Authenticode code signing (driven strictly by environment variables)
$SignThumbprint = $env:OMNIASSET_SIGN_CERT_THUMBPRINT
$SignPfxPath = $env:OMNIASSET_SIGN_PFX_PATH
$SignPfxPassword = $env:OMNIASSET_SIGN_PFX_PASSWORD
$SignTimestampUrl = if ([string]::IsNullOrWhiteSpace($env:OMNIASSET_SIGN_TIMESTAMP_URL)) { "http://timestamp.digicert.com" } else { $env:OMNIASSET_SIGN_TIMESTAMP_URL }

if (-not [string]::IsNullOrWhiteSpace($SignThumbprint) -or -not [string]::IsNullOrWhiteSpace($SignPfxPath)) {
    $SignTool = $null
    $cmd = Get-Command signtool.exe -ErrorAction SilentlyContinue
    if ($cmd) {
        $SignTool = $cmd.Source
    } else {
        $kitCandidates = Get-ChildItem -Path "C:\Program Files (x86)\Windows Kits\10\bin\*\x64\signtool.exe" -ErrorAction SilentlyContinue |
            Sort-Object FullName -Descending
        if ($kitCandidates) { $SignTool = $kitCandidates[0].FullName }
    }

    if ([string]::IsNullOrWhiteSpace($SignTool) -or -not (Test-Path $SignTool)) {
        Write-Error "Authenticode signing was requested, but signtool.exe was not found in PATH or Windows Kits."
        exit 1
    }

    $targetsToSign = @($AgentExe, $HelperExe) | Where-Object { Test-Path $_ }
    foreach ($exe in $targetsToSign) {
        Write-Host "Signing $exe with SHA-256..."
        if (-not [string]::IsNullOrWhiteSpace($SignThumbprint)) {
            & $SignTool sign /sha1 $SignThumbprint /fd SHA256 /tr $SignTimestampUrl /td SHA256 $exe
        } else {
            if (-not (Test-Path $SignPfxPath)) {
                Write-Error "OMNIASSET_SIGN_PFX_PATH not found: '$SignPfxPath'"
                exit 1
            }
            & $SignTool sign /f $SignPfxPath /p $SignPfxPassword /fd SHA256 /tr $SignTimestampUrl /td SHA256 $exe
        }
        if ($LASTEXITCODE -ne 0) {
            Write-Error "signtool sign failed for $exe with exit code $LASTEXITCODE."
            exit $LASTEXITCODE
        }

        & $SignTool verify /pa /q $exe
        if ($LASTEXITCODE -ne 0) {
            Write-Error "signtool verify /pa failed for $exe with exit code $LASTEXITCODE."
            exit $LASTEXITCODE
        }
        Write-Host "Verified Authenticode signature on $exe"
    }
} else {
    Write-Warning "[WARN] Unsigned build: set OMNIASSET_SIGN_CERT_THUMBPRINT or OMNIASSET_SIGN_PFX_PATH to Authenticode-sign executables."
}

# Copy lifecycle scripts into publish\win-x64\scripts so server artifact deploys stay complete
$ScriptsOutDir = Join-Path $OutputDir "scripts"
New-Item -ItemType Directory -Path $ScriptsOutDir -Force | Out-Null
foreach ($script in @("install-agent.ps1", "uninstall-agent.ps1")) {
    $srcScript = Join-Path $PSScriptRoot $script
    if (Test-Path $srcScript) {
        Copy-Item -Path $srcScript -Destination (Join-Path $ScriptsOutDir $script) -Force
    }
}

if (-not (Test-Path $AgentExe)) {
    Write-Error "Published OmniAsset.Agent.exe not found at $AgentExe"
    exit 1
}

$Bytes = [System.IO.File]::ReadAllBytes($AgentExe)
$Header = [System.Text.Encoding]::ASCII.GetString($Bytes, 0, 2)
if ($Header -ne "MZ") {
    Write-Error "Invalid PE header '$Header' in $AgentExe"
    exit 1
}

# Verify OmniAsset.WallpaperHelper.exe is WinExe (PE Subsystem == 2)
if (Test-Path $HelperExe) {
    $hBytes = [System.IO.File]::ReadAllBytes($HelperExe)
    $peOffset = [BitConverter]::ToInt32($hBytes, 0x3C)
    $subsystem = [BitConverter]::ToUInt16($hBytes, $peOffset + 24 + 68)
    if ($subsystem -ne 2) {
        Write-Error "Expected OmniAsset.WallpaperHelper.exe PE subsystem 2 (Windows GUI/WinExe), got $subsystem."
        exit 1
    }
    $hHash = (Get-FileHash $HelperExe -Algorithm SHA256).Hash
    Write-Host "Published $HelperExe ($($hBytes.Length) bytes, Subsystem=WinExe(2), SHA256=$hHash)"
}

$Hash = (Get-FileHash $AgentExe -Algorithm SHA256).Hash
Write-Host "Published $AgentExe ($($Bytes.Length) bytes, Header=$Header, SHA256=$Hash)"
