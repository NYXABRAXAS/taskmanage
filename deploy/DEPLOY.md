# ProHorizon Task Portal – Deploy on a subdomain (IIS + SQL Server)

This package is **ready to host**: it is already compiled, and the web pages are built in. You don't need source code, Node.js or the .NET SDK on the server.

```
ProHorizon-Task-Portal-Hosting/
├── site/                       the website: IIS points here (copied to C:\inetpub\ProHorizonTasks by the script)
├── install-iis.ps1             one-command install / update for IIS
├── database/
│   ├── ProHorizonTasks-schema.sql   optional: full schema, if a DBA wants to create the tables by hand
│   └── create-app-login.sql         optional: a dedicated SQL login for the portal
└── DEPLOY.md                   this file
```

Example subdomain used below: **tasks.prohorizon.in**. Replace it with yours.

---

## Step 1 – Server prerequisites (one time)

| Needed | How |
|---|---|
| Windows Server 2016+ with **IIS** | Server Manager → Add Roles → *Web Server (IIS)*, or in PowerShell: `Install-WindowsFeature Web-Server -IncludeManagementTools` |
| **ASP.NET Core 10 Hosting Bundle** | https://dotnet.microsoft.com/download/dotnet/10.0 → *ASP.NET Core Runtime 10.x* → **Hosting Bundle** (Windows). Install it, then run `iisreset`. |
| **SQL Server** 2016 or later | Any edition. It can be on the same server (e.g. SQL Server Express `.\SQLEXPRESS`) or a separate database server. |
| **DNS** | An **A record** `tasks` → the web server's public IP (or internal IP for intranet use). |

## Step 2 – Choose the database connection

The portal **creates its database (`ProHorizonTasks`) and all tables automatically** on first start. It also adds the master data and the user accounts. You only need to decide how it signs in to SQL Server:

**A. SQL Server on the same machine, Windows authentication (simplest).** Don't pass a connection string. The default is `Server=.\SQLEXPRESS;Database=ProHorizonTasks;Trusted_Connection=True;TrustServerCertificate=True`. If your instance isn't `SQLEXPRESS`, pass `-ConnectionString "Server=localhost;Database=ProHorizonTasks;Trusted_Connection=True;TrustServerCertificate=True"`. The install script grants the IIS app pool access to SQL Server automatically, if the person running it is a SQL Server administrator.

**B. SQL login (any server, recommended for a separate DB server).** Run `database/create-app-login.sql` in SSMS (set a strong password first), then pass:
```
-ConnectionString "Server=SQLSERVERNAME;Database=ProHorizonTasks;User Id=prohorizon_app;Password=YOUR_PASSWORD;TrustServerCertificate=True"
```

## Step 3 – Install (one command)

1. Copy and extract this zip on the web server, e.g. to `C:\Deploy\ProHorizon-Task-Portal-Hosting`.
2. Open **PowerShell as Administrator** in that folder and run:

```powershell
Set-ExecutionPolicy -Scope Process Bypass -Force
.\install-iis.ps1 -HostName tasks.prohorizon.in
```
(If you chose option B in step 2, add `-ConnectionString "..."` to the command.)

The script:
- checks that IIS and .NET 10 are installed
- copies `site\` to `C:\inetpub\ProHorizonTasks`
- creates the IIS app pool and site, and binds `tasks.prohorizon.in` to it
- sets folder permissions and the SQL access
- starts the site and checks that it answers

It ends with **DONE. Open http://tasks.prohorizon.in**.

## Step 4 – First sign-in and loading the tasks

1. Open **http://tasks.prohorizon.in** and sign in as **`superadmin`** / **`Prohorizon@2026`**. You'll be asked to set a new password.
2. Load the historical tasks: menu **Excel Import** → upload `Developer_Task_Report.xlsx` → check the name mapping → **Import**.
3. Users `ganesh`, `mayank`, `faiz`, `raja`, `shiv`, `preeti`, `zia`, `lokesh` and `simarjeet` sign in with `Prohorizon@2026`, and each is asked to set their own password.
4. Check **Settings**: company name, holidays, working days and the daily summary time.

## Step 5 – HTTPS (strongly recommended)

1. Get a certificate for `tasks.prohorizon.in`. Use the company wildcard certificate, or a free Let's Encrypt one with **win-acme** (https://www.win-acme.com), which can also add the IIS binding and auto-renew.
2. Import it into *Local Computer → Personal* and copy its **thumbprint**. Then run:
```powershell
.\install-iis.ps1 -HostName tasks.prohorizon.in -CertThumbprint <THUMBPRINT>
```
Sign-in cookies are marked *Secure* automatically when the site is opened over https.

---

## Updating to a new version later

Extract the new hosting zip and run the **same command** again (step 3). The script keeps the server's `appsettings.json` and the `App_Data` folder, which holds attachments, logs and the session key. Database changes are applied automatically when the site starts.

## Where things are on the server

| Path (under `C:\inetpub\ProHorizonTasks`) | Contents |
|---|---|
| `appsettings.json` | connection string and settings |
| `App_Data\uploads\` | task attachments: **back this up** together with the database |
| `App_Data\logs\` | `error.log` (application errors) and `stdout_*.log` (startup problems) |
| `App_Data\session.key` | sign-in key, created automatically. Deleting it signs everyone out. |

## Backups

Schedule a nightly database backup:
- **SQL Server Agent:** use a maintenance plan if you have it.
- **Express:** use a Windows Task Scheduler job that runs
  ```powershell
  sqlcmd -S .\SQLEXPRESS -E -Q "BACKUP DATABASE ProHorizonTasks TO DISK='D:\Backups\ProHorizonTasks.bak' WITH INIT"
  ```

Also copy `App_Data\uploads` to the backup location.

## Troubleshooting

| Problem | Fix |
|---|---|
| Script stops: "Hosting Bundle is not installed" | Install the .NET 10 Hosting Bundle (step 1), run `iisreset`, then run the script again. |
| Browser shows **HTTP Error 500.30 / 500.19** | Read `App_Data\logs\stdout_*.log` and Event Viewer → Windows Logs → Application. Usually it's the connection string or SQL permissions. |
| `Could not connect to / migrate the database` in the log | Check the connection string in `appsettings.json`. Also check that SQL Server allows the login and that TCP/IP is enabled (SQL Server Configuration Manager → Protocols). After fixing, recycle the app pool. |
| `CREATE DATABASE permission denied` | Give the login `dbcreator`, or have the DBA create an empty `ProHorizonTasks` database and make the login `db_owner`. |
| Site doesn't open from other PCs | Check the DNS record, Windows Firewall (allow ports 80 and 443) and the IIS binding host name. |
| "Cross-site request blocked" | Open the portal only at its own address. If another address must call it, add that address to `App:ClientOrigin` in `appsettings.json`. |
| Reminders and overdue alerts stop | The script sets the app pool to *AlwaysRunning* with no idle time-out. Make sure nobody changed that. |
| Uploads fail | Attachment limit is 15 MB per file, set by `App:MaxUploadMb`. The app pool needs Modify rights on `App_Data` (the script sets this). |
