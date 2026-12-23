using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Pgvector;

#nullable disable

namespace TuteClass.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddKnowledgeChunkEmbeddingsDualIndex : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "knowledge_chunk_embeddings",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false, defaultValueSql: "gen_random_uuid()"),
                    KnowledgeChunkId = table.Column<Guid>(type: "uuid", nullable: false),
                    EmbeddingVersion = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    ModelName = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    Dimensions = table.Column<int>(type: "integer", nullable: false),
                    Embedding = table.Column<Vector>(type: "vector(1024)", nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "NOW()"),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "NOW()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_knowledge_chunk_embeddings", x => x.Id);
                    table.ForeignKey(
                        name: "FK_knowledge_chunk_embeddings_knowledge_chunks_KnowledgeChunkId",
                        column: x => x.KnowledgeChunkId,
                        principalTable: "knowledge_chunks",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "idx_knowledge_chunk_embeddings_hnsw",
                table: "knowledge_chunk_embeddings",
                column: "Embedding")
                .Annotation("Npgsql:IndexMethod", "hnsw")
                .Annotation("Npgsql:IndexOperators", new[] { "vector_cosine_ops" });

            migrationBuilder.CreateIndex(
                name: "idx_knowledge_chunk_embeddings_version_model",
                table: "knowledge_chunk_embeddings",
                columns: new[] { "EmbeddingVersion", "ModelName" });

            migrationBuilder.CreateIndex(
                name: "ux_knowledge_chunk_embeddings_chunk_version",
                table: "knowledge_chunk_embeddings",
                columns: new[] { "KnowledgeChunkId", "EmbeddingVersion" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "knowledge_chunk_embeddings");
        }
    }
}
