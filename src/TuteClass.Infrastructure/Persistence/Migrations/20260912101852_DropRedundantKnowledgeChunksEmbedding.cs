using Microsoft.EntityFrameworkCore.Migrations;
using Pgvector;

#nullable disable

namespace TuteClass.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class DropRedundantKnowledgeChunksEmbedding : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "idx_knowledge_chunks_embedding_hnsw",
                table: "knowledge_chunks");

            migrationBuilder.DropColumn(
                name: "Embedding",
                table: "knowledge_chunks");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Vector>(
                name: "Embedding",
                table: "knowledge_chunks",
                type: "vector(1024)",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "idx_knowledge_chunks_embedding_hnsw",
                table: "knowledge_chunks",
                column: "Embedding")
                .Annotation("Npgsql:IndexMethod", "hnsw")
                .Annotation("Npgsql:IndexOperators", new[] { "vector_cosine_ops" });
        }
    }
}
