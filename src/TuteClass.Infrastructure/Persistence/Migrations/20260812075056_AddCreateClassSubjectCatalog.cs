using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TuteClass.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddCreateClassSubjectCatalog : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                """
                UPDATE "Subjects" AS target
                SET
                    "SubjectName" = catalog."SubjectName",
                    "NormalizedName" = catalog."NormalizedName",
                    "Description" = catalog."Description",
                    "Status" = 'Active',
                    "IsDeleted" = false,
                    "DeletedAt" = NULL,
                    "DeletedByUserId" = NULL,
                    "UpdatedAt" = NOW()
                FROM (VALUES
                    ('33333333-3333-3333-3333-333333333301'::uuid, 'Toán', 'toan', 'Môn Toán'),
                    ('33333333-3333-3333-3333-333333333302'::uuid, 'Vật lý', 'vat ly', 'Môn Vật lý'),
                    ('33333333-3333-3333-3333-333333333303'::uuid, 'Hóa học', 'hoa hoc', 'Môn Hóa học'),
                    ('33333333-3333-3333-3333-333333333304'::uuid, 'Tiếng Anh', 'tieng anh', 'Môn Tiếng Anh'),
                    ('33333333-3333-3333-3333-333333333305'::uuid, 'Ngữ văn', 'ngu van', 'Môn Ngữ văn'),
                    ('33333333-3333-3333-3333-333333333306'::uuid, 'Số học', 'so hoc', 'Môn Số học'),
                    ('33333333-3333-3333-3333-333333333307'::uuid, 'Đại số', 'dai so', 'Môn Đại số'),
                    ('33333333-3333-3333-3333-333333333308'::uuid, 'Đại số và Giải tích', 'dai so va giai tich', 'Môn Đại số và Giải tích'),
                    ('33333333-3333-3333-3333-333333333309'::uuid, 'Giải tích', 'giai tich', 'Môn Giải tích'),
                    ('33333333-3333-3333-3333-333333333310'::uuid, 'Hình học', 'hinh hoc', 'Môn Hình học'),
                    ('33333333-3333-3333-3333-333333333311'::uuid, 'Sinh học', 'sinh hoc', 'Môn Sinh học'),
                    ('33333333-3333-3333-3333-333333333312'::uuid, 'Lịch sử', 'lich su', 'Môn Lịch sử'),
                    ('33333333-3333-3333-3333-333333333313'::uuid, 'Địa lý', 'dia ly', 'Môn Địa lý'),
                    ('33333333-3333-3333-3333-333333333314'::uuid, 'Tin học', 'tin hoc', 'Môn Tin học'),
                    ('33333333-3333-3333-3333-333333333315'::uuid, 'GDCD', 'gdcd', 'Môn Giáo dục công dân'),
                    ('33333333-3333-3333-3333-333333333316'::uuid, 'Công nghệ', 'cong nghe', 'Môn Công nghệ'),
                    ('33333333-3333-3333-3333-333333333317'::uuid, 'Khác', 'khac', 'Môn học khác')
                ) AS catalog("SubjectId", "SubjectName", "NormalizedName", "Description")
                WHERE target."SubjectId" = catalog."SubjectId"
                  AND NOT EXISTS (
                      SELECT 1
                      FROM "Subjects" AS existing
                      WHERE existing."SubjectId" <> target."SubjectId"
                        AND existing."NormalizedName" = catalog."NormalizedName"
                        AND existing."IsDeleted" = false);

                INSERT INTO "Subjects" (
                    "SubjectId",
                    "SubjectName",
                    "NormalizedName",
                    "Description",
                    "Status",
                    "CreatedByUserId",
                    "IsDeleted",
                    "DeletedAt",
                    "DeletedByUserId",
                    "CreatedAt",
                    "UpdatedAt")
                SELECT
                    catalog."SubjectId",
                    catalog."SubjectName",
                    catalog."NormalizedName",
                    catalog."Description",
                    'Active',
                    NULL,
                    false,
                    NULL,
                    NULL,
                    NOW(),
                    NULL
                FROM (VALUES
                    ('33333333-3333-3333-3333-333333333301'::uuid, 'Toán', 'toan', 'Môn Toán'),
                    ('33333333-3333-3333-3333-333333333302'::uuid, 'Vật lý', 'vat ly', 'Môn Vật lý'),
                    ('33333333-3333-3333-3333-333333333303'::uuid, 'Hóa học', 'hoa hoc', 'Môn Hóa học'),
                    ('33333333-3333-3333-3333-333333333304'::uuid, 'Tiếng Anh', 'tieng anh', 'Môn Tiếng Anh'),
                    ('33333333-3333-3333-3333-333333333305'::uuid, 'Ngữ văn', 'ngu van', 'Môn Ngữ văn'),
                    ('33333333-3333-3333-3333-333333333306'::uuid, 'Số học', 'so hoc', 'Môn Số học'),
                    ('33333333-3333-3333-3333-333333333307'::uuid, 'Đại số', 'dai so', 'Môn Đại số'),
                    ('33333333-3333-3333-3333-333333333308'::uuid, 'Đại số và Giải tích', 'dai so va giai tich', 'Môn Đại số và Giải tích'),
                    ('33333333-3333-3333-3333-333333333309'::uuid, 'Giải tích', 'giai tich', 'Môn Giải tích'),
                    ('33333333-3333-3333-3333-333333333310'::uuid, 'Hình học', 'hinh hoc', 'Môn Hình học'),
                    ('33333333-3333-3333-3333-333333333311'::uuid, 'Sinh học', 'sinh hoc', 'Môn Sinh học'),
                    ('33333333-3333-3333-3333-333333333312'::uuid, 'Lịch sử', 'lich su', 'Môn Lịch sử'),
                    ('33333333-3333-3333-3333-333333333313'::uuid, 'Địa lý', 'dia ly', 'Môn Địa lý'),
                    ('33333333-3333-3333-3333-333333333314'::uuid, 'Tin học', 'tin hoc', 'Môn Tin học'),
                    ('33333333-3333-3333-3333-333333333315'::uuid, 'GDCD', 'gdcd', 'Môn Giáo dục công dân'),
                    ('33333333-3333-3333-3333-333333333316'::uuid, 'Công nghệ', 'cong nghe', 'Môn Công nghệ'),
                    ('33333333-3333-3333-3333-333333333317'::uuid, 'Khác', 'khac', 'Môn học khác')
                ) AS catalog("SubjectId", "SubjectName", "NormalizedName", "Description")
                WHERE NOT EXISTS (
                    SELECT 1
                    FROM "Subjects" AS existing
                    WHERE existing."SubjectId" = catalog."SubjectId"
                       OR (
                            existing."NormalizedName" = catalog."NormalizedName"
                            AND existing."IsDeleted" = false))
                ON CONFLICT DO NOTHING;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                """
                DELETE FROM "Subjects" AS subject
                WHERE subject."SubjectId" IN (
                    '33333333-3333-3333-3333-333333333306'::uuid,
                    '33333333-3333-3333-3333-333333333307'::uuid,
                    '33333333-3333-3333-3333-333333333308'::uuid,
                    '33333333-3333-3333-3333-333333333309'::uuid,
                    '33333333-3333-3333-3333-333333333310'::uuid,
                    '33333333-3333-3333-3333-333333333311'::uuid,
                    '33333333-3333-3333-3333-333333333312'::uuid,
                    '33333333-3333-3333-3333-333333333313'::uuid,
                    '33333333-3333-3333-3333-333333333314'::uuid,
                    '33333333-3333-3333-3333-333333333315'::uuid,
                    '33333333-3333-3333-3333-333333333316'::uuid,
                    '33333333-3333-3333-3333-333333333317'::uuid)
                  AND NOT EXISTS (
                      SELECT 1 FROM "Classes" WHERE "Classes"."SubjectId" = subject."SubjectId")
                  AND NOT EXISTS (
                      SELECT 1 FROM "TeacherSubjects" WHERE "TeacherSubjects"."SubjectId" = subject."SubjectId")
                  AND NOT EXISTS (
                      SELECT 1 FROM "Topics" WHERE "Topics"."SubjectId" = subject."SubjectId")
                  AND NOT EXISTS (
                      SELECT 1 FROM "SubjectRequests" WHERE "SubjectRequests"."ApprovedSubjectId" = subject."SubjectId")
                  AND NOT EXISTS (
                      SELECT 1 FROM "QuestionBankItems" WHERE "QuestionBankItems"."SubjectId" = subject."SubjectId");

                UPDATE "Subjects"
                SET
                    "SubjectName" = CASE "SubjectId"
                        WHEN '33333333-3333-3333-3333-333333333302'::uuid THEN 'Lý'
                        WHEN '33333333-3333-3333-3333-333333333303'::uuid THEN 'Hóa'
                        WHEN '33333333-3333-3333-3333-333333333304'::uuid THEN 'Anh'
                        WHEN '33333333-3333-3333-3333-333333333305'::uuid THEN 'Văn'
                    END,
                    "NormalizedName" = CASE "SubjectId"
                        WHEN '33333333-3333-3333-3333-333333333302'::uuid THEN 'ly'
                        WHEN '33333333-3333-3333-3333-333333333303'::uuid THEN 'hoa'
                        WHEN '33333333-3333-3333-3333-333333333304'::uuid THEN 'anh'
                        WHEN '33333333-3333-3333-3333-333333333305'::uuid THEN 'van'
                    END,
                    "UpdatedAt" = NOW()
                WHERE "SubjectId" IN (
                    '33333333-3333-3333-3333-333333333302'::uuid,
                    '33333333-3333-3333-3333-333333333303'::uuid,
                    '33333333-3333-3333-3333-333333333304'::uuid,
                    '33333333-3333-3333-3333-333333333305'::uuid);
                """);
        }
    }
}
