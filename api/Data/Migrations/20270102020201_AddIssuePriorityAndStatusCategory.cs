using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LinearStyle.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddIssuePriorityAndStatusCategory : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_BoardStatuses_ProjectId_Key",
                table: "BoardStatuses");

            migrationBuilder.AddColumn<int>(
                name: "Priority",
                table: "Issues",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<string>(
                name: "Category",
                table: "BoardStatuses",
                type: "character varying(16)",
                maxLength: 16,
                nullable: false,
                defaultValue: "todo");

            // 既存の列は Key から分類を補完し、判別できない独自の列は作業中として扱います。
            migrationBuilder.Sql(
                """
                UPDATE "BoardStatuses"
                SET "Category" = CASE "Key"
                    WHEN 'todo' THEN 'todo'
                    WHEN 'done' THEN 'done'
                    ELSE 'active'
                END;
                """);

            migrationBuilder.AddUniqueConstraint(
                name: "AK_BoardStatuses_ProjectId_Key",
                table: "BoardStatuses",
                columns: new[] { "ProjectId", "Key" });

            migrationBuilder.AddCheckConstraint(
                name: "CK_Issues_Priority",
                table: "Issues",
                sql: "\"Priority\" BETWEEN 0 AND 4");

            migrationBuilder.AddCheckConstraint(
                name: "CK_BoardStatuses_Category",
                table: "BoardStatuses",
                sql: "\"Category\" IN ('todo', 'active', 'done')");

            migrationBuilder.AddForeignKey(
                name: "FK_Issues_BoardStatuses_ProjectId_StatusKey",
                table: "Issues",
                columns: new[] { "ProjectId", "StatusKey" },
                principalTable: "BoardStatuses",
                principalColumns: new[] { "ProjectId", "Key" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Issues_BoardStatuses_ProjectId_StatusKey",
                table: "Issues");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Issues_Priority",
                table: "Issues");

            migrationBuilder.DropUniqueConstraint(
                name: "AK_BoardStatuses_ProjectId_Key",
                table: "BoardStatuses");

            migrationBuilder.DropCheckConstraint(
                name: "CK_BoardStatuses_Category",
                table: "BoardStatuses");

            migrationBuilder.DropColumn(
                name: "Priority",
                table: "Issues");

            migrationBuilder.DropColumn(
                name: "Category",
                table: "BoardStatuses");

            migrationBuilder.CreateIndex(
                name: "IX_BoardStatuses_ProjectId_Key",
                table: "BoardStatuses",
                columns: new[] { "ProjectId", "Key" },
                unique: true);
        }
    }
}
