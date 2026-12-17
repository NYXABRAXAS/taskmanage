# ProHorizon Internal Task Management & Productivity Portal

Internal web portal for ProHorizon Digitech Pvt Ltd that replaces the month-wise Excel task tracker. It covers:
- task assignment, daily work updates, time tracking and approvals
- activity-based daily reports, with a WhatsApp-ready message
- monthly, weekly, employee, project and delay reports, with Excel, CSV and PDF exports
- audit logs and the historical Excel import

| Layer | Technology |
|---|---|
| Database | **Microsoft SQL Server** 2016 or later (Express, Standard or Enterprise), accessed through Entity Framework Core 10 |
| API | **ASP.NET Core (.NET 10)** minimal APIs, with JWT in an httpOnly cookie. ClosedXML builds the Excel files, PDFsharp 6.2 (MIT licence) builds the PDFs, and a hosted background scheduler runs the timed jobs |
| Web | React 19 + TypeScript + Vite + Tailwind CSS v4 (pre-built into `api/wwwroot` and served by the ASP.NET Core app) |

**Hosting options:**
- **Render (free) + Azure SQL (free):** follow [RENDER-AZURE-GUIDE.md](RENDER-AZURE-GUIDE.md).
- **Company Windows server with IIS:** follow [HOSTING-GUIDE.md](HOSTING-GUIDE.md) and `deploy/`.

The website and the API run as **one application on one port**. You don't need Node.js to run or host the portal; Node is only needed if you want to change the React screens.

```
ProHorizon-Task-Portal/
├── api/                    ASP.NET Core application (this is what you run / publish)
│   ├── Program.cs          startup, security middleware, routes
│   ├── Data/               EF Core entities, DbContext, Migrations/
│   ├── Endpoints/          REST endpoints (auth, users, tasks, updates, time, reports, import…)
│   ├── Services/           business logic, reports, Excel/PDF export, Excel import, scheduler, seed data
│   ├── Infrastructure/     auth/session, permissions, validation, audit, uploads, dates (IST)
│   ├── wwwroot/            built React app (ready to serve)
│   ├── scripts/            grant-sql-access.ps1 (one-time SQL Server permission fix)
│   └── appsettings.json    configuration (connection string, security, app settings)
├── client/                 React source (only needed to change the UI)
├── database/               ProHorizonTasks-schema.sql: full schema script for a DBA (optional)
├── HOSTING-GUIDE.md        production hosting on Windows Server + IIS + SQL Server
└── start-portal.cmd        double-click to run locally
```

---

## 1. Run on localhost (developer PC)

### Prerequisites
1. **.NET 10 SDK**: https://dotnet.microsoft.com/download/dotnet/10.0 (check with `dotnet --version`).
2. **SQL Server**. Any edition works; the free **SQL Server 2022 Express** is fine:
   ```powershell
   winget install Microsoft.SQLServer.2022.Express
   ```
   Express installs as the instance `.\SQLEXPRESS`, which is what `api/appsettings.json` expects.

### Step 1 – Point the app at your SQL Server
Open `api/appsettings.json` and check `ConnectionStrings:Default`:

| Your SQL Server | Connection string |
|---|---|
| Express on this PC, Windows login (default) | `Server=.\SQLEXPRESS;Database=ProHorizonTasks;Trusted_Connection=True;TrustServerCertificate=True` |
| Full SQL Server on this PC | `Server=localhost;Database=ProHorizonTasks;Trusted_Connection=True;TrustServerCertificate=True` |
| SQL login (user name + password) | `Server=MYSERVER;Database=ProHorizonTasks;User Id=prohorizon_app;Password=...;TrustServerCertificate=True` |

The app **creates the database and all tables by itself** on first start, so you don't have to run any SQL.

> **"CREATE DATABASE permission denied in database 'master'"?** A fresh SQL Server Express install often gives a standard Windows user no rights. Run this once in PowerShell. Windows will ask for an administrator password. Replace `PCNAME\username` with the output of `whoami`.
> ```powershell
> Start-Process powershell -Verb RunAs -ArgumentList '-ExecutionPolicy Bypass -NoExit -File "<full path>\api\scripts\grant-sql-access.ps1" -Login "PCNAME\username"'
> ```
> Wait for **SUCCESS: granted dbcreator…**. Alternatively, ask whoever manages SQL Server to create an empty database `ProHorizonTasks` and make your login `db_owner` of it.

### Step 2 – Start the portal
Double-click **`start-portal.cmd`**, or run:
```powershell
cd api
dotnet run
```
The portal is running once you see `Now listening on: http://localhost:4000`. Open **http://localhost:4000** in your browser. Keep the window open; press **Ctrl + C** to stop.

On the first start the app:
1. Creates the `ProHorizonTasks` database and its 24 tables.
2. Adds the master data: statuses, departments, projects, categories, 2026 holidays and templates.
3. Creates the 10 user accounts.

### Step 3 (optional) – Load the historical Excel tracker
```powershell
cd api
dotnet run -- import "C:\path\to\Developer_Task_Report.xlsx" superadmin
```
It prints how each developer name was matched to a user, then reports `Imported N tasks…`. Running it again skips tasks that are already imported. You can also import from the web UI: **Excel Import** (Super Admin), where you can preview and map names before committing.

### Default accounts
All accounts start with the password **`Prohorizon@2026`**, and every user is asked to change it at first login.

| Username | Name | Role |
|---|---|---|
| `superadmin` | Portal Administrator | Super Admin |
| `ganesh` | Ganesh | Admin (manager of the team) |
| `mayank`, `faiz`, `raja`, `shiv`, `preeti`, `zia`, `lokesh`, `simarjeet` | developers | Employee |

### Troubleshooting

| Symptom | Fix |
|---|---|
| `Could not connect to / migrate the database` | Check that the SQL Server service is running (`Get-Service MSSQL*`) and that the connection string matches your instance name. |
| `CREATE DATABASE permission denied` | See Step 1 (grant-sql-access.ps1). |
| `Failed to bind to address http://localhost:4000` | Something else is using port 4000. Close it, or change `"Urls"` in `api/appsettings.json`. |
| Pages take ~25 seconds on a very busy PC | SQL Server is short of RAM. Close some programs, or ask a DBA to set *min server memory* to 512 MB. |
| Login says "Too many login attempts" | Wait 15 minutes (brute-force protection: 20 attempts per 15 min per IP). |

### Changing the React UI (optional, needs Node.js 20+)
```powershell
cd client
npm install
npm run dev          # http://localhost:5173 with hot reload; API calls go to the .NET app on :4000
npm run build        # rebuilds the UI straight into api/wwwroot
```

---

## 2. Roles & permissions

| Capability | Super Admin | Admin / PM | Employee |
|---|---|---|---|
| Users, roles, settings, statuses, holidays, Excel import | ✔ | – | – |
| Create / edit / reassign / archive tasks, approve, reopen | ✔ | ✔ | – |
| See all tasks & team reports, audit log | ✔ | ✔ | own tasks only |
| Accept, start, timer, daily updates, submit for review | ✔ | ✔ | own tasks |
| Mark a task Completed directly | ✔ | ✔ | – (submits for review) |
| Delete task (soft delete with mandatory reason) | ✔ | – | – |

You can grant individual users extra permissions in **User Management**: create tasks, all reports, team view, manual time, audit view, approve time. Every check runs on the server, not just in the menu. Users with task history are never hard-deleted; they are deactivated or archived instead.

## 3. Key behaviour

- **Workflow:**
  1. A task is created and assigned.
  2. The assignee accepts it and moves it to in progress.
  3. They post daily updates.
  4. They submit it for review (Awaiting Review).
  5. A reviewer either requests changes or approves it (Completed).

  Reopening a task requires a reason. Every change appears in the task history and the audit log.
- **Daily updates:**
  - Each submission is stored as a separate dated record, including several on the same day.
  - The hours entered are that day's total for the task, and time already logged by the timer is not counted twice.
  - Allowed attachment types are images, PDF, Office files, txt/csv and zip. Executables are rejected.
- **Delay days:** the number of working days between the deadline and the completion date (or today, for open tasks).
  - The deadline is the revised end date if one is set, otherwise the planned end date.
  - Working days exclude the configured weekend and holidays.
- **Productivity:** four separate metrics that are never blended into one score: effort variance, schedule adherence, on-time completion rate and task completion rate.
- **Daily report:**
  - Built from that day's activity, so a task completed yesterday is never counted as completed today.
  - **Generate WhatsApp Daily Report** prepares editable text. **Copy**, **Share on WhatsApp** and **WhatsApp Web** open WhatsApp so a person sends the message. The portal never posts into a group by itself.
- **Scheduler (IST):**
  - Overdue and due-soon checks run every 15 minutes.
  - Recurring tasks are created at 00:05.
  - Stale-task alerts go out at 11:00 and 16:00 (Mon–Sat).
  - The daily summary is sent at the time set in Settings.
- **Security:**
  - Passwords are hashed with BCrypt, and sessions are httpOnly cookies that expire (10 hours, with sliding renewal).
  - Cross-site POSTs are blocked, logins are rate-limited, and all inputs are validated.
  - All database access goes through parameterised EF Core queries, which prevents SQL injection.
  - Uploads are restricted to an allow-list of file types and are never executed.

## 4. Useful commands (run inside `api/`)

| Command | What it does |
|---|---|
| `dotnet run` | start the portal (applies any pending DB migrations automatically) |
| `dotnet run -- seed` | re-apply master data and create any missing default users |
| `dotnet run -- import "<file.xlsx>" superadmin` | import the Excel task tracker |
| `dotnet publish -c Release -o ..\publish` | build the production package (see HOSTING-GUIDE.md) |
