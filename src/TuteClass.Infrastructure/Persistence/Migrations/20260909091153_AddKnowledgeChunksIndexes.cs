using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TuteClass.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddKnowledgeChunksIndexes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateIndex(
                name: "idx_knowledge_chunks_doc_type",
                table: "knowledge_chunks",
                column: "DocType");

            migrationBuilder.CreateIndex(
                name: "idx_knowledge_chunks_metadata_gin",
                table: "knowledge_chunks",
                column: "Metadata")
                .Annotation("Npgsql:IndexMethod", "gin");

            migrationBuilder.CreateIndex(
                name: "idx_knowledge_chunks_subject_grade",
                table: "knowledge_chunks",
                columns: new[] { "Subject", "Grade" });

            migrationBuilder.Sql(@"
                CREATE INDEX IF NOT EXISTS idx_knowledge_chunks_meta_prob_hash 
                ON knowledge_chunks ((""Metadata""->>'normalized_problem_hash')) 
                WHERE (""Metadata""->>'normalized_problem_hash') IS NOT NULL;

                CREATE INDEX IF NOT EXISTS idx_knowledge_chunks_meta_sol_hash 
                ON knowledge_chunks ((""Metadata""->>'normalized_solution_hash')) 
                WHERE (""Metadata""->>'normalized_solution_hash') IS NOT NULL;
            ");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(@"
                DROP INDEX IF EXISTS idx_knowledge_chunks_meta_prob_hash;
                DROP INDEX IF EXISTS idx_knowledge_chunks_meta_sol_hash;
            ");

            migrationBuilder.DropIndex(
                name: "idx_knowledge_chunks_doc_type",
                table: "knowledge_chunks");

            migrationBuilder.DropIndex(
                name: "idx_knowledge_chunks_metadata_gin",
                table: "knowledge_chunks");

            migrationBuilder.DropIndex(
                name: "idx_knowledge_chunks_subject_grade",
                table: "knowledge_chunks");
        }
    }
}
