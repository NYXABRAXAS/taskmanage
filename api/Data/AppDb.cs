using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace ProHorizon.TaskPortal.Data;

public class AppDb(DbContextOptions<AppDb> options) : DbContext(options)
{
    public DbSet<Department> Departments => Set<Department>();
    public DbSet<User> Users => Set<User>();
    public DbSet<Project> Projects => Set<Project>();
    public DbSet<StatusDef> TaskStatuses => Set<StatusDef>();
    public DbSet<TaskCategory> TaskCategories => Set<TaskCategory>();
    public DbSet<TaskItem> Tasks => Set<TaskItem>();
    public DbSet<TaskAssignment> TaskAssignments => Set<TaskAssignment>();
    public DbSet<TaskUpdate> TaskUpdates => Set<TaskUpdate>();
    public DbSet<TaskComment> TaskComments => Set<TaskComment>();
    public DbSet<TimeEntry> TimeEntries => Set<TimeEntry>();
    public DbSet<ActiveTimer> ActiveTimers => Set<ActiveTimer>();
    public DbSet<TaskAttachment> TaskAttachments => Set<TaskAttachment>();
    public DbSet<TaskDependency> TaskDependencies => Set<TaskDependency>();
    public DbSet<AttachmentBlob> AttachmentBlobs => Set<AttachmentBlob>();
    public DbSet<TaskApproval> TaskApprovals => Set<TaskApproval>();
    public DbSet<Notification> Notifications => Set<Notification>();
    public DbSet<AuditLog> AuditLogs => Set<AuditLog>();
    public DbSet<Holiday> Holidays => Set<Holiday>();
    public DbSet<Setting> Settings => Set<Setting>();
    public DbSet<TaskTemplate> TaskTemplates => Set<TaskTemplate>();
    public DbSet<RecurringTask> RecurringTasks => Set<RecurringTask>();
    public DbSet<ReportConfiguration> ReportConfigurations => Set<ReportConfiguration>();
    public DbSet<ImportBatch> ImportBatches => Set<ImportBatch>();
    public DbSet<Counter> Counters => Set<Counter>();

    static readonly ValueConverter<List<string>, string> ListConv = new(
        v => JsonSerializer.Serialize(v, (JsonSerializerOptions?)null),
        v => string.IsNullOrEmpty(v) ? new List<string>() : JsonSerializer.Deserialize<List<string>>(v, (JsonSerializerOptions?)null) ?? new List<string>());
    static readonly ValueComparer<List<string>> ListCmp = new(
        (a, b) => (a ?? new()).SequenceEqual(b ?? new()), v => v.Aggregate(0, (h, s) => HashCode.Combine(h, s.GetHashCode())), v => v.ToList());
    // All instants are stored as UTC; mark them as such when read so JSON output carries "Z".
    static readonly ValueConverter<DateTime, DateTime> UtcConv = new(v => v.Kind == DateTimeKind.Local ? v.ToUniversalTime() : v, v => DateTime.SpecifyKind(v, DateTimeKind.Utc));
    static readonly ValueConverter<DateTime?, DateTime?> UtcConvN = new(v => v.HasValue && v.Value.Kind == DateTimeKind.Local ? v.Value.ToUniversalTime() : v, v => v.HasValue ? DateTime.SpecifyKind(v.Value, DateTimeKind.Utc) : v);

    protected override void OnModelCreating(ModelBuilder b)
    {
        foreach (var et in b.Model.GetEntityTypes())
        {
            foreach (var p in et.GetProperties())
            {
                if (p.ClrType == typeof(DateTime)) p.SetValueConverter(UtcConv);
                else if (p.ClrType == typeof(DateTime?)) p.SetValueConverter(UtcConvN);
                else if (p.ClrType == typeof(decimal) || p.ClrType == typeof(decimal?)) { p.SetPrecision(10); p.SetScale(2); }
                else if (p.ClrType == typeof(string) && p.GetMaxLength() == null && !p.IsKey()) { /* nvarchar(max) unless configured below */ }
            }
        }

        b.Entity<Department>(e => { e.ToTable("departments"); e.Property(x => x.Name).HasMaxLength(120); e.Property(x => x.Code).HasMaxLength(30); e.HasIndex(x => x.Name).IsUnique(); });
        b.Entity<User>(e =>
        {
            e.ToTable("users");
            e.Property(x => x.EmployeeId).HasMaxLength(30); e.Property(x => x.Name).HasMaxLength(120); e.Property(x => x.Email).HasMaxLength(200);
            e.Property(x => x.Username).HasMaxLength(60); e.Property(x => x.Mobile).HasMaxLength(20); e.Property(x => x.Designation).HasMaxLength(120);
            e.Property(x => x.Role).HasMaxLength(20); e.Property(x => x.Status).HasMaxLength(20); e.Property(x => x.Availability).HasMaxLength(20);
            e.Property(x => x.PasswordHash).HasMaxLength(100);
            e.Property(x => x.Permissions);
            e.Property(x => x.Aliases);
            e.HasIndex(x => x.EmployeeId).IsUnique(); e.HasIndex(x => x.Email).IsUnique(); e.HasIndex(x => x.Username).IsUnique();
            e.HasIndex(x => x.Status); e.HasIndex(x => x.DepartmentId);
            e.HasOne(x => x.Manager).WithMany().HasForeignKey(x => x.ManagerId);
        });
        b.Entity<Project>(e => { e.ToTable("projects"); e.Property(x => x.Name).HasMaxLength(120); e.Property(x => x.Client).HasMaxLength(200); e.Property(x => x.Code).HasMaxLength(30); e.HasIndex(x => x.Name).IsUnique(); });
        b.Entity<StatusDef>(e => { e.ToTable("task_statuses"); e.Property(x => x.Key).HasMaxLength(60); e.Property(x => x.Label).HasMaxLength(120); e.Property(x => x.Category).HasMaxLength(20); e.Property(x => x.Color).HasMaxLength(9); e.HasIndex(x => x.Key).IsUnique(); });
        b.Entity<TaskCategory>(e => { e.ToTable("task_categories"); e.Property(x => x.Name).HasMaxLength(120); e.HasIndex(x => x.Name).IsUnique(); });
        b.Entity<TaskItem>(e =>
        {
            e.ToTable("tasks");
            e.Property(x => x.Code).HasMaxLength(40); e.Property(x => x.LegacyTaskId).HasMaxLength(60); e.Property(x => x.SourceSheet).HasMaxLength(60);
            e.Property(x => x.Title).HasMaxLength(300); e.Property(x => x.LegacyAssigneeName).HasMaxLength(300);
            e.Property(x => x.Priority).HasMaxLength(20); e.Property(x => x.Status).HasMaxLength(60);
            e.Property(x => x.LegacyProductivity).HasPrecision(10, 4);
            e.Property(x => x.Tags);
            e.HasIndex(x => x.Code).IsUnique();
            e.HasIndex(x => new { x.SourceSheet, x.LegacyTaskId }).IsUnique().HasFilter("[SourceSheet] IS NOT NULL AND [LegacyTaskId] IS NOT NULL");
            e.HasIndex(x => x.AssigneeId); e.HasIndex(x => x.Status); e.HasIndex(x => x.PlannedEndDate); e.HasIndex(x => x.ProjectId); e.HasIndex(x => x.DepartmentId);
            e.HasIndex(x => new { x.DeletedAt, x.IsArchived });
            e.Property(x => x.TestResult).HasMaxLength(10); e.Property(x => x.HostingFrom).HasMaxLength(120); e.HasIndex(x => x.TesterId);
            e.HasOne(x => x.Tester).WithMany().HasForeignKey(x => x.TesterId);
            e.HasOne(x => x.Assignee).WithMany().HasForeignKey(x => x.AssigneeId);
            e.HasOne(x => x.CreatedBy).WithMany().HasForeignKey(x => x.CreatedById);
            e.HasOne(x => x.RecurringTask).WithMany(r => r.Tasks).HasForeignKey(x => x.RecurringTaskId);
        });
        b.Entity<TaskAssignment>(e =>
        {
            e.ToTable("task_assignments"); e.Property(x => x.Role).HasMaxLength(20);
            e.HasOne(x => x.Task).WithMany(t => t.Assignments).HasForeignKey(x => x.TaskId);
            e.HasOne(x => x.User).WithMany().HasForeignKey(x => x.UserId);
            e.HasOne(x => x.AssignedBy).WithMany().HasForeignKey(x => x.AssignedById);
            e.HasIndex(x => new { x.TaskId, x.Active }); e.HasIndex(x => new { x.UserId, x.Active });
        });
        b.Entity<TaskUpdate>(e =>
        {
            e.ToTable("task_updates"); e.Property(x => x.Status).HasMaxLength(60); e.Property(x => x.BlockerType).HasMaxLength(20);
            e.Property(x => x.HoursSpent).HasPrecision(6, 2);
            e.HasIndex(x => x.UpdateDate); e.HasIndex(x => x.TaskId); e.HasIndex(x => new { x.UserId, x.UpdateDate });
        });
        b.Entity<TaskComment>(e => { e.ToTable("task_comments"); e.HasIndex(x => x.TaskId); });
        b.Entity<TimeEntry>(e =>
        {
            e.ToTable("time_entries"); e.Property(x => x.Source).HasMaxLength(20); e.Property(x => x.Approval).HasMaxLength(20);
            e.HasOne(x => x.User).WithMany().HasForeignKey(x => x.UserId);
            e.HasOne(x => x.ApprovedBy).WithMany().HasForeignKey(x => x.ApprovedById);
            e.HasIndex(x => x.EntryDate); e.HasIndex(x => x.TaskId); e.HasIndex(x => new { x.UserId, x.EntryDate });
        });
        b.Entity<ActiveTimer>(e => { e.ToTable("active_timers"); e.Property(x => x.State).HasMaxLength(20); e.HasIndex(x => x.UserId).IsUnique(); });
        b.Entity<TaskAttachment>(e =>
        {
            e.ToTable("task_attachments"); e.Property(x => x.FileName).HasMaxLength(255); e.Property(x => x.StoredName).HasMaxLength(255); e.Property(x => x.MimeType).HasMaxLength(150);
            e.HasOne(x => x.Update).WithMany(u => u.Attachments).HasForeignKey(x => x.UpdateId);
            e.HasIndex(x => x.StoredName).IsUnique(); e.HasIndex(x => x.TaskId);
        });
        b.Entity<AttachmentBlob>(e => { e.ToTable("attachment_blobs"); e.HasKey(x => x.StoredName); e.Property(x => x.StoredName).HasMaxLength(255); });
        b.Entity<TaskDependency>(e =>
        {
            e.ToTable("task_dependencies");
            e.HasOne(x => x.Task).WithMany(t => t.Dependencies).HasForeignKey(x => x.TaskId);
            e.HasOne(x => x.DependsOn).WithMany(t => t.Dependents).HasForeignKey(x => x.DependsOnId);
            e.HasIndex(x => new { x.TaskId, x.DependsOnId }).IsUnique();
        });
        b.Entity<TaskApproval>(e => { e.ToTable("task_approvals"); e.Property(x => x.Action).HasMaxLength(30); e.HasIndex(x => x.TaskId); e.HasIndex(x => x.CreatedAt); });
        b.Entity<Notification>(e => { e.ToTable("notifications"); e.Property(x => x.Type).HasMaxLength(40); e.Property(x => x.Title).HasMaxLength(300); e.Property(x => x.Link).HasMaxLength(300); e.HasIndex(x => new { x.UserId, x.ReadAt }); });
        b.Entity<AuditLog>(e =>
        {
            e.ToTable("audit_logs"); e.Property(x => x.EntityType).HasMaxLength(40); e.Property(x => x.EntityRef).HasMaxLength(200); e.Property(x => x.Action).HasMaxLength(40);
            e.Property(x => x.Field).HasMaxLength(60); e.Property(x => x.Ip).HasMaxLength(64);
            e.HasIndex(x => new { x.EntityType, x.EntityId }); e.HasIndex(x => x.CreatedAt); e.HasIndex(x => x.ActorId); e.HasIndex(x => x.Action);
        });
        b.Entity<Holiday>(e => { e.ToTable("holidays"); e.Property(x => x.Name).HasMaxLength(120); e.HasIndex(x => x.Date).IsUnique(); });
        b.Entity<Setting>(e => { e.ToTable("settings"); e.HasKey(x => x.Key); e.Property(x => x.Key).HasMaxLength(60); });
        b.Entity<TaskTemplate>(e => { e.ToTable("task_templates"); e.Property(x => x.Name).HasMaxLength(120); e.Property(x => x.Title).HasMaxLength(300); e.Property(x => x.Priority).HasMaxLength(20); e.Property(x => x.Tags); e.HasIndex(x => x.Name).IsUnique(); });
        b.Entity<RecurringTask>(e =>
        {
            e.ToTable("recurring_tasks"); e.Property(x => x.Title).HasMaxLength(300); e.Property(x => x.Priority).HasMaxLength(20); e.Property(x => x.Frequency).HasMaxLength(20);
            e.HasOne(x => x.Assignee).WithMany().HasForeignKey(x => x.AssigneeId);
            e.HasOne(x => x.CreatedBy).WithMany().HasForeignKey(x => x.CreatedById);
        });
        b.Entity<ReportConfiguration>(e => { e.ToTable("report_configurations"); e.Property(x => x.Name).HasMaxLength(100); e.Property(x => x.Type).HasMaxLength(40); });
        b.Entity<ImportBatch>(e => { e.ToTable("import_batches"); e.Property(x => x.FileName).HasMaxLength(200); e.Property(x => x.Status).HasMaxLength(20); });
        b.Entity<Counter>(e => { e.ToTable("counters"); e.HasKey(x => x.Name); e.Property(x => x.Name).HasMaxLength(40); });
        foreach (var et in b.Model.GetEntityTypes()) foreach (var fk in et.GetForeignKeys()) fk.DeleteBehavior = DeleteBehavior.Restrict;
    }

    public override int SaveChanges(bool acceptAllChangesOnSuccess) { Touch(); return base.SaveChanges(acceptAllChangesOnSuccess); }
    public override Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken ct = default) { Touch(); return base.SaveChangesAsync(acceptAllChangesOnSuccess, ct); }
    void Touch()
    {
        foreach (var e in ChangeTracker.Entries())
        {
            if (e.State != EntityState.Modified && e.State != EntityState.Added) continue;
            if (e.Entity is User u) u.UpdatedAt = DateTime.UtcNow;
            else if (e.Entity is TaskItem t) t.UpdatedAt = DateTime.UtcNow;
            else if (e.Entity is Setting s) s.UpdatedAt = DateTime.UtcNow;
        }
    }

    /// <summary>
    /// Refresh SQL Server optimizer statistics. Small, freshly loaded tables (e.g. right after the Excel import) do not reach
    /// SQL Server's auto-update threshold, and stale estimates can make list queries wait ~25 s for an oversized memory grant.
    /// Needs db_owner (or ALTER on the tables); silently skipped otherwise.
    /// </summary>
    public static async Task RefreshStatistics(AppDb db)
    {
        try { db.Database.SetCommandTimeout(600); await db.Database.ExecuteSqlRawAsync("EXEC sp_updatestats"); }
        catch (Exception e) { Console.Error.WriteLine($"Statistics refresh skipped: {e.Message}"); }
    }
}
