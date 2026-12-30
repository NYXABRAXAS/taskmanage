// ProHorizon Task Management Portal - database entities (SQL Server via EF Core).
// Enumerations are stored as strings (readable in SSMS); list fields are stored as JSON text.
namespace ProHorizon.TaskPortal.Data;

public static class Roles { public const string SuperAdmin = "SUPER_ADMIN", Admin = "ADMIN", Employee = "EMPLOYEE"; }

public class Department
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    public string? Code { get; set; }
    public bool Active { get; set; } = true;
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

public class User
{
    public int Id { get; set; }
    public string EmployeeId { get; set; } = "";
    public string Name { get; set; } = "";
    public string Email { get; set; } = "";
    public string? Mobile { get; set; }
    public int? DepartmentId { get; set; }
    public Department? Department { get; set; }
    public string? Designation { get; set; }
    public int? ManagerId { get; set; }
    public User? Manager { get; set; }
    public string Role { get; set; } = Roles.Employee;            // SUPER_ADMIN | ADMIN | EMPLOYEE
    public DateOnly? DateOfJoining { get; set; }
    public string Username { get; set; } = "";
    public string PasswordHash { get; set; } = "";
    public string Status { get; set; } = "ACTIVE";               // ACTIVE | INACTIVE | ARCHIVED
    public List<string> Permissions { get; set; } = new();
    public List<string> Aliases { get; set; } = new();
    public string Availability { get; set; } = "AVAILABLE";      // AVAILABLE | BUSY | ON_LEAVE
    public bool MustChangePassword { get; set; }
    public int TokenVersion { get; set; }
    public DateTime? LastLoginAt { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
}

public class Project
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    public string? Client { get; set; }
    public string? Code { get; set; }
    public bool Active { get; set; } = true;
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

public class StatusDef
{
    public int Id { get; set; }
    public string Key { get; set; } = "";
    public string Label { get; set; } = "";
    public string Category { get; set; } = "OPEN";              // OPEN | ACTIVE | WAITING | REVIEW | TESTING | HOSTING | DONE | CLOSED
    public string Color { get; set; } = "#64748b";
    public int SortOrder { get; set; }
    public bool IsSystem { get; set; }
    public bool Active { get; set; } = true;
}

public class TaskCategory
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    public bool Active { get; set; } = true;
}

public class TaskItem
{
    public int Id { get; set; }
    public string Code { get; set; } = "";
    public string? LegacyTaskId { get; set; }
    public string? SourceSheet { get; set; }
    public string Title { get; set; } = "";
    public string? Description { get; set; }
    public int? ProjectId { get; set; }
    public Project? Project { get; set; }
    public int? DepartmentId { get; set; }
    public Department? Department { get; set; }
    public int? CategoryId { get; set; }
    public TaskCategory? Category { get; set; }
    public int? AssigneeId { get; set; }
    public User? Assignee { get; set; }
    public string? LegacyAssigneeName { get; set; }
    public int? CreatedById { get; set; }
    public User? CreatedBy { get; set; }
    public DateOnly? StartDate { get; set; }
    public DateOnly? PlannedEndDate { get; set; }
    public DateOnly? RevisedEndDate { get; set; }
    public DateOnly? ActualCompletionDate { get; set; }
    public string Priority { get; set; } = "MEDIUM";            // CRITICAL | HIGH | MEDIUM | LOW
    public decimal? EstimatedHours { get; set; }
    public decimal? LegacyActualHours { get; set; }
    public int? LegacyDelayDays { get; set; }
    public decimal? LegacyProductivity { get; set; }
    public string Status { get; set; } = "NOT_STARTED";
    public int Progress { get; set; }
    public string? Remarks { get; set; }
    public List<string> Tags { get; set; } = new();
    public DateTime? AcceptedAt { get; set; }
    public DateTime? SubmittedAt { get; set; }
    /// <summary>User the reviewer forwarded the task to for testing (kept after the result, so the tester can still open the task).</summary>
    public int? TesterId { get; set; }
    public User? Tester { get; set; }
    public DateTime? SentToTestingAt { get; set; }
    /// <summary>Status the task had when it was moved to Hosting Pending; it returns there once hosting is completed.</summary>
    public string? HostingFrom { get; set; }
    public string? TestResult { get; set; }                     // PASSED | FAILED (null = not tested since the last submission)
    public DateTime LastActivityAt { get; set; } = DateTime.UtcNow;
    public bool IsArchived { get; set; }
    public DateTime? DeletedAt { get; set; }
    public int? DeletedById { get; set; }
    public int? RecurringTaskId { get; set; }
    public RecurringTask? RecurringTask { get; set; }
    public DateTime? OverdueNotifiedAt { get; set; }
    public DateTime? DueSoonNotifiedAt { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;

    public List<TaskAssignment> Assignments { get; set; } = new();
    public List<TaskDependency> Dependencies { get; set; } = new();   // tasks this one depends on
    public List<TaskDependency> Dependents { get; set; } = new();     // tasks that depend on this one
}

public class TaskAssignment
{
    public int Id { get; set; }
    public int TaskId { get; set; }
    public TaskItem? Task { get; set; }
    public int UserId { get; set; }
    public User? User { get; set; }
    public string Role { get; set; } = "MEMBER";               // PRIMARY | MEMBER
    public int? AssignedById { get; set; }
    public User? AssignedBy { get; set; }
    public DateTime AssignedAt { get; set; } = DateTime.UtcNow;
    public DateTime? UnassignedAt { get; set; }
    public bool Active { get; set; } = true;
}

/// <summary>One row per employee per task per submission. Never overwritten.</summary>
public class TaskUpdate
{
    public int Id { get; set; }
    public int TaskId { get; set; }
    public TaskItem? Task { get; set; }
    public int UserId { get; set; }
    public User? User { get; set; }
    public DateOnly UpdateDate { get; set; }
    public string Summary { get; set; } = "";
    public string? WorkCompleted { get; set; }
    public string? RemainingWork { get; set; }
    public int Progress { get; set; }
    public decimal HoursSpent { get; set; }
    public string Status { get; set; } = "";
    public string? Blockers { get; set; }
    public string? BlockerType { get; set; }
    public DateOnly? ExpectedCompletionDate { get; set; }
    public string? NextDayPlan { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public List<TaskAttachment> Attachments { get; set; } = new();
}

public class TaskComment
{
    public int Id { get; set; }
    public int TaskId { get; set; }
    public TaskItem? Task { get; set; }
    public int UserId { get; set; }
    public User? User { get; set; }
    public string Body { get; set; } = "";
    public bool IsInternal { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

public class TimeEntry
{
    public int Id { get; set; }
    public int TaskId { get; set; }
    public TaskItem? Task { get; set; }
    public int UserId { get; set; }
    public User? User { get; set; }
    public DateOnly EntryDate { get; set; }
    public DateTime? StartedAt { get; set; }
    public DateTime? EndedAt { get; set; }
    public int Minutes { get; set; }
    public string Source { get; set; } = "MANUAL";            // TIMER | MANUAL | DAILY_UPDATE
    public string Approval { get; set; } = "APPROVED";        // APPROVED | PENDING | REJECTED
    public int? ApprovedById { get; set; }
    public User? ApprovedBy { get; set; }
    public string? Note { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

public class ActiveTimer
{
    public int Id { get; set; }
    public int UserId { get; set; }
    public User? User { get; set; }
    public int TaskId { get; set; }
    public TaskItem? Task { get; set; }
    public string State { get; set; } = "RUNNING";            // RUNNING | PAUSED
    public DateTime StartedAt { get; set; } = DateTime.UtcNow;
    public DateTime? SegmentStartedAt { get; set; }
    public int AccumulatedSecs { get; set; }
}

/// <summary>File content of an attachment when App:FileStorage = Database (default). Keyed by TaskAttachment.StoredName.</summary>
public class AttachmentBlob
{
    public string StoredName { get; set; } = "";
    public byte[] Data { get; set; } = Array.Empty<byte>();
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

public class TaskAttachment
{
    public int Id { get; set; }
    public int TaskId { get; set; }
    public TaskItem? Task { get; set; }
    public int? UpdateId { get; set; }
    public TaskUpdate? Update { get; set; }
    public int UploadedById { get; set; }
    public User? UploadedBy { get; set; }
    public string FileName { get; set; } = "";
    public string StoredName { get; set; } = "";
    public string MimeType { get; set; } = "";
    public int Size { get; set; }
    public DateTime? DeletedAt { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

public class TaskDependency
{
    public int Id { get; set; }
    public int TaskId { get; set; }
    public TaskItem? Task { get; set; }
    public int DependsOnId { get; set; }
    public TaskItem? DependsOn { get; set; }
    public string? Note { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

public class TaskApproval
{
    public int Id { get; set; }
    public int TaskId { get; set; }
    public TaskItem? Task { get; set; }
    public int UserId { get; set; }
    public User? User { get; set; }
    public string Action { get; set; } = "";                  // ACCEPTED | STARTED | SUBMITTED | FORWARDED_TESTING | TEST_PASSED | TEST_FAILED | TESTING_RECALLED | HOSTING_PENDING | HOSTING_DONE | APPROVED | APPROVED_DIRECT | CHANGES_REQUESTED | REOPENED
    public string? Comment { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

public class Notification
{
    public int Id { get; set; }
    public int UserId { get; set; }
    public User? User { get; set; }
    public string Type { get; set; } = "";
    public string Title { get; set; } = "";
    public string? Body { get; set; }
    public string? Link { get; set; }
    public int? TaskId { get; set; }
    public DateTime? ReadAt { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

public class AuditLog
{
    public int Id { get; set; }
    public int? ActorId { get; set; }
    public User? Actor { get; set; }
    public string EntityType { get; set; } = "";
    public int? EntityId { get; set; }
    public string? EntityRef { get; set; }
    public string Action { get; set; } = "";
    public string? Field { get; set; }
    public string? OldValue { get; set; }   // JSON text
    public string? NewValue { get; set; }   // JSON text
    public string? Reason { get; set; }
    public string? Ip { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

public class Holiday
{
    public int Id { get; set; }
    public DateOnly Date { get; set; }
    public string Name { get; set; } = "";
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

public class Setting
{
    public string Key { get; set; } = "";
    public string Value { get; set; } = "null";   // JSON text
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
}

public class TaskTemplate
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    public string Title { get; set; } = "";
    public string? Description { get; set; }
    public int? CategoryId { get; set; }
    public int? ProjectId { get; set; }
    public int? DepartmentId { get; set; }
    public string Priority { get; set; } = "MEDIUM";
    public decimal? EstimatedHours { get; set; }
    public List<string> Tags { get; set; } = new();
    public bool Active { get; set; } = true;
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

public class RecurringTask
{
    public int Id { get; set; }
    public string Title { get; set; } = "";
    public string? Description { get; set; }
    public int? ProjectId { get; set; }
    public int? DepartmentId { get; set; }
    public int? CategoryId { get; set; }
    public int AssigneeId { get; set; }
    public User? Assignee { get; set; }
    public int CreatedById { get; set; }
    public User? CreatedBy { get; set; }
    public string Priority { get; set; } = "MEDIUM";
    public decimal? EstimatedHours { get; set; }
    public int DurationDays { get; set; } = 1;
    public string Frequency { get; set; } = "WEEKLY";         // DAILY | WEEKLY | MONTHLY
    public int? Weekday { get; set; }
    public int? DayOfMonth { get; set; }
    public DateOnly NextRunDate { get; set; }
    public DateOnly? LastRunDate { get; set; }
    public bool Active { get; set; } = true;
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public List<TaskItem> Tasks { get; set; } = new();
}

public class ReportConfiguration
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    public string Type { get; set; } = "";
    public string Config { get; set; } = "{}";   // JSON text
    public int? CreatedById { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

public class ImportBatch
{
    public int Id { get; set; }
    public string FileName { get; set; } = "";
    public int CreatedById { get; set; }
    public string Status { get; set; } = "PREVIEW";
    public string Preview { get; set; } = "{}";    // JSON text
    public string? Summary { get; set; }           // JSON text
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? CommittedAt { get; set; }
}

public class Counter
{
    public string Name { get; set; } = "";
    public int Value { get; set; }
}
