using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ProHorizon.TaskPortal.Data.Migrations
{
    /// <inheritdoc />
    public partial class HostingPending : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "HostingFrom",
                table: "tasks",
                type: "nvarchar(120)",
                maxLength: 120,
                nullable: true);

            // Adopt the "Hosting Pending" status an administrator already added (its tasks and history keep working); otherwise add it.
            migrationBuilder.Sql(@"
IF EXISTS (SELECT 1 FROM task_statuses WHERE [Key] = N'HOSTING_PENDING' OR Label LIKE N'%hosting%pend%')
    UPDATE task_statuses SET Category = N'HOSTING', IsSystem = 1, Active = 1, SortOrder = 76 WHERE [Key] = N'HOSTING_PENDING' OR Label LIKE N'%hosting%pend%';
ELSE
    INSERT INTO task_statuses ([Key], Label, Category, Color, SortOrder, IsSystem, Active)
    VALUES (N'HOSTING_PENDING', N'Hosting Pending', N'HOSTING', N'#d946ef', 76, 1, 1);");

            // Tasks already moved there: remember the status they came from (last recorded status change)
            migrationBuilder.Sql(@"
UPDATE t SET HostingFrom = LEFT(REPLACE(l.OldValue, N'""', N''), 120)
FROM tasks t
JOIN task_statuses s ON s.[Key] = t.Status AND s.Category = N'HOSTING'
CROSS APPLY (SELECT TOP 1 a.OldValue FROM audit_logs a WHERE a.EntityType = N'TASK' AND a.EntityId = t.Id AND a.Field = N'status'
    AND REPLACE(a.NewValue, N'""', N'') = t.Status ORDER BY a.Id DESC) l
WHERE l.OldValue IS NOT NULL;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // keep the status and its tasks as an ordinary custom waiting status
            migrationBuilder.Sql("UPDATE task_statuses SET Category = N'WAITING', IsSystem = 0 WHERE Category = N'HOSTING';");

            migrationBuilder.DropColumn(
                name: "HostingFrom",
                table: "tasks");
        }
    }
}
