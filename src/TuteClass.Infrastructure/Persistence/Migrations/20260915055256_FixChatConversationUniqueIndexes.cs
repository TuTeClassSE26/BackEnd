using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TuteClass.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class FixChatConversationUniqueIndexes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_ChatMembershipPeriods_ConversationId_UserId",
                table: "ChatMembershipPeriods");

            migrationBuilder.DropIndex(
                name: "IX_ChatConversations_ClassId",
                table: "ChatConversations");

            migrationBuilder.CreateIndex(
                name: "IX_ChatMembershipPeriods_ConversationId_UserId_StartSequence",
                table: "ChatMembershipPeriods",
                columns: new[] { "ConversationId", "UserId", "StartSequence" },
                filter: "\"IsDeleted\" = false");

            migrationBuilder.CreateIndex(
                name: "UX_ChatMembershipPeriods_Open",
                table: "ChatMembershipPeriods",
                columns: new[] { "ConversationId", "UserId" },
                unique: true,
                filter: "\"EndSequence\" IS NULL AND \"IsDeleted\" = false");

            migrationBuilder.CreateIndex(
                name: "IX_ChatConversations_ClassId_Kind",
                table: "ChatConversations",
                columns: new[] { "ClassId", "Kind" },
                filter: "\"IsDeleted\" = false");

            migrationBuilder.CreateIndex(
                name: "UX_ChatConversations_Class_ClassId",
                table: "ChatConversations",
                column: "ClassId",
                unique: true,
                filter: "\"Kind\" = 'Class' AND \"IsDeleted\" = false");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_ChatMembershipPeriods_ConversationId_UserId_StartSequence",
                table: "ChatMembershipPeriods");

            migrationBuilder.DropIndex(
                name: "UX_ChatMembershipPeriods_Open",
                table: "ChatMembershipPeriods");

            migrationBuilder.DropIndex(
                name: "IX_ChatConversations_ClassId_Kind",
                table: "ChatConversations");

            migrationBuilder.DropIndex(
                name: "UX_ChatConversations_Class_ClassId",
                table: "ChatConversations");

            migrationBuilder.CreateIndex(
                name: "IX_ChatMembershipPeriods_ConversationId_UserId",
                table: "ChatMembershipPeriods",
                columns: new[] { "ConversationId", "UserId" },
                unique: true,
                filter: "\"IsDeleted\" = false");

            migrationBuilder.CreateIndex(
                name: "IX_ChatConversations_ClassId",
                table: "ChatConversations",
                column: "ClassId",
                unique: true,
                filter: "\"IsDeleted\" = false");
        }
    }
}
