using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Messenger.Infrastructure.Migrations;

/// <inheritdoc />
public partial class _20261222142304_AddIdentityUserLink : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(
            name: "IdentityUserId",
            table: "Users",
            type: "text",
            nullable: true);

        migrationBuilder.CreateIndex(
            name: "IX_Users_IdentityUserId",
            table: "Users",
            column: "IdentityUserId",
            unique: true);

        migrationBuilder.AddForeignKey(
            name: "FK_Users_AspNetUsers_IdentityUserId",
            table: "Users",
            column: "IdentityUserId",
            principalTable: "AspNetUsers",
            principalColumn: "Id",
            onDelete: ReferentialAction.Restrict);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropForeignKey(
            name: "FK_Users_AspNetUsers_IdentityUserId",
            table: "Users");

        migrationBuilder.DropIndex(
            name: "IX_Users_IdentityUserId",
            table: "Users");

        migrationBuilder.DropColumn(
            name: "IdentityUserId",
            table: "Users");
    }
}
