using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TuteClass.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddKnowledgeChunkContentHashUniqueIndex : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Reconcile the stale baseline without failing on databases already repaired.
            migrationBuilder.Sql("""
                ALTER TABLE "ExamImportQuestionCorrections"
                ADD COLUMN IF NOT EXISTS "Rubric" text;
                """);

            migrationBuilder.Sql("""
                CREATE UNIQUE INDEX IF NOT EXISTS "uq_knowledge_chunks_content_hash"
                ON "knowledge_chunks" ("ContentHash");

                DO $$
                BEGIN
                    IF NOT EXISTS (
                        SELECT 1
                        FROM pg_index i
                        JOIN pg_attribute a ON a.attrelid = i.indrelid AND a.attnum = i.indkey[0]
                        WHERE i.indexrelid = to_regclass('"uq_knowledge_chunks_content_hash"')
                          AND i.indrelid = '"knowledge_chunks"'::regclass
                          AND i.indisunique AND i.indisvalid AND i.indisready
                          AND i.indnatts = 1 AND i.indpred IS NULL AND i.indexprs IS NULL
                          AND a.attname = 'ContentHash'
                    ) THEN
                        RAISE EXCEPTION 'uq_knowledge_chunks_content_hash exists with an incompatible definition; expected a valid unique index on knowledge_chunks(ContentHash).';
                    END IF;
                END $$;

                DROP INDEX IF EXISTS "idx_knowledge_chunks_content_hash";
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Preserve the unique index because it may predate this migration.

            // Preserve rubric data; the column may predate this index migration.

            migrationBuilder.Sql("""
                CREATE INDEX IF NOT EXISTS "idx_knowledge_chunks_content_hash"
                ON "knowledge_chunks" ("ContentHash");
                """);
        }
    }
}
