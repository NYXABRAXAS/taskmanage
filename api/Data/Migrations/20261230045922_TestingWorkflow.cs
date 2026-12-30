using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ProHorizon.TaskPortal.Data.Migrations
{
    /// <inheritdoc />
    public partial class TestingWorkflow : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "SentToTestingAt",
                table: "tasks",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "TestResult",
                table: "tasks",
                type: "nvarchar(10)",
                maxLength: 10,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "TesterId",
                table: "tasks",
                type: "int",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_tasks_TesterId",
                table: "tasks",
                column: "TesterId");

            migrationBuilder.AddForeignKey(
                name: "FK_tasks_users_TesterId",
                table: "tasks",
                column: "TesterId",
                principalTable: "users",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            // existing databases are not re-seeded, so the built-in status is added here (between Under Review and Completed)
            migrationBuilder.Sql(@"
IF EXISTS (SELECT 1 FROM task_statuses WHERE [Key] = N'TESTING_PENDING')
    UPDATE task_statuses SET Category = N'TESTING', IsSystem = 1, Active = 1 WHERE [Key] = N'TESTING_PENDING';
ELSE
    INSERT INTO task_statuses ([Key], Label, Category, Color, SortOrder, IsSystem, Active)
    VALUES (N'TESTING_PENDING', N'Testing Pending', N'TESTING', N'#8b5cf6', 75, 1, 1);");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("UPDATE tasks SET Status = N'UNDER_REVIEW' WHERE Status = N'TESTING_PENDING'; DELETE FROM task_statuses WHERE [Key] = N'TESTING_PENDING';");

            migrationBuilder.DropForeignKey(
                name: "FK_tasks_users_TesterId",
                table: "tasks");

            migrationBuilder.DropIndex(
                name: "IX_tasks_TesterId",
                table: "tasks");

            migrationBuilder.DropColumn(
                name: "SentToTestingAt",
                table: "tasks");

            migrationBuilder.DropColumn(
                name: "TestResult",
                table: "tasks");

            migrationBuilder.DropColumn(
                name: "TesterId",
                table: "tasks");
        }
    }
}
