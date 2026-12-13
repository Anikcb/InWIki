using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace InWiki.Core.Documents.Migrations
{
    /// <inheritdoc />
    public partial class DocumentVisibility : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "PersonId",
                table: "Documents",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Visibility",
                table: "Documents",
                type: "TEXT",
                maxLength: 20,
                nullable: false,
                // Documents uploaded before this were for everyone.
                defaultValue: "Everyone");

            migrationBuilder.CreateIndex(
                name: "IX_Documents_PersonId",
                table: "Documents",
                column: "PersonId");

            migrationBuilder.AddForeignKey(
                name: "FK_Documents_Users_PersonId",
                table: "Documents",
                column: "PersonId",
                principalTable: "Users",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Documents_Users_PersonId",
                table: "Documents");

            migrationBuilder.DropIndex(
                name: "IX_Documents_PersonId",
                table: "Documents");

            migrationBuilder.DropColumn(
                name: "PersonId",
                table: "Documents");

            migrationBuilder.DropColumn(
                name: "Visibility",
                table: "Documents");
        }
    }
}
