<#
  ProHorizon Task Portal - one-step IIS install / update.

  Run on the web server in PowerShell **as Administrator**, from the folder that contains this script:

    .\install-iis.ps1 -HostName tasks.prohorizon.in
    .\install-iis.ps1 -HostName tasks.prohorizon.in -ConnectionString "Server=SQL01;Database=ProHorizonTasks;User Id=prohorizon_app;Password=...;TrustServerCertificate=True"
    .\install-iis.ps1 -HostName tasks.prohorizon.in -CertThumbprint 1A2B3C...   # also adds the https binding

  What it does:
    1. checks IIS and the ASP.NET Core Hosting Bundle are installed
    2. copies .\site to -SitePath (on an update it keeps appsettings.json and App_Data: uploads, logs, session key)
    3. writes the connection string into appsettings.json (only when -ConnectionString is given)
    4. creates/updates the app pool (No Managed Code, AlwaysRunning, no idle time-out) and the site with the host-name binding
    5. gives the app pool Modify rights on App_Data
    6. for a Windows-authentication connection string, tries to add the app pool as a SQL Server login with dbcreator
    7. starts the site and calls /api/health
#>
param(
    [Parameter(Mandatory = $true)][string]$HostName,
    [string]$SitePath = 'C:\inetpub\ProHorizonTasks',
    [string]$SiteName = 'ProHorizonTasks',
    [string]$ConnectionString = '',
    [int]$HttpPort = 80,
    [string]$CertThumbprint = ''
)
$ErrorActionPreference = 'Stop'
function Step($m) { Write-Host "`n==> $m" -ForegroundColor Cyan }
function Ok($m) { Write-Host "    $m" -ForegroundColor Green }
function Warn($m) { Write-Host "    WARNING: $m" -ForegroundColor Yellow }

$principal = New-Object Security.Principal.WindowsPrincipal([Security.Principal.WindowsIdentity]::GetCurrent())
if (-not $principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) { throw 'Run this script in PowerShell started with "Run as administrator".' }
if ($HostName -notmatch '^[A-Za-z0-9.-]+$') { throw "HostName must be a plain host name such as tasks.prohorizon.in (no http://, no path)." }
$source = Join-Path $PSScriptRoot 'site'
if (-not (Test-Path (Join-Path $source 'ProHorizon.TaskPortal.dll'))) { throw "The 'site' folder was not found next to this script ($source)." }

# ---------------------------------------------------------------- 1. prerequisites
Step 'Checking IIS and the ASP.NET Core Hosting Bundle'
if (-not (Get-Service W3SVC -ErrorAction SilentlyContinue)) {
    throw "IIS is not installed. Windows Server: Install-WindowsFeature Web-Server -IncludeManagementTools   |   Windows 10/11: Enable-WindowsOptionalFeature -Online -FeatureName IIS-WebServerRole,IIS-WebServer,IIS-ManagementConsole -All"
}
Import-Module WebAdministration
if (-not (Test-Path "$env:windir\System32\inetsrv\aspnetcorev2.dll")) {
    throw "The ASP.NET Core Hosting Bundle is not installed. Download 'Hosting Bundle' for .NET 10 from https://dotnet.microsoft.com/download/dotnet/10.0, install it, run iisreset, then run this script again."
}
$runtimes = & dotnet --list-runtimes 2>$null
if (-not ($runtimes -match 'Microsoft\.AspNetCore\.App 10\.')) { throw "ASP.NET Core 10 runtime not found (dotnet --list-runtimes). Install the .NET 10 Hosting Bundle, run iisreset, then run this script again." }
Ok 'IIS and ASP.NET Core 10 are installed'

# ---------------------------------------------------------------- 2. copy files
Step "Copying the portal to $SitePath"
$update = Test-Path (Join-Path $SitePath 'ProHorizon.TaskPortal.dll')
if ($update -and (Get-Website -Name $SiteName -ErrorAction SilentlyContinue)) {
    Stop-Website -Name $SiteName -ErrorAction SilentlyContinue
    if (Test-Path "IIS:\AppPools\$SiteName") { Stop-WebAppPool -Name $SiteName -ErrorAction SilentlyContinue }
    Start-Sleep -Seconds 3
}
New-Item -ItemType Directory -Force -Path $SitePath | Out-Null
$keep = @()
if ($update -and (Test-Path (Join-Path $SitePath 'appsettings.json'))) { $keep += 'appsettings.json' }
Get-ChildItem $source -Force | Where-Object { $keep -notcontains $_.Name } | ForEach-Object {
    Copy-Item $_.FullName -Destination $SitePath -Recurse -Force
}
New-Item -ItemType Directory -Force -Path (Join-Path $SitePath 'App_Data\logs'), (Join-Path $SitePath 'App_Data\uploads') | Out-Null
if ($update) { Ok 'Updated the application files (kept appsettings.json and App_Data)' } else { Ok 'Files copied' }

# ---------------------------------------------------------------- 3. configuration
$settingsFile = Join-Path $SitePath 'appsettings.json'
if ($ConnectionString) {
    Step 'Writing the connection string to appsettings.json'
    $json = Get-Content $settingsFile -Raw | ConvertFrom-Json
    $json.ConnectionStrings.Default = $ConnectionString
    $json | ConvertTo-Json -Depth 10 | Set-Content -Path $settingsFile -Encoding UTF8
    Ok 'Connection string saved'
}
$conn = (Get-Content $settingsFile -Raw | ConvertFrom-Json).ConnectionStrings.Default

# ---------------------------------------------------------------- 4. app pool + site
Step "Creating the IIS application pool and site '$SiteName' for $HostName"
if (-not (Test-Path "IIS:\AppPools\$SiteName")) { New-WebAppPool -Name $SiteName | Out-Null }
$pool = "IIS:\AppPools\$SiteName"
Set-ItemProperty $pool -Name managedRuntimeVersion -Value ''
Set-ItemProperty $pool -Name startMode -Value 'AlwaysRunning'
Set-ItemProperty $pool -Name processModel.idleTimeout -Value ([TimeSpan]::Zero)
Set-ItemProperty $pool -Name processModel.loadUserProfile -Value $true
Set-ItemProperty $pool -Name recycling.periodicRestart.time -Value ([TimeSpan]::Zero)

if (-not (Get-Website -Name $SiteName -ErrorAction SilentlyContinue)) {
    New-Website -Name $SiteName -PhysicalPath $SitePath -ApplicationPool $SiteName -HostHeader $HostName -Port $HttpPort | Out-Null
} else {
    Set-ItemProperty "IIS:\Sites\$SiteName" -Name physicalPath -Value $SitePath
    Set-ItemProperty "IIS:\Sites\$SiteName" -Name applicationPool -Value $SiteName
    if (-not (Get-WebBinding -Name $SiteName -Protocol http -HostHeader $HostName -Port $HttpPort)) { New-WebBinding -Name $SiteName -Protocol http -HostHeader $HostName -Port $HttpPort }
}
Set-ItemProperty "IIS:\Sites\$SiteName" -Name applicationDefaults.preloadEnabled -Value $true
if ($CertThumbprint) {
    $thumb = $CertThumbprint -replace '\s', ''
    if (-not (Test-Path "Cert:\LocalMachine\My\$thumb")) { throw "Certificate $thumb not found in LocalMachine\My." }
    if (-not (Get-WebBinding -Name $SiteName -Protocol https -HostHeader $HostName -Port 443)) { New-WebBinding -Name $SiteName -Protocol https -HostHeader $HostName -Port 443 -SslFlags 1 }
    (Get-WebBinding -Name $SiteName -Protocol https -HostHeader $HostName -Port 443).AddSslCertificate($thumb, 'My')
    Ok "https binding added for $HostName"
}
Ok "Site bound to http://$HostName$(if ($HttpPort -ne 80) { ":$HttpPort" })"

# ---------------------------------------------------------------- 5. folder rights
Step 'Granting the app pool Modify rights on App_Data'
$identity = "IIS AppPool\$SiteName"
& icacls (Join-Path $SitePath 'App_Data') /grant "${identity}:(OI)(CI)M" /T /Q | Out-Null
& icacls $SitePath /grant "${identity}:(OI)(CI)RX" /Q | Out-Null
Ok "$identity can read the site and write App_Data"

# ---------------------------------------------------------------- 6. SQL login for Windows authentication
if ($conn -match '(?i)(Trusted_Connection|Integrated Security)\s*=\s*(True|SSPI|Yes)') {
    Step 'Connection uses Windows authentication: adding the app pool as a SQL Server login'
    $server = if ($conn -match '(?i)(?:Server|Data Source)\s*=\s*([^;]+)') { $Matches[1] } else { '.' }
    $sqlLogin = if ($server -match '^(\.|localhost|\(local\))(\\|$)' -or $server -like "$env:COMPUTERNAME*") { "IIS APPPOOL\$SiteName" } else { "$env:USERDOMAIN\$env:COMPUTERNAME`$" }
    try {
        $c = New-Object System.Data.SqlClient.SqlConnection "Server=$server;Database=master;Integrated Security=True;TrustServerCertificate=True"
        $c.Open(); $cmd = $c.CreateCommand()
        $cmd.CommandText = "IF SUSER_ID(N'$sqlLogin') IS NULL CREATE LOGIN [$sqlLogin] FROM WINDOWS; ALTER SERVER ROLE [dbcreator] ADD MEMBER [$sqlLogin];" +
                           "IF DB_ID('ProHorizonTasks') IS NOT NULL EXEC('USE [ProHorizonTasks]; IF USER_ID(N''$sqlLogin'') IS NULL CREATE USER [$sqlLogin] FOR LOGIN [$sqlLogin]; ALTER ROLE db_owner ADD MEMBER [$sqlLogin];')"
        [void]$cmd.ExecuteNonQuery(); $c.Close()
        Ok "SQL Server login [$sqlLogin] can create and use the ProHorizonTasks database"
    } catch {
        Warn "Could not configure the SQL login automatically: $($_.Exception.Message)"
        Warn "Ask the DBA to run:  CREATE LOGIN [$sqlLogin] FROM WINDOWS; ALTER SERVER ROLE dbcreator ADD MEMBER [$sqlLogin];"
        Warn "or use a SQL login in the connection string (see DEPLOY.md, step 2)."
    }
}

# ---------------------------------------------------------------- 7. start + health check
Step 'Starting the site'
Start-WebAppPool -Name $SiteName -ErrorAction SilentlyContinue
Start-Website -Name $SiteName
$healthy = $false
for ($i = 1; $i -le 30 -and -not $healthy; $i++) {
    try {
        $r = Invoke-WebRequest -Uri "http://127.0.0.1:$HttpPort/api/health" -Headers @{ Host = $HostName } -UseBasicParsing -TimeoutSec 20
        if ($r.StatusCode -eq 200) { $healthy = $true; Ok "Health check: $($r.Content)" }
    } catch { Start-Sleep -Seconds 3 }
}
if (-not $healthy) {
    Warn 'The portal did not answer /api/health. Check:'
    Warn "  $SitePath\App_Data\logs\  (stdout_*.log and error.log)  and  Event Viewer > Windows Logs > Application"
    exit 1
}
Write-Host "`nDONE. Open http://$HostName  (sign in as superadmin; first password: Prohorizon@2026 unless Seed:Password was set)." -ForegroundColor Green
Write-Host "Make sure DNS for $HostName points to this server. Add HTTPS with -CertThumbprint (see DEPLOY.md, step 5)." -ForegroundColor Green
