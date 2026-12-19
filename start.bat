@echo off
setlocal enabledelayedexpansion

echo ============================================================
echo   OmniAsset Local Development Launcher
echo ============================================================
echo.

set "ROOT_DIR=%~dp0"
set "API_DIR=%ROOT_DIR%backend\OmniAsset.Api"
set "INFRA_DIR=%ROOT_DIR%backend\OmniAsset.Infrastructure"
set "WEB_DIR=%ROOT_DIR%frontend\omni-asset-web"

set "PGHOST=localhost"
set "PGPORT=5432"
set "PGUSER=postgres"
set "PGPASSWORD=admin123"
set "PGDB=omniasset"

REM 1. Locate psql.exe
set "PSQL_EXE="
where psql >nul 2>&1
if %ERRORLEVEL%==0 (
    for /f "delims=" %%i in ('where psql') do set "PSQL_EXE=%%i"
) else (
    for /d %%v in ("C:\Program Files\PostgreSQL\*") do (
        if exist "%%~fv\bin\psql.exe" set "PSQL_EXE=%%~fv\bin\psql.exe"
    )
)

if "%PSQL_EXE%"=="" (
    echo [ERROR] psql.exe not found in PATH or C:\Program Files\PostgreSQL\^<version^>\bin.
    pause
    exit /b 1
)
echo [OK] Found psql: "%PSQL_EXE%"

REM 2. Verify PostgreSQL connectivity
"%PSQL_EXE%" -h %PGHOST% -p %PGPORT% -U %PGUSER% -d postgres -c "SELECT 1;" >nul 2>&1
if not %ERRORLEVEL%==0 (
    echo [ERROR] Could not connect to PostgreSQL at %PGHOST%:%PGPORT% as user '%PGUSER%'.
    echo         Ensure PostgreSQL service is running and password matches appsettings.Development.json.
    pause
    exit /b 1
)
echo [OK] PostgreSQL connection verified.

REM 3. Auto-create omniasset database if missing
set "DB_EXISTS="
for /f "usebackq delims=" %%r in (`cmd /c ""%PSQL_EXE%" -h %PGHOST% -p %PGPORT% -U %PGUSER% -d postgres -tAc "SELECT 1 FROM pg_database WHERE datname LIKE '%PGDB%';""`) do set "DB_EXISTS=%%r"
if not "%DB_EXISTS%"=="1" (
    echo [INFO] Creating database '%PGDB%'...
    "%PSQL_EXE%" -h %PGHOST% -p %PGPORT% -U %PGUSER% -d postgres -c "CREATE DATABASE %PGDB%;"
    if not %ERRORLEVEL%==0 (
        echo [ERROR] Failed to create database '%PGDB%'.
        pause
        exit /b 1
    )
    echo [OK] Database '%PGDB%' created.
) else (
    echo [OK] Database '%PGDB%' already exists.
)

REM 4. Verify Npgsql is configured
findstr /C:"UseNpgsql" "%INFRA_DIR%\DependencyInjection.cs" >nul 2>&1
if not %ERRORLEVEL%==0 (
    echo [ERROR] Npgsql UseNpgsql is not configured in DependencyInjection.cs.
    pause
    exit /b 1
)
echo [OK] EF Core Npgsql provider verified.

REM 5. Verify .NET SDK is available
set "DOTNET_EXE="
where dotnet >nul 2>&1
if %ERRORLEVEL%==0 (
    for /f "delims=" %%i in ('where dotnet') do set "DOTNET_EXE=%%i"
) else if exist "C:\Program Files\dotnet\dotnet.exe" (
    set "DOTNET_EXE=C:\Program Files\dotnet\dotnet.exe"
    set "PATH=C:\Program Files\dotnet;%PATH%"
)

if "%DOTNET_EXE%"=="" (
    echo [ERROR] .NET 10 SDK 'dotnet' was not found in PATH.
    echo         Install .NET 10 SDK from https://dotnet.microsoft.com/download and reopen terminal.
    pause
    exit /b 1
)
echo [OK] Found dotnet: "%DOTNET_EXE%"

REM 5b. Ensure win-x64 agent package is published and up-to-date
echo [INFO] Checking win-x64 Windows Agent binaries...
powershell -NoProfile -ExecutionPolicy Bypass -File "%ROOT_DIR%agent\scripts\publish-agent.ps1" -IfStale
if not %ERRORLEVEL%==0 (
    echo [WARN] Agent publish failed; agent download endpoints will return 404 until published.
)

REM 6. Install Angular dependencies if missing
if not exist "%WEB_DIR%\node_modules" (
    echo [INFO] Installing Angular dependencies...
    pushd "%WEB_DIR%"
    call npm install
    if not %ERRORLEVEL%==0 (
        popd
        echo [ERROR] npm install failed.
        pause
        exit /b 1
    )
    popd
) else (
    echo [OK] Frontend node_modules present.
)

REM 7. Launch API and Web in the same terminal (no extra CMD windows)
echo.
if "%OMNIASSET_API_URLS%"=="" set "OMNIASSET_API_URLS=http://0.0.0.0:5117"
for /f "usebackq delims=" %%i in (`powershell -NoProfile -Command "(Get-NetIPAddress -AddressFamily IPv4 | Where-Object { $_.IPAddress -ne '127.0.0.1' -and $_.IPAddress -notlike '169.254.*' -and $_.PrefixOrigin -ne 'WellKnown' } | Select-Object -First 1 -ExpandProperty IPAddress)"`) do set "LAN_IP=%%i"
echo [INFO] Starting OmniAsset API (%OMNIASSET_API_URLS%) and Web UI (http://localhost:4200)...
if not "%LAN_IP%"=="" (
    echo [INFO] LAN API URL for other PCs: http://%LAN_IP%:5117
    echo        If remote PCs cannot connect, run in elevated PowerShell:
    echo        New-NetFirewallRule -DisplayName "OmniAsset API 5117" -Direction Inbound -Protocol TCP -LocalPort 5117 -Action Allow
)
echo        Press Ctrl+C to stop.
echo.
set "ASPNETCORE_ENVIRONMENT=Development"
pushd "%API_DIR%"
start /b "" "%DOTNET_EXE%" run --launch-profile http --urls "%OMNIASSET_API_URLS%"
popd

pushd "%WEB_DIR%"
call npm start
popd
endlocal
