namespace ProHorizon.TaskPortal.Services;

/// <summary>Master data + default user accounts. Safe to run repeatedly (existing rows are left unchanged).</summary>
public static class Seeder
{
    public static async Task Run(AppDb db)
    {
        // statuses
        var i = 0;
        foreach (var s in Statuses.Defaults)
        {
            i++;
            var row = await db.TaskStatuses.FirstOrDefaultAsync(x => x.Key == s.Key);
            if (row == null) db.TaskStatuses.Add(new StatusDef { Key = s.Key, Label = s.Label, Category = s.Category, Color = s.Color, SortOrder = i * 10, IsSystem = true });
            else { row.Label = s.Label; row.Category = s.Category; row.IsSystem = true; }
        }
        // settings
        var defaults = JsonSerializer.SerializeToNode(new PortalSettings(), Json.Opts)!.AsObject();
        var have = await db.Settings.Select(x => x.Key).ToListAsync();
        foreach (var kv in defaults) if (!have.Contains(kv.Key)) db.Settings.Add(new Setting { Key = kv.Key, Value = kv.Value?.ToJsonString() ?? "null" });
        await db.SaveChangesAsync();

        // departments / projects / categories
        foreach (var n in new[] { "Development", "Quality Assurance", "Project Management", "Implementation & Support", "Administration" })
            if (!await db.Departments.AnyAsync(x => x.Name == n))
                db.Departments.Add(new Department { Name = n, Code = string.Concat(n.Split(' ').Select(w => w[0])).ToUpperInvariant() });
        foreach (var (n, c) in new[] { ("Muthoot", "Muthoot Finance"), ("Tractor Loans", "Tractor Loans LOS"), ("Optim", "Optim"), ("StratoNext", "StratoNext"), ("Suryoday", "Suryoday Small Finance Bank"),
                     ("CRIF", "CRIF Integration"), ("Web LOS", "Internal"), ("Mobile App", "Internal"), ("Internal", "ProHorizon") })
            if (!await db.Projects.AnyAsync(x => x.Name == n)) db.Projects.Add(new Project { Name = n, Client = c });
        foreach (var c in new[] { "Development", "Bug Fix", "Integration", "Testing", "Deployment", "Report", "Documentation", "Support", "Meeting", "Research" })
            if (!await db.TaskCategories.AnyAsync(x => x.Name == c)) db.TaskCategories.Add(new TaskCategory { Name = c });

        // holidays 2026 (edit in Settings -> Holidays)
        foreach (var (dt, n) in new[] { ("2026-01-26", "Republic Day"), ("2026-03-04", "Holi"), ("2026-03-21", "Id-ul-Fitr"), ("2026-04-03", "Good Friday"), ("2026-05-01", "Maharashtra Day"),
                     ("2026-08-15", "Independence Day"), ("2026-09-14", "Ganesh Chaturthi"), ("2026-10-02", "Gandhi Jayanti"), ("2026-10-20", "Dussehra"), ("2026-11-08", "Diwali (Lakshmi Puja)"),
                     ("2026-11-09", "Diwali (Balipratipada)"), ("2026-12-25", "Christmas") })
        {
            var d = D.Parse(dt)!.Value;
            if (!await db.Holidays.AnyAsync(x => x.Date == d)) db.Holidays.Add(new Holiday { Date = d, Name = n });
        }
        await db.SaveChangesAsync();

        // users (names taken from the existing Excel task report)
        var dep = await db.Departments.ToDictionaryAsync(x => x.Name, x => x.Id);
        var password = string.IsNullOrEmpty(AppConfig.SeedPassword) ? "Prohorizon@2026" : AppConfig.SeedPassword;
        var hash = BCrypt.Net.BCrypt.HashPassword(password, 10);
        var mustChange = !string.Equals(Environment.GetEnvironmentVariable("SEED_NO_PASSWORD_CHANGE"), "true", StringComparison.OrdinalIgnoreCase);
        var users = new (string Emp, string Name, string User, string Email, string Role, string Dept, string Desig, string? Mgr, string[] Aliases)[]
        {
            ("PH-0001", "Portal Administrator", "superadmin", "superadmin@prohorizon.local", Roles.SuperAdmin, "Administration", "Super Admin", null, Array.Empty<string>()),
            ("PH-0002", "Ganesh", "ganesh", "ganesh@prohorizon.local", Roles.Admin, "Project Management", "Project Manager", null, new[] { "Ganesh Sir" }),
            ("PH-0101", "Mayank Srivastava", "mayank", "mayank.srivastava@prohorizon.local", Roles.Employee, "Development", "Senior Developer", "ganesh", Array.Empty<string>()),
            ("PH-0102", "Faiz Ur Rehman", "faiz", "faiz.rehman@prohorizon.local", Roles.Employee, "Development", "Developer", "ganesh", new[] { "Fiaz Ur Reheman", "Faiz Ur Reheman" }),
            ("PH-0103", "Raja Babu", "raja", "raja.babu@prohorizon.local", Roles.Employee, "Development", "Developer", "ganesh", Array.Empty<string>()),
            ("PH-0104", "Shiv Pratap", "shiv", "shiv.pratap@prohorizon.local", Roles.Employee, "Development", "Developer", "ganesh", new[] { "Shiv Prohorizon" }),
            ("PH-0105", "Preeti Chaudhary", "preeti", "preeti.chaudhary@prohorizon.local", Roles.Employee, "Development", "Developer", "ganesh", Array.Empty<string>()),
            ("PH-0106", "Zia Ur Rehman", "zia", "zia.rehman@prohorizon.local", Roles.Employee, "Quality Assurance", "QA Engineer", "ganesh", new[] { "Zia Ur Reheman" }),
            ("PH-0107", "Lokesh Morbal", "lokesh", "lokesh.morbal@prohorizon.local", Roles.Admin, "Project Management", "Technical Lead", "ganesh", Array.Empty<string>()),
            ("PH-0108", "Simarjeet Singh", "simarjeet", "simarjeet.singh@prohorizon.local", Roles.Employee, "Implementation & Support", "Implementation Engineer", "ganesh", new[] { "Simar" }),
        };
        var created = 0;
        foreach (var u in users)
        {
            if (await db.Users.AnyAsync(x => x.Username == u.User)) continue;
            db.Users.Add(new User
            {
                EmployeeId = u.Emp, Name = u.Name, Username = u.User, Email = u.Email, Role = u.Role, DepartmentId = dep[u.Dept], Designation = u.Desig,
                Aliases = u.Aliases.ToList(), PasswordHash = hash, MustChangePassword = mustChange, DateOfJoining = new DateOnly(2024, 4, 1),
            });
            created++;
        }
        await db.SaveChangesAsync();
        var byName = await db.Users.ToDictionaryAsync(x => x.Username);
        foreach (var u in users) if (u.Mgr != null && byName[u.User].ManagerId == null) byName[u.User].ManagerId = byName[u.Mgr].Id;

        // templates
        void Tpl(string name, string title, string desc, string pri, decimal est, string tag)
        {
            if (!db.TaskTemplates.Any(x => x.Name == name)) db.TaskTemplates.Add(new TaskTemplate { Name = name, Title = title, Description = desc, Priority = pri, EstimatedHours = est, Tags = new() { tag } });
        }
        Tpl("API Integration", "API Integration – ", "1. Review API documentation\n2. Build request/response mapping\n3. Error handling & retries\n4. Unit testing\n5. UAT support", "HIGH", 27, "api");
        Tpl("MIS Report", "Report – ", "Build the report with filters, Excel export and role-based access.", "MEDIUM", 18, "report");
        Tpl("UAT Deployment", "Deploy build to UAT – ", "Code merge, build publish, DB script movement, smoke test on UAT.", "HIGH", 9, "deployment");
        await db.SaveChangesAsync();
        Statuses.Invalidate(); Cfg.Invalidate(); Cfg.InvalidateHolidays();
        Console.WriteLine($"Seeded master data; {created} new user account(s) created (of {users.Length}).");
    }
}
