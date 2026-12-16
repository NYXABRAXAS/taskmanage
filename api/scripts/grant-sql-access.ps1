# One-time fix for a fresh SQL Server Express install where your Windows account cannot create databases
# ("CREATE DATABASE permission denied in database 'master'").
#
# Run in PowerShell **as Administrator** (right-click PowerShell -> Run as administrator):
#   powershell -ExecutionPolicy Bypass -File .\grant-sql-access.ps1 -Login "MYPC\myuser"
#
# It restarts SQL Server briefly in single-user maintenance mode (local administrators are sysadmin in that mode),
# grants the given Windows login the "dbcreator" role, verifies it, and restarts SQL Server normally.
# Everything it prints is also written to grant-sql-access.log next to this script.
param(
    [Parameter(Mandatory = $true)][string]$Login,          # e.g. "lokesh-pc\user"  (run `whoami` as that user to see it)
    [string]$Instance = 'SQLEXPRESS',
    [string]$Role = 'dbcreator'                            # use 'sysadmin' only if you need full control of the instance
)
$ErrorActionPreference = 'Stop'
$log = Join-Path $PSScriptRoot 'grant-sql-access.log'
Start-Transcript -Path $log -Force | Out-Null
$svc = "MSSQL`$$Instance"
$ok = $false
try {
    if ($Login -notmatch '^[\w.-]+\\[\w .-]+$') { throw "Login must look like COMPUTER\user or DOMAIN\user" }
    if ($Role -notin @('dbcreator', 'sysadmin')) { throw "Role must be dbcreator or sysadmin" }
    $id = [Security.Principal.WindowsIdentity]::GetCurrent()
    if (-not (New-Object Security.Principal.WindowsPrincipal $id).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) {
        throw "This window is not running as Administrator. Start PowerShell with 'Run as administrator'."
    }
    Write-Host "Running as $($id.Name). Restarting $svc in single-user mode..."
    Stop-Service $svc -Force
    Get-Service 'SQLTELEMETRY$*', 'SQLWriter' -ErrorAction SilentlyContinue | Where-Object Status -eq 'Running' | Stop-Service -Force -ErrorAction SilentlyContinue
    & net start $svc /mSQLCMD
    if ($LASTEXITCODE -ne 0) { throw "Could not start $svc in single-user mode (net start exit code $LASTEXITCODE)" }

    $cs = "Server=.\$Instance;Database=master;Integrated Security=True;TrustServerCertificate=True;Application Name=SQLCMD;Pooling=False;Connect Timeout=5"
    $c = $null
    for ($i = 1; $i -le 12 -and -not $c; $i++) {
        try { $c = New-Object System.Data.SqlClient.SqlConnection $cs; $c.Open() }
        catch { Write-Host "  waiting for SQL Server ($i/12): $($_.Exception.Message)"; $c = $null; Start-Sleep -Seconds 5 }
    }
    if (-not $c) { throw "Could not connect to SQL Server in single-user mode" }
    $cmd = $c.CreateCommand()
    $cmd.CommandText = "IF SUSER_ID(N'$Login') IS NULL CREATE LOGIN [$Login] FROM WINDOWS; ALTER SERVER ROLE [$Role] ADD MEMBER [$Login]; " +
                       "SELECT COUNT(*) FROM sys.server_role_members m JOIN sys.server_principals p ON p.principal_id = m.member_principal_id " +
                       "JOIN sys.server_principals r ON r.principal_id = m.role_principal_id WHERE p.name = N'$Login' AND r.name = N'$Role'"
    $n = $cmd.ExecuteScalar()
    $c.Close()
    if ($n -ne 1) { throw "Role membership could not be verified" }
    $ok = $true
}
catch { Write-Host "FAILED: $($_.Exception.Message)" -ForegroundColor Red }
finally {
    Write-Host "Restarting $svc normally..."
    try { Stop-Service $svc -Force -ErrorAction SilentlyContinue; Start-Service $svc } catch { Write-Host "Restart failed: $($_.Exception.Message)" -ForegroundColor Red }
    Get-Service 'SQLTELEMETRY$*', 'SQLWriter' -ErrorAction SilentlyContinue | Where-Object StartType -eq 'Automatic' | Start-Service -ErrorAction SilentlyContinue
    if ($ok) { Write-Host "SUCCESS: granted $Role to $Login (verified)." -ForegroundColor Green }
    Stop-Transcript | Out-Null
}
