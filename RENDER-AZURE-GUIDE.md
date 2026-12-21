# Hosting on Render (free) with an Azure SQL database (free offer)

- **Render** runs the website: a Docker container built from this repository's `Dockerfile`.
- **Azure SQL Database** stores everything, including task attachments. It's real SQL Server, so nothing changes in the code.

Setup takes about 30 minutes. Do Part 1 first, then Part 2.

---

## Part 1 – Create the free Azure SQL database

1. Sign in at **https://portal.azure.com**. A free Azure account works; Azure asks for a card to verify identity.
2. Search **"Azure SQL"** → **Create** → **SQL databases → Single database**.
3. At the top, click **"Apply offer"** on the *free Azure SQL Database offer* banner, so the price shows **free**.
4. **Basics:**
   - *Resource group:* create new, e.g. `prohorizon`
   - *Database name:* `ProHorizonTasks`
   - *Server:* **Create new**:
     - Server name: e.g. `prohorizon-sql`. The full name becomes `prohorizon-sql.database.windows.net`.
     - Location: **(Asia Pacific) East Asia**. Azure for Students only allows certain regions, and East Asia is close to Render's Singapore region set in `render.yaml`.
     - Authentication method: **Use SQL authentication**. Choose an admin login (e.g. `prohorizonadmin`) and a strong password, and **write them down**.
   - *Behavior when free limit reached:* **Auto-pause the database until next month**. This guarantees no charges.
5. **Networking:**
   - Connectivity method: **Public endpoint**.
   - *Add current client IP address:* **Yes** (lets you open the database from your PC with SSMS later).
6. **Review + create → Create**, and wait about 2 minutes.
7. Open the new database → **Settings → Connection strings → ADO.NET (SQL authentication)** → copy the string. In it:
   - replace `{your_password}` with your password;
   - change `Connection Timeout=30` to `Connection Timeout=60`. The free database pauses when idle and takes up to a minute to wake up.

   It looks like:
   ```
   Server=tcp:prohorizon-sql.database.windows.net,1433;Initial Catalog=ProHorizonTasks;Persist Security Info=False;User ID=prohorizonadmin;Password=YOUR_PASSWORD;MultipleActiveResultSets=False;Encrypt=True;TrustServerCertificate=False;Connection Timeout=60;
   ```
   Keep this string private. It goes into Render, never into GitHub.

You don't need to run any SQL. The portal creates its tables, master data and user accounts on its first start.

## Part 2 – Create the Render web service

1. Sign in at **https://dashboard.render.com** with GitHub, and allow Render to see the repository **NYXABRAXAS/taskmanage**.
2. **New → Blueprint** → choose `NYXABRAXAS/taskmanage`. Render reads `render.yaml` and shows the service **prohorizon-tasks** (Docker, Free plan). It asks for two values:
   - **`ConnectionStrings__Default`**: paste the Azure connection string from Part 1, step 7.
   - **`Seed__Password`**: the first password for all portal accounts. Choose a private one; every user must change it at first sign-in. Don't use the password shown in the README, because the repository may be visible to others.

   `Auth__JwtSecret` is generated automatically. It keeps users signed in across restarts.
3. Click **Apply**. The first build takes about 5–10 minutes.
4. **Allow Render through the Azure firewall.** Until you do this, the logs show *"Client with IP address … is not allowed to access the server"*.
   1. In Render, open the service → **Connect** (top right) → **Outbound** → copy the listed IP addresses or ranges.
   2. In Azure, open the **SQL server** (`prohorizon-sql`, not the database) → **Security → Networking**.
   3. Under *Firewall rules*, click **+ Add a firewall rule** once per address or range: Start IP = End IP for a single address, or the first and last address of a range. Click **Save**.
   4. Back in Render, click **Manual Deploy → Restart service**.
5. When the log shows `ProHorizon Task Portal ready`, open the URL Render shows, e.g. **https://prohorizon-tasks.onrender.com**.
6. Sign in as **`superadmin`** with your `Seed__Password`, then set a new password.
7. Load the historical tasks: menu **Excel Import** → upload `Developer_Task_Report.xlsx` → check the name mapping → **Import**.

## Part 3 – Your own subdomain (optional)

1. In Render, open the service → **Settings → Custom Domains → Add** `tasks.yourcompany.in`.
2. At your domain's DNS provider, add the **CNAME** record Render shows: `tasks` → `prohorizon-tasks.onrender.com`.
3. Render issues the HTTPS certificate automatically within a few minutes.


## Part 4 – Daily report by e-mail (optional)

The portal can e-mail the **Daily Task Report** every working day at a time you choose. The e-mail contains a summary, and the complete report is attached as a PDF. Weekends and holidays are skipped.

Render's free plan blocks e-mail (SMTP) ports, so the portal sends through the **Zoho Mail API**, which works over normal HTTPS. The reports leave from a Zoho mailbox of your own (e.g. your own mailbox or a `reports@` alias), so they are delivered like any company e-mail and kept in that mailbox's **Sent** folder. No DNS changes are needed.

### 4.1 Zoho Self Client (once)
1. Sign in at **https://api-console.zoho.in** with the mailbox that should send the reports.
2. **Get Started → Self Client → Create → OK**.
3. Open the **Client Secret** tab and copy the **Client ID** and **Client Secret** (keep them private).

### 4.2 Render
Service → **Environment**. Set these, then **Save, rebuild and deploy**:

| Key | Value |
|---|---|
| `Email__Provider` | `Zoho` |
| `Zoho__ClientId` | the Client ID from 4.1 |
| `Zoho__ClientSecret` | the Client Secret from 4.1 |
| `Email__FromName` | `ProHorizon Task Portal` |
| `Cron__Key` | any long random text (Render can generate it) |

`Email__FromAddress` is optional with Zoho: the reports are sent from that address only if the connected mailbox may send as it (its own address or an alias); otherwise from the mailbox's own address.

Then connect the mailbox in the portal: **Settings → Email report → Zoho mailbox**. In the Zoho API console, open the Self Client's **Generate Code** tab, enter the scope `ZohoMail.messages.CREATE,ZohoMail.accounts.READ`, duration **10 minutes**, any description → **Create**, copy the code and paste it in the portal straight away → **Connect**. The connection is stored encrypted in the database and stays until you click **Disconnect** (or revoke it in Zoho → Connected Apps).

### 4.3 Wake-up service (needed on the free plan)
Render's free service sleeps after 15 minutes without visitors, and a sleeping service can't send e-mail. A free scheduler wakes it up:
1. Sign up at **https://cron-job.org** (free).
2. **Create cronjob**:
   - URL: `https://prohorizon-tasks.onrender.com/api/cron/daily-report?key=YOUR_CRON_KEY` (the `Cron__Key` value from Render → Environment)
   - Schedule: **every 15 minutes**, but only in the hour of your report time and the hour after it (e.g. report at 19:00 → hours 19 and 20).
   - Time zone: **Asia/Kolkata**.
3. Save. The first call may show a time-out while Render wakes up; that is normal – the portal still sends the report.

### 4.4 In the portal
**Settings → Email report**: tick *Send the daily report automatically*, set the time, choose **To** (e.g. Ganesh) and **CC** (the team), **Save**. Use **Send test** to check delivery first. Everyone needs a real e-mail address in **User Management**.

Alternatives: **Brevo** (`Email__Provider=Brevo`, `Email__FromAddress`, `Email__BrevoApiKey`; needs the domain authenticated in Brevo with DNS records, or reports from your own domain may be quarantined). On a paid Render plan or your own server, **Zoho SMTP**: `Email__Provider=Smtp`, `Smtp__Host=smtppro.zoho.in`, `Smtp__Port=587`, `Smtp__User`, `Smtp__Password`. Port 587 (STARTTLS) is required; 465 is not supported.

---

## Free-plan limits to know

| Limit | What it means in practice |
|---|---|
| Render free service **sleeps after 15 minutes** without visitors | The first visit after a quiet period takes about 1 minute to load. Overdue and due-soon reminders only run while the service is awake. |
| Render free has **no permanent disk** | Already handled: attachments are stored in the database, and the sign-in key comes from `Auth__JwtSecret`. Error log files inside the container are lost on restart, so use Render's **Logs** tab instead. |
| Azure free offer: **100,000 vCore-seconds per month** | That's roughly **55 hours** of active database time a month. The database pauses about 1 hour after the last activity. With daily team use you may hit the limit before the month ends. The database then pauses until the 1st (no charge, because you chose auto-pause). If that happens regularly, switch the setting to *"Continue using database for additional charges"*, which costs only a few dollars a month. |
| Azure free database **wakes up slowly** | The first request after a pause can take up to a minute. The portal retries the connection automatically. |

## Updating

Push to the `main` branch on GitHub. Render rebuilds and redeploys automatically (`autoDeploy: true`). Database changes are applied on start.

## Troubleshooting

| Message in Render **Logs** | Fix |
|---|---|
| `Client with IP address 'x.x.x.x' is not allowed to access the server` | Add that IP to the Azure SQL server firewall (Part 2, step 4), then restart the service. |
| `Login failed for user` | Check the user name and password in `ConnectionStrings__Default` (Render → Environment). |
| `Cannot open database "ProHorizonTasks"` | The `Initial Catalog` in the connection string must match the database name you created in Azure. |
| `Database ... is not currently available` repeated for minutes | The free monthly limit is used up and the database is paused until next month. Check the database's *Overview* page in Azure. |
| Service shows *Deploy failed* | Open the deploy log. Build errors appear there; usually a retry (**Manual Deploy → Clear build cache & deploy**) is enough. |
