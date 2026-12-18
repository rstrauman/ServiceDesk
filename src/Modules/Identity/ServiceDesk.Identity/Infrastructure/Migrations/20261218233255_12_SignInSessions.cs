using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ServiceDesk.Identity.Infrastructure.Migrations
{
    /// <inheritdoc />
    internal partial class _12_SignInSessions : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_AuthAuditLog_EventType",
                schema: "identity",
                table: "AuthAuditLog");

            migrationBuilder.CreateTable(
                name: "DataProtectionKeys",
                schema: "identity",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    FriendlyName = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    Xml = table.Column<string>(type: "nvarchar(max)", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DataProtectionKeys", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "Sessions",
                schema: "identity",
                columns: table => new
                {
                    Id = table.Column<byte[]>(type: "binary(32)", fixedLength: true, maxLength: 32, nullable: false),
                    UserId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Ticket = table.Column<byte[]>(type: "varbinary(max)", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "datetime2(3)", nullable: false),
                    LastSeenAt = table.Column<DateTime>(type: "datetime2(3)", nullable: false),
                    ExpiresAt = table.Column<DateTime>(type: "datetime2(3)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Sessions", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Sessions_Users_UserId",
                        column: x => x.UserId,
                        principalSchema: "identity",
                        principalTable: "Users",
                        principalColumn: "Id");
                });

            migrationBuilder.AddCheckConstraint(
                name: "CK_AuthAuditLog_EventType",
                schema: "identity",
                table: "AuthAuditLog",
                sql: "[EventType] IN ('LoginSucceeded', 'LoginFailed', 'LockedOut', 'Logout', 'PasswordResetRequested', 'PasswordResetCompleted', 'InvitationSent', 'InvitationAccepted', 'RoleChanged', 'UserDeactivated', 'UserReactivated')");

            migrationBuilder.CreateIndex(
                name: "IX_Sessions_ExpiresAt",
                schema: "identity",
                table: "Sessions",
                column: "ExpiresAt");

            migrationBuilder.CreateIndex(
                name: "IX_Sessions_UserId",
                schema: "identity",
                table: "Sessions",
                column: "UserId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "DataProtectionKeys",
                schema: "identity");

            migrationBuilder.DropTable(
                name: "Sessions",
                schema: "identity");

            migrationBuilder.DropCheckConstraint(
                name: "CK_AuthAuditLog_EventType",
                schema: "identity",
                table: "AuthAuditLog");

            migrationBuilder.AddCheckConstraint(
                name: "CK_AuthAuditLog_EventType",
                schema: "identity",
                table: "AuthAuditLog",
                sql: "[EventType] IN ('LoginSucceeded', 'LoginFailed', 'LockedOut', 'PasswordResetRequested', 'PasswordResetCompleted', 'InvitationSent', 'InvitationAccepted', 'RoleChanged', 'UserDeactivated', 'UserReactivated')");
        }
    }
}
