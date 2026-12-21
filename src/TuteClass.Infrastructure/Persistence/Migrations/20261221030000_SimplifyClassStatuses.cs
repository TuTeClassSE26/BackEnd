using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using TuteClass.Infrastructure.Persistence;

#nullable disable

namespace TuteClass.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// Trạng thái lớp chỉ còn Active / Completed / Cancelled: lớp Draft cũ thành Active, lớp Archived cũ thành Completed.
    /// Chỉ đổi dữ liệu, không đổi schema.
    /// </summary>
    [DbContext(typeof(ApplicationDbContext))]
    [Migration("20261221030000_SimplifyClassStatuses")]
    public partial class SimplifyClassStatuses : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""UPDATE "Classes" SET "Status" = 'Active' WHERE "Status" = 'Draft';""");
            migrationBuilder.Sql("""UPDATE "Classes" SET "Status" = 'Completed' WHERE "Status" = 'Archived';""");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Không thể phân biệt lại lớp Draft/Archived cũ; trạng thái mới vẫn là giá trị hợp lệ nên giữ nguyên.
        }
    }
}
