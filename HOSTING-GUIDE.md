# ProHorizon Task Portal: Hosting Guide (Windows Server + IIS + SQL Server)

This guide puts the portal on the company server. The portal is a single ASP.NET Core application: the React screens are already built into it. It needs one SQL Server database.

## Requirements

| Item | Version |
|---|---|
| Windows Server | 2016 or later (Windows 10/11 also works for a small internal install) |
| IIS | with the **ASP.NET Core 10 Hosting Bundle** installed: https://dotnet.microsoft.com/download/dotnet/10.0 → "Hosting Bundle". Run `iisreset` after installing. |
| SQL Server | 2016 or later, any edition (Express is fine for this team size) |
| To build the package | **.NET 10 SDK** on any PC (not needed on the server itself) |

---

## Step 1: Build the package

On a PC with the .NET 10 SDK, inside the project folder:
```powershell
cd api
dotnet publish -c Release -o ..\publish
```
The `publish` folder contains everything the server needs: the app, `wwwroot` (the web pages), and the `web.config` that IIS uses. Copy it to the server, e.g. `D:\Sites\ProHorizonTasks`.

## Step 2: Create the database

Use one of these two options.

**Option A – let the app create it (simplest).** The app creates the `ProHorizonTasks` database and all its tables on first start. Its login must be allowed to do that. Give the IIS application pool identity, or the SQL login you use, the `dbcreator` server role for the first start. Afterwards, `db_owner` on `ProHorizonTasks` is enough.

**Option B – a DBA creates it.**
1. Create an empty database `ProHorizonTasks`.
2. Run `database/ProHorizonTasks-schema.sql` in SSMS. It creates all 24 tables and is safe to run again.
3. Give the app's login `db_datareader`, `db_datawriter` and `EXECUTE` on the database. Also give it `db_ddladmin` if future versions should be able to apply schema updates automatically.

Recommended: create a dedicated SQL login for the app.
```sql
CREATE LOGIN prohorizon_app WITH PASSWORD = '<strong password>';
USE ProHorizonTasks;
CREATE USER prohorizon_app FOR LOGIN prohorizon_app;
ALTER ROLE db_owner ADD MEMBER prohorizon_app;
```

## Step 3: Configure

Edit `appsettings.json` in the publish folder. You can also set the same values as environment variables in IIS (Configuration Editor → `system.webServer/aspNetCore` → `environmentVariables`), using `__` in place of `:`, e.g. `Auth__JwtSecret`. Environment variables keep secrets out of the file.

| Setting | Value |
|---|---|
| `ConnectionStrings:Default` | e.g. `Server=SQLSERVER01;Database=ProHorizonTasks;User Id=prohorizon_app;Password=...;TrustServerCertificate=True` |
| `Auth:JwtSecret` | **required**: a random string of 64 or more characters. Generate one with `[Convert]::ToHexString((1..48 \| % { Get-Random -Max 256 }) -as [byte[]])` in PowerShell. Keep it secret; changing it signs everyone out. |
| `Auth:CookieSecure` | `true` once the site runs on HTTPS (recommended) |
| `Auth:SessionHours` | `10` (session length; it renews automatically while in use) |
| `App:ClientOrigin` | the **exact** address users open, e.g. `https://tasks.prohorizon.in`. Separate several addresses with commas. |
| `App:UploadDir` / `App:LogDir` | where attachments and error logs are stored (default `uploads` / `logs` inside the site folder) |
| `App:MaxUploadMb` | maximum size per attachment (default 15) |
| `Seed:Password` | first password for the default accounts (default `Prohorizon@2026`; users must change it at first login) |
| `Urls` | **remove this line** when hosting in IIS. IIS decides the address. It is only used by `dotnet run`. |

## Step 4: Create the IIS site

1. IIS Manager → **Application Pools** → Add: name `ProHorizonTasks`, .NET CLR version **No Managed Code**.
2. Open the pool's **Advanced Settings**:
   - Set **Start Mode** to `AlwaysRunning`, so the background reminders keep working.
   - Set **Idle Time-out** to `0`.
3. **Sites** → Add Website:
   - Physical path: `D:\Sites\ProHorizonTasks`.
   - Application pool: `ProHorizonTasks`.
   - Binding: your host name, e.g. `tasks.prohorizon.in`.
4. Give the app pool identity (`IIS AppPool\ProHorizonTasks`) **Modify** rights on the site's `uploads` and `logs` folders.
5. If you use Windows authentication to SQL Server instead of a SQL login, add `IIS AppPool\ProHorizonTasks` as a login in SQL Server (see Step 2).
6. Open the site. The first request creates the database tables and the default accounts.

## Step 5: Load the historical tasks

Choose one:
- Sign in as `superadmin` → **Excel Import** → upload `Developer_Task_Report.xlsx` → check the name mapping → **Import**.
- Or, from a PC with the SDK that can reach the database (same `appsettings.json` connection string):
  ```powershell
  cd api
  dotnet run -- import "C:\path\Developer_Task_Report.xlsx" superadmin
  ```

## Step 6: Domain and HTTPS (recommended)

1. Create a DNS **A record** for the subdomain (e.g. `tasks.prohorizon.in`) pointing to the server's IP. For an intranet-only portal, add it in the internal DNS instead.
2. Install a certificate. Use the company's wildcard certificate, or a free Let's Encrypt certificate via **win-acme** (https://www.win-acme.com).
3. Add an **https** binding on port 443 with that certificate. Optionally redirect http to https with the IIS URL Rewrite module.
4. Set `Auth:CookieSecure` to `true` and `App:ClientOrigin` to `https://tasks.prohorizon.in`, then recycle the app pool.

## Step 7: Before handing over to users (important)

- Sign in as `superadmin` and change its password. Ask every user to sign in once and set their own password; the portal forces this.
- Check **Settings**: company name, working days, holidays, daily summary time, stale-update days.
- Check **User Management**: emails, managers, roles. Deactivate anyone who shouldn't have access.
- Delete `appsettings.Development.json` from the server if it is there.

## Step 8: Backups

- **Database.** Schedule a nightly full backup:
  - **SQL Server Agent:** use it if you have Standard edition.
  - **Express:** use a Windows Task Scheduler job that runs
    ```powershell
    sqlcmd -S .\SQLEXPRESS -E -Q "BACKUP DATABASE ProHorizonTasks TO DISK='D:\Backups\ProHorizonTasks.bak' WITH INIT"
    ```
- **Attachments.** Back up the `uploads` folder together with the database.

## Updating to a new version

1. Run `dotnet publish -c Release -o ..\publish` again.
2. Stop the app pool, then copy the new files over the old ones. Keep your `appsettings.json`, `uploads` and `logs`.
3. Start the app pool. Database schema changes are applied automatically on start.

## Troubleshooting

| Symptom | Check |
|---|---|
| HTTP 500.19 / 500.30 | The ASP.NET Core 10 Hosting Bundle is missing (install it, then run `iisreset`). Or the app failed to start: look at `logs\` and the Windows Event Viewer → Application. |
| "Could not connect to / migrate the database" | The connection string or SQL permissions (Step 2). Make sure the SQL Server service and TCP/IP are enabled (SQL Server Configuration Manager). |
| Everyone is signed out after a restart | `Auth:JwtSecret` is not set or is changing. Set a fixed value. |
| POST requests fail with "Cross-site request blocked" | `App:ClientOrigin` doesn't match the address in the browser exactly (http vs https, host name, port). |
| Reminders and overdue notifications stop at night | Set the app pool to Start Mode `AlwaysRunning` and Idle Time-out `0` (Step 4). |
| Uploads fail | The app pool identity needs Modify rights on `uploads`; also check `App:MaxUploadMb`. |
| Errors in the UI ("Something went wrong") | Read `logs\error.log`: every server error is written there with the request path and user id. |
