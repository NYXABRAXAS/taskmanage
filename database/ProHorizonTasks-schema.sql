IF OBJECT_ID(N'[__EFMigrationsHistory]') IS NULL
BEGIN
    CREATE TABLE [__EFMigrationsHistory] (
        [MigrationId] nvarchar(150) NOT NULL,
        [ProductVersion] nvarchar(32) NOT NULL,
        CONSTRAINT [PK___EFMigrationsHistory] PRIMARY KEY ([MigrationId])
    );
END;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261215123350_InitialCreate'
)
BEGIN
    CREATE TABLE [counters] (
        [Name] nvarchar(40) NOT NULL,
        [Value] int NOT NULL,
        CONSTRAINT [PK_counters] PRIMARY KEY ([Name])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261215123350_InitialCreate'
)
BEGIN
    CREATE TABLE [departments] (
        [Id] int NOT NULL IDENTITY,
        [Name] nvarchar(120) NOT NULL,
        [Code] nvarchar(30) NULL,
        [Active] bit NOT NULL,
        [CreatedAt] datetime2 NOT NULL,
        CONSTRAINT [PK_departments] PRIMARY KEY ([Id])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261215123350_InitialCreate'
)
BEGIN
    CREATE TABLE [holidays] (
        [Id] int NOT NULL IDENTITY,
        [Date] date NOT NULL,
        [Name] nvarchar(120) NOT NULL,
        [CreatedAt] datetime2 NOT NULL,
        CONSTRAINT [PK_holidays] PRIMARY KEY ([Id])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261215123350_InitialCreate'
)
BEGIN
    CREATE TABLE [import_batches] (
        [Id] int NOT NULL IDENTITY,
        [FileName] nvarchar(200) NOT NULL,
        [CreatedById] int NOT NULL,
        [Status] nvarchar(20) NOT NULL,
        [Preview] nvarchar(max) NOT NULL,
        [Summary] nvarchar(max) NULL,
        [CreatedAt] datetime2 NOT NULL,
        [CommittedAt] datetime2 NULL,
        CONSTRAINT [PK_import_batches] PRIMARY KEY ([Id])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261215123350_InitialCreate'
)
BEGIN
    CREATE TABLE [projects] (
        [Id] int NOT NULL IDENTITY,
        [Name] nvarchar(120) NOT NULL,
        [Client] nvarchar(200) NULL,
        [Code] nvarchar(30) NULL,
        [Active] bit NOT NULL,
        [CreatedAt] datetime2 NOT NULL,
        CONSTRAINT [PK_projects] PRIMARY KEY ([Id])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261215123350_InitialCreate'
)
BEGIN
    CREATE TABLE [report_configurations] (
        [Id] int NOT NULL IDENTITY,
        [Name] nvarchar(100) NOT NULL,
        [Type] nvarchar(40) NOT NULL,
        [Config] nvarchar(max) NOT NULL,
        [CreatedById] int NULL,
        [CreatedAt] datetime2 NOT NULL,
        CONSTRAINT [PK_report_configurations] PRIMARY KEY ([Id])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261215123350_InitialCreate'
)
BEGIN
    CREATE TABLE [settings] (
        [Key] nvarchar(60) NOT NULL,
        [Value] nvarchar(max) NOT NULL,
        [UpdatedAt] datetime2 NOT NULL,
        CONSTRAINT [PK_settings] PRIMARY KEY ([Key])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261215123350_InitialCreate'
)
BEGIN
    CREATE TABLE [task_categories] (
        [Id] int NOT NULL IDENTITY,
        [Name] nvarchar(120) NOT NULL,
        [Active] bit NOT NULL,
        CONSTRAINT [PK_task_categories] PRIMARY KEY ([Id])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261215123350_InitialCreate'
)
BEGIN
    CREATE TABLE [task_statuses] (
        [Id] int NOT NULL IDENTITY,
        [Key] nvarchar(60) NOT NULL,
        [Label] nvarchar(120) NOT NULL,
        [Category] nvarchar(20) NOT NULL,
        [Color] nvarchar(9) NOT NULL,
        [SortOrder] int NOT NULL,
        [IsSystem] bit NOT NULL,
        [Active] bit NOT NULL,
        CONSTRAINT [PK_task_statuses] PRIMARY KEY ([Id])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261215123350_InitialCreate'
)
BEGIN
    CREATE TABLE [task_templates] (
        [Id] int NOT NULL IDENTITY,
        [Name] nvarchar(120) NOT NULL,
        [Title] nvarchar(300) NOT NULL,
        [Description] nvarchar(max) NULL,
        [CategoryId] int NULL,
        [ProjectId] int NULL,
        [DepartmentId] int NULL,
        [Priority] nvarchar(20) NOT NULL,
        [EstimatedHours] decimal(10,2) NULL,
        [Tags] nvarchar(max) NOT NULL,
        [Active] bit NOT NULL,
        [CreatedAt] datetime2 NOT NULL,
        CONSTRAINT [PK_task_templates] PRIMARY KEY ([Id])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261215123350_InitialCreate'
)
BEGIN
    CREATE TABLE [users] (
        [Id] int NOT NULL IDENTITY,
        [EmployeeId] nvarchar(30) NOT NULL,
        [Name] nvarchar(120) NOT NULL,
        [Email] nvarchar(200) NOT NULL,
        [Mobile] nvarchar(20) NULL,
        [DepartmentId] int NULL,
        [Designation] nvarchar(120) NULL,
        [ManagerId] int NULL,
        [Role] nvarchar(20) NOT NULL,
        [DateOfJoining] date NULL,
        [Username] nvarchar(60) NOT NULL,
        [PasswordHash] nvarchar(100) NOT NULL,
        [Status] nvarchar(20) NOT NULL,
        [Permissions] nvarchar(max) NOT NULL,
        [Aliases] nvarchar(max) NOT NULL,
        [Availability] nvarchar(20) NOT NULL,
        [MustChangePassword] bit NOT NULL,
        [TokenVersion] int NOT NULL,
        [LastLoginAt] datetime2 NULL,
        [CreatedAt] datetime2 NOT NULL,
        [UpdatedAt] datetime2 NOT NULL,
        CONSTRAINT [PK_users] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_users_departments_DepartmentId] FOREIGN KEY ([DepartmentId]) REFERENCES [departments] ([Id]) ON DELETE NO ACTION,
        CONSTRAINT [FK_users_users_ManagerId] FOREIGN KEY ([ManagerId]) REFERENCES [users] ([Id]) ON DELETE NO ACTION
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261215123350_InitialCreate'
)
BEGIN
    CREATE TABLE [audit_logs] (
        [Id] int NOT NULL IDENTITY,
        [ActorId] int NULL,
        [EntityType] nvarchar(40) NOT NULL,
        [EntityId] int NULL,
        [EntityRef] nvarchar(200) NULL,
        [Action] nvarchar(40) NOT NULL,
        [Field] nvarchar(60) NULL,
        [OldValue] nvarchar(max) NULL,
        [NewValue] nvarchar(max) NULL,
        [Reason] nvarchar(max) NULL,
        [Ip] nvarchar(64) NULL,
        [CreatedAt] datetime2 NOT NULL,
        CONSTRAINT [PK_audit_logs] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_audit_logs_users_ActorId] FOREIGN KEY ([ActorId]) REFERENCES [users] ([Id]) ON DELETE NO ACTION
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261215123350_InitialCreate'
)
BEGIN
    CREATE TABLE [notifications] (
        [Id] int NOT NULL IDENTITY,
        [UserId] int NOT NULL,
        [Type] nvarchar(40) NOT NULL,
        [Title] nvarchar(300) NOT NULL,
        [Body] nvarchar(max) NULL,
        [Link] nvarchar(300) NULL,
        [TaskId] int NULL,
        [ReadAt] datetime2 NULL,
        [CreatedAt] datetime2 NOT NULL,
        CONSTRAINT [PK_notifications] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_notifications_users_UserId] FOREIGN KEY ([UserId]) REFERENCES [users] ([Id]) ON DELETE NO ACTION
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261215123350_InitialCreate'
)
BEGIN
    CREATE TABLE [recurring_tasks] (
        [Id] int NOT NULL IDENTITY,
        [Title] nvarchar(300) NOT NULL,
        [Description] nvarchar(max) NULL,
        [ProjectId] int NULL,
        [DepartmentId] int NULL,
        [CategoryId] int NULL,
        [AssigneeId] int NOT NULL,
        [CreatedById] int NOT NULL,
        [Priority] nvarchar(20) NOT NULL,
        [EstimatedHours] decimal(10,2) NULL,
        [DurationDays] int NOT NULL,
        [Frequency] nvarchar(20) NOT NULL,
        [Weekday] int NULL,
        [DayOfMonth] int NULL,
        [NextRunDate] date NOT NULL,
        [LastRunDate] date NULL,
        [Active] bit NOT NULL,
        [CreatedAt] datetime2 NOT NULL,
        CONSTRAINT [PK_recurring_tasks] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_recurring_tasks_users_AssigneeId] FOREIGN KEY ([AssigneeId]) REFERENCES [users] ([Id]) ON DELETE NO ACTION,
        CONSTRAINT [FK_recurring_tasks_users_CreatedById] FOREIGN KEY ([CreatedById]) REFERENCES [users] ([Id]) ON DELETE NO ACTION
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261215123350_InitialCreate'
)
BEGIN
    CREATE TABLE [tasks] (
        [Id] int NOT NULL IDENTITY,
        [Code] nvarchar(40) NOT NULL,
        [LegacyTaskId] nvarchar(60) NULL,
        [SourceSheet] nvarchar(60) NULL,
        [Title] nvarchar(300) NOT NULL,
        [Description] nvarchar(max) NULL,
        [ProjectId] int NULL,
        [DepartmentId] int NULL,
        [CategoryId] int NULL,
        [AssigneeId] int NULL,
        [LegacyAssigneeName] nvarchar(300) NULL,
        [CreatedById] int NULL,
        [StartDate] date NULL,
        [PlannedEndDate] date NULL,
        [RevisedEndDate] date NULL,
        [ActualCompletionDate] date NULL,
        [Priority] nvarchar(20) NOT NULL,
        [EstimatedHours] decimal(10,2) NULL,
        [LegacyActualHours] decimal(10,2) NULL,
        [LegacyDelayDays] int NULL,
        [LegacyProductivity] decimal(10,4) NULL,
        [Status] nvarchar(60) NOT NULL,
        [Progress] int NOT NULL,
        [Remarks] nvarchar(max) NULL,
        [Tags] nvarchar(max) NOT NULL,
        [AcceptedAt] datetime2 NULL,
        [SubmittedAt] datetime2 NULL,
        [LastActivityAt] datetime2 NOT NULL,
        [IsArchived] bit NOT NULL,
        [DeletedAt] datetime2 NULL,
        [DeletedById] int NULL,
        [RecurringTaskId] int NULL,
        [OverdueNotifiedAt] datetime2 NULL,
        [DueSoonNotifiedAt] datetime2 NULL,
        [CreatedAt] datetime2 NOT NULL,
        [UpdatedAt] datetime2 NOT NULL,
        CONSTRAINT [PK_tasks] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_tasks_departments_DepartmentId] FOREIGN KEY ([DepartmentId]) REFERENCES [departments] ([Id]) ON DELETE NO ACTION,
        CONSTRAINT [FK_tasks_projects_ProjectId] FOREIGN KEY ([ProjectId]) REFERENCES [projects] ([Id]) ON DELETE NO ACTION,
        CONSTRAINT [FK_tasks_recurring_tasks_RecurringTaskId] FOREIGN KEY ([RecurringTaskId]) REFERENCES [recurring_tasks] ([Id]) ON DELETE NO ACTION,
        CONSTRAINT [FK_tasks_task_categories_CategoryId] FOREIGN KEY ([CategoryId]) REFERENCES [task_categories] ([Id]) ON DELETE NO ACTION,
        CONSTRAINT [FK_tasks_users_AssigneeId] FOREIGN KEY ([AssigneeId]) REFERENCES [users] ([Id]) ON DELETE NO ACTION,
        CONSTRAINT [FK_tasks_users_CreatedById] FOREIGN KEY ([CreatedById]) REFERENCES [users] ([Id]) ON DELETE NO ACTION
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261215123350_InitialCreate'
)
BEGIN
    CREATE TABLE [active_timers] (
        [Id] int NOT NULL IDENTITY,
        [UserId] int NOT NULL,
        [TaskId] int NOT NULL,
        [State] nvarchar(20) NOT NULL,
        [StartedAt] datetime2 NOT NULL,
        [SegmentStartedAt] datetime2 NULL,
        [AccumulatedSecs] int NOT NULL,
        CONSTRAINT [PK_active_timers] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_active_timers_tasks_TaskId] FOREIGN KEY ([TaskId]) REFERENCES [tasks] ([Id]) ON DELETE NO ACTION,
        CONSTRAINT [FK_active_timers_users_UserId] FOREIGN KEY ([UserId]) REFERENCES [users] ([Id]) ON DELETE NO ACTION
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261215123350_InitialCreate'
)
BEGIN
    CREATE TABLE [task_approvals] (
        [Id] int NOT NULL IDENTITY,
        [TaskId] int NOT NULL,
        [UserId] int NOT NULL,
        [Action] nvarchar(30) NOT NULL,
        [Comment] nvarchar(max) NULL,
        [CreatedAt] datetime2 NOT NULL,
        CONSTRAINT [PK_task_approvals] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_task_approvals_tasks_TaskId] FOREIGN KEY ([TaskId]) REFERENCES [tasks] ([Id]) ON DELETE NO ACTION,
        CONSTRAINT [FK_task_approvals_users_UserId] FOREIGN KEY ([UserId]) REFERENCES [users] ([Id]) ON DELETE NO ACTION
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261215123350_InitialCreate'
)
BEGIN
    CREATE TABLE [task_assignments] (
        [Id] int NOT NULL IDENTITY,
        [TaskId] int NOT NULL,
        [UserId] int NOT NULL,
        [Role] nvarchar(20) NOT NULL,
        [AssignedById] int NULL,
        [AssignedAt] datetime2 NOT NULL,
        [UnassignedAt] datetime2 NULL,
        [Active] bit NOT NULL,
        CONSTRAINT [PK_task_assignments] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_task_assignments_tasks_TaskId] FOREIGN KEY ([TaskId]) REFERENCES [tasks] ([Id]) ON DELETE NO ACTION,
        CONSTRAINT [FK_task_assignments_users_AssignedById] FOREIGN KEY ([AssignedById]) REFERENCES [users] ([Id]) ON DELETE NO ACTION,
        CONSTRAINT [FK_task_assignments_users_UserId] FOREIGN KEY ([UserId]) REFERENCES [users] ([Id]) ON DELETE NO ACTION
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261215123350_InitialCreate'
)
BEGIN
    CREATE TABLE [task_comments] (
        [Id] int NOT NULL IDENTITY,
        [TaskId] int NOT NULL,
        [UserId] int NOT NULL,
        [Body] nvarchar(max) NOT NULL,
        [IsInternal] bit NOT NULL,
        [CreatedAt] datetime2 NOT NULL,
        CONSTRAINT [PK_task_comments] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_task_comments_tasks_TaskId] FOREIGN KEY ([TaskId]) REFERENCES [tasks] ([Id]) ON DELETE NO ACTION,
        CONSTRAINT [FK_task_comments_users_UserId] FOREIGN KEY ([UserId]) REFERENCES [users] ([Id]) ON DELETE NO ACTION
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261215123350_InitialCreate'
)
BEGIN
    CREATE TABLE [task_dependencies] (
        [Id] int NOT NULL IDENTITY,
        [TaskId] int NOT NULL,
        [DependsOnId] int NOT NULL,
        [Note] nvarchar(max) NULL,
        [CreatedAt] datetime2 NOT NULL,
        CONSTRAINT [PK_task_dependencies] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_task_dependencies_tasks_DependsOnId] FOREIGN KEY ([DependsOnId]) REFERENCES [tasks] ([Id]) ON DELETE NO ACTION,
        CONSTRAINT [FK_task_dependencies_tasks_TaskId] FOREIGN KEY ([TaskId]) REFERENCES [tasks] ([Id]) ON DELETE NO ACTION
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261215123350_InitialCreate'
)
BEGIN
    CREATE TABLE [task_updates] (
        [Id] int NOT NULL IDENTITY,
        [TaskId] int NOT NULL,
        [UserId] int NOT NULL,
        [UpdateDate] date NOT NULL,
        [Summary] nvarchar(max) NOT NULL,
        [WorkCompleted] nvarchar(max) NULL,
        [RemainingWork] nvarchar(max) NULL,
        [Progress] int NOT NULL,
        [HoursSpent] decimal(6,2) NOT NULL,
        [Status] nvarchar(60) NOT NULL,
        [Blockers] nvarchar(max) NULL,
        [BlockerType] nvarchar(20) NULL,
        [ExpectedCompletionDate] date NULL,
        [NextDayPlan] nvarchar(max) NULL,
        [CreatedAt] datetime2 NOT NULL,
        CONSTRAINT [PK_task_updates] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_task_updates_tasks_TaskId] FOREIGN KEY ([TaskId]) REFERENCES [tasks] ([Id]) ON DELETE NO ACTION,
        CONSTRAINT [FK_task_updates_users_UserId] FOREIGN KEY ([UserId]) REFERENCES [users] ([Id]) ON DELETE NO ACTION
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261215123350_InitialCreate'
)
BEGIN
    CREATE TABLE [time_entries] (
        [Id] int NOT NULL IDENTITY,
        [TaskId] int NOT NULL,
        [UserId] int NOT NULL,
        [EntryDate] date NOT NULL,
        [StartedAt] datetime2 NULL,
        [EndedAt] datetime2 NULL,
        [Minutes] int NOT NULL,
        [Source] nvarchar(20) NOT NULL,
        [Approval] nvarchar(20) NOT NULL,
        [ApprovedById] int NULL,
        [Note] nvarchar(max) NULL,
        [CreatedAt] datetime2 NOT NULL,
        CONSTRAINT [PK_time_entries] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_time_entries_tasks_TaskId] FOREIGN KEY ([TaskId]) REFERENCES [tasks] ([Id]) ON DELETE NO ACTION,
        CONSTRAINT [FK_time_entries_users_ApprovedById] FOREIGN KEY ([ApprovedById]) REFERENCES [users] ([Id]) ON DELETE NO ACTION,
        CONSTRAINT [FK_time_entries_users_UserId] FOREIGN KEY ([UserId]) REFERENCES [users] ([Id]) ON DELETE NO ACTION
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261215123350_InitialCreate'
)
BEGIN
    CREATE TABLE [task_attachments] (
        [Id] int NOT NULL IDENTITY,
        [TaskId] int NOT NULL,
        [UpdateId] int NULL,
        [UploadedById] int NOT NULL,
        [FileName] nvarchar(255) NOT NULL,
        [StoredName] nvarchar(255) NOT NULL,
        [MimeType] nvarchar(150) NOT NULL,
        [Size] int NOT NULL,
        [DeletedAt] datetime2 NULL,
        [CreatedAt] datetime2 NOT NULL,
        CONSTRAINT [PK_task_attachments] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_task_attachments_task_updates_UpdateId] FOREIGN KEY ([UpdateId]) REFERENCES [task_updates] ([Id]) ON DELETE NO ACTION,
        CONSTRAINT [FK_task_attachments_tasks_TaskId] FOREIGN KEY ([TaskId]) REFERENCES [tasks] ([Id]) ON DELETE NO ACTION,
        CONSTRAINT [FK_task_attachments_users_UploadedById] FOREIGN KEY ([UploadedById]) REFERENCES [users] ([Id]) ON DELETE NO ACTION
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261215123350_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_active_timers_TaskId] ON [active_timers] ([TaskId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261215123350_InitialCreate'
)
BEGIN
    CREATE UNIQUE INDEX [IX_active_timers_UserId] ON [active_timers] ([UserId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261215123350_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_audit_logs_Action] ON [audit_logs] ([Action]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261215123350_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_audit_logs_ActorId] ON [audit_logs] ([ActorId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261215123350_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_audit_logs_CreatedAt] ON [audit_logs] ([CreatedAt]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261215123350_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_audit_logs_EntityType_EntityId] ON [audit_logs] ([EntityType], [EntityId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261215123350_InitialCreate'
)
BEGIN
    CREATE UNIQUE INDEX [IX_departments_Name] ON [departments] ([Name]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261215123350_InitialCreate'
)
BEGIN
    CREATE UNIQUE INDEX [IX_holidays_Date] ON [holidays] ([Date]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261215123350_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_notifications_UserId_ReadAt] ON [notifications] ([UserId], [ReadAt]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261215123350_InitialCreate'
)
BEGIN
    CREATE UNIQUE INDEX [IX_projects_Name] ON [projects] ([Name]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261215123350_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_recurring_tasks_AssigneeId] ON [recurring_tasks] ([AssigneeId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261215123350_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_recurring_tasks_CreatedById] ON [recurring_tasks] ([CreatedById]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261215123350_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_task_approvals_CreatedAt] ON [task_approvals] ([CreatedAt]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261215123350_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_task_approvals_TaskId] ON [task_approvals] ([TaskId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261215123350_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_task_approvals_UserId] ON [task_approvals] ([UserId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261215123350_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_task_assignments_AssignedById] ON [task_assignments] ([AssignedById]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261215123350_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_task_assignments_TaskId_Active] ON [task_assignments] ([TaskId], [Active]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261215123350_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_task_assignments_UserId_Active] ON [task_assignments] ([UserId], [Active]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261215123350_InitialCreate'
)
BEGIN
    CREATE UNIQUE INDEX [IX_task_attachments_StoredName] ON [task_attachments] ([StoredName]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261215123350_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_task_attachments_TaskId] ON [task_attachments] ([TaskId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261215123350_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_task_attachments_UpdateId] ON [task_attachments] ([UpdateId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261215123350_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_task_attachments_UploadedById] ON [task_attachments] ([UploadedById]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261215123350_InitialCreate'
)
BEGIN
    CREATE UNIQUE INDEX [IX_task_categories_Name] ON [task_categories] ([Name]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261215123350_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_task_comments_TaskId] ON [task_comments] ([TaskId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261215123350_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_task_comments_UserId] ON [task_comments] ([UserId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261215123350_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_task_dependencies_DependsOnId] ON [task_dependencies] ([DependsOnId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261215123350_InitialCreate'
)
BEGIN
    CREATE UNIQUE INDEX [IX_task_dependencies_TaskId_DependsOnId] ON [task_dependencies] ([TaskId], [DependsOnId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261215123350_InitialCreate'
)
BEGIN
    CREATE UNIQUE INDEX [IX_task_statuses_Key] ON [task_statuses] ([Key]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261215123350_InitialCreate'
)
BEGIN
    CREATE UNIQUE INDEX [IX_task_templates_Name] ON [task_templates] ([Name]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261215123350_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_task_updates_TaskId] ON [task_updates] ([TaskId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261215123350_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_task_updates_UpdateDate] ON [task_updates] ([UpdateDate]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261215123350_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_task_updates_UserId_UpdateDate] ON [task_updates] ([UserId], [UpdateDate]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261215123350_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_tasks_AssigneeId] ON [tasks] ([AssigneeId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261215123350_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_tasks_CategoryId] ON [tasks] ([CategoryId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261215123350_InitialCreate'
)
BEGIN
    CREATE UNIQUE INDEX [IX_tasks_Code] ON [tasks] ([Code]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261215123350_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_tasks_CreatedById] ON [tasks] ([CreatedById]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261215123350_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_tasks_DeletedAt_IsArchived] ON [tasks] ([DeletedAt], [IsArchived]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261215123350_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_tasks_DepartmentId] ON [tasks] ([DepartmentId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261215123350_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_tasks_PlannedEndDate] ON [tasks] ([PlannedEndDate]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261215123350_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_tasks_ProjectId] ON [tasks] ([ProjectId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261215123350_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_tasks_RecurringTaskId] ON [tasks] ([RecurringTaskId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261215123350_InitialCreate'
)
BEGIN
    EXEC(N'CREATE UNIQUE INDEX [IX_tasks_SourceSheet_LegacyTaskId] ON [tasks] ([SourceSheet], [LegacyTaskId]) WHERE [SourceSheet] IS NOT NULL AND [LegacyTaskId] IS NOT NULL');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261215123350_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_tasks_Status] ON [tasks] ([Status]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261215123350_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_time_entries_ApprovedById] ON [time_entries] ([ApprovedById]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261215123350_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_time_entries_EntryDate] ON [time_entries] ([EntryDate]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261215123350_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_time_entries_TaskId] ON [time_entries] ([TaskId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261215123350_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_time_entries_UserId_EntryDate] ON [time_entries] ([UserId], [EntryDate]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261215123350_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_users_DepartmentId] ON [users] ([DepartmentId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261215123350_InitialCreate'
)
BEGIN
    CREATE UNIQUE INDEX [IX_users_Email] ON [users] ([Email]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261215123350_InitialCreate'
)
BEGIN
    CREATE UNIQUE INDEX [IX_users_EmployeeId] ON [users] ([EmployeeId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261215123350_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_users_ManagerId] ON [users] ([ManagerId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261215123350_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_users_Status] ON [users] ([Status]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261215123350_InitialCreate'
)
BEGIN
    CREATE UNIQUE INDEX [IX_users_Username] ON [users] ([Username]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261215123350_InitialCreate'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261215123350_InitialCreate', N'10.0.16');
END;

COMMIT;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261217052435_AttachmentBlobs'
)
BEGIN
    CREATE TABLE [attachment_blobs] (
        [StoredName] nvarchar(255) NOT NULL,
        [Data] varbinary(max) NOT NULL,
        [CreatedAt] datetime2 NOT NULL,
        CONSTRAINT [PK_attachment_blobs] PRIMARY KEY ([StoredName])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261217052435_AttachmentBlobs'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261217052435_AttachmentBlobs', N'10.0.16');
END;

COMMIT;
GO

