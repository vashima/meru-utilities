# ---------------------------------------------------------------------------
# Atlassian Admin Portal - Windows Service install script
# Run in an elevated PowerShell on the Windows Server VM.
# Review before running; adjust the variables below to your environment.
# ---------------------------------------------------------------------------
param(
    [string]$ServiceName = "AtlassianAdminPortal",
    [string]$DisplayName = "Atlassian Admin Portal",
    [string]$InstallDir  = "C:\Services\AtlassianAdminPortal",
    [string]$SourceDir   = "",        # path to the 'publish' folder you built; empty = publish now from repo
    [int]$HttpPort       = 8080
)

$ErrorActionPreference = "Stop"

# 1) Build (self-contained: the VM needs NO .NET runtime installed) ----------
if ([string]::IsNullOrWhiteSpace($SourceDir)) {
    $repoRoot = Split-Path -Parent $PSScriptRoot
    $project  = Join-Path $repoRoot "src\AtlassianAdminPortal\AtlassianAdminPortal.csproj"
    $SourceDir = Join-Path $repoRoot "publish"
    Write-Host "Publishing $project -> $SourceDir" -ForegroundColor Cyan
    dotnet publish $project -c Release -r win-x64 --self-contained true -o $SourceDir
    if ($LASTEXITCODE -ne 0) { throw "dotnet publish failed." }
}

# 2) Stop existing service if present ----------------------------------------
$existing = Get-Service -Name $ServiceName -ErrorAction SilentlyContinue
if ($existing) {
    Write-Host "Stopping existing service..." -ForegroundColor Cyan
    Stop-Service $ServiceName -Force -ErrorAction SilentlyContinue
    Start-Sleep -Seconds 2
}

# 3) Copy binaries -------------------------------------------------------------
Write-Host "Copying to $InstallDir" -ForegroundColor Cyan
New-Item -ItemType Directory -Force -Path $InstallDir | Out-Null
Copy-Item "$SourceDir\*" $InstallDir -Recurse -Force

# Keep secrets out of the repo: appsettings.Production.json lives ONLY on the VM.
$prodConfig = Join-Path $InstallDir "appsettings.Production.json"
if (-not (Test-Path $prodConfig)) {
    Write-Host "NOTE: create $prodConfig with your Atlassian settings (see docs\DEPLOYMENT.md)." -ForegroundColor Yellow
}

# 4) Data Protection key folder (cookie encryption survives restarts) ---------
$keysDir = "C:\ProgramData\AtlassianAdminPortal\keys"
New-Item -ItemType Directory -Force -Path $keysDir | Out-Null

# 5) Create / update the service ----------------------------------------------
$exePath = Join-Path $InstallDir "AtlassianAdminPortal.exe"
if (-not (Test-Path $exePath)) { throw "Executable not found: $exePath" }

if ($existing) {
    sc.exe config $ServiceName binPath= "`"$exePath`"" start= auto | Out-Null
} else {
    New-Service -Name $ServiceName `
                -BinaryPathName "`"$exePath`"" `
                -DisplayName $DisplayName `
                -Description "Intermediate Atlassian admin portal (tokens, admins, sandboxes, Jira requests)." `
                -StartupType Automatic | Out-Null
}

# Restart automatically on failure.
sc.exe failure $ServiceName reset= 86400 actions= restart/5000/restart/15000/restart/60000 | Out-Null

# 6) Firewall rule --------------------------------------------------------------
$ruleName = "$ServiceName HTTP $HttpPort"
if (-not (Get-NetFirewallRule -DisplayName $ruleName -ErrorAction SilentlyContinue)) {
    New-NetFirewallRule -DisplayName $ruleName -Direction Inbound -Action Allow `
                        -Protocol TCP -LocalPort $HttpPort | Out-Null
    Write-Host "Firewall rule added for TCP $HttpPort." -ForegroundColor Cyan
}

# 7) Start ----------------------------------------------------------------------
Start-Service $ServiceName
Write-Host "Service '$ServiceName' is running. Browse to http://<this-server>:$HttpPort/" -ForegroundColor Green
Write-Host "Health check: http://<this-server>:$HttpPort/healthz"
