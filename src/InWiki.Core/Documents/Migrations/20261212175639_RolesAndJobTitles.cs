using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace InWiki.Core.Documents.Migrations
{
    /// <inheritdoc />
    public partial class RolesAndJobTitles : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "JobTitle",
                table: "Users",
                type: "TEXT",
                maxLength: 100,
                nullable: true);

            // The old roles were job titles. Keep them as the job title and map them to permissions:
            // CEO and CTO managed users -> Admin, HR managed documents -> Editor, Employee -> Member.
            migrationBuilder.Sql("""
                UPDATE "Users" SET "JobTitle" = CASE "Role"
                    WHEN 'Ceo' THEN 'CEO' WHEN 'Cto' THEN 'CTO' WHEN 'Hr' THEN 'HR' ELSE NULL END;
                UPDATE "Users" SET "Role" = CASE "Role"
                    WHEN 'Ceo' THEN 'Admin' WHEN 'Cto' THEN 'Admin' WHEN 'Hr' THEN 'Editor' ELSE 'Member' END;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                UPDATE "Users" SET "Role" = CASE "Role"
                    WHEN 'Admin' THEN 'Ceo' WHEN 'Editor' THEN 'Hr' ELSE 'Employee' END;
                """);

            migrationBuilder.DropColumn(
                name: "JobTitle",
                table: "Users");
        }
    }
}
