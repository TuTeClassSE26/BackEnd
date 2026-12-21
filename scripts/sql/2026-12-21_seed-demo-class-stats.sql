-- =============================================================================
-- Seed dữ liệu demo cho trang Admin > Quản lý lớp học (chỉ dùng cho demo / test).
--
-- Làm đầy: "Lớp mở mới theo tháng" (2025 và 2026), "Môn học theo tháng", "Cơ cấu lớp mở trong năm",
-- các thẻ Lớp mở mới / Hoàn thành / Đã huỷ và so sánh với năm trước.
--
-- Cách chạy (PostgreSQL, trên VPS):
--   docker exec -i <postgres-container> psql -U <user> -d <db> -v ON_ERROR_STOP=1 \
--     < 2026-12-21_seed-demo-class-stats.sql
--
-- Tính chất: một transaction, idempotent (ID sinh từ md5 + ON CONFLICT DO NOTHING), chỉ THÊM dòng mới.
-- Độc lập với 2026-12-21_seed-demo-revenue-data.sql (tự thêm giáo viên / học sinh demo còn thiếu).
--
-- Sinh ra:
--   * 8 giáo viên + 40 học sinh demo đăng ký rải từ 1/2025 đến 6/2026 (email dạng tenkhongdau{số}@gmail.com).
--   * 91 lớp demo (44 lớp năm 2025, 47 lớp năm 2026) mở rải theo mùa (cao điểm tháng 8-9), nhiều môn / khối.
--   * Lớp cũ phần lớn Hoàn thành, một ít Đã huỷ (có lý do), lớp mới còn Hoạt động.
--   * Mọi lớp demo miễn phí (Free) để không sinh hóa đơn học phí.
-- =============================================================================

BEGIN;

CREATE FUNCTION pg_temp.h(k text) RETURNS int LANGUAGE sql IMMUTABLE AS
$$ SELECT abs(('x' || substr(md5(k), 1, 7))::bit(28)::int) $$;

CREATE FUNCTION pg_temp.vn(d timestamp) RETURNS timestamptz LANGUAGE sql IMMUTABLE AS
$$ SELECT d AT TIME ZONE 'Asia/Ho_Chi_Minh' $$;

-- Email trông như thật: tên không dấu + số thứ tự, domain gmail.com.
CREATE FUNCTION pg_temp.mail(full_name text, idx int) RETURNS text LANGUAGE sql IMMUTABLE AS
$$ SELECT translate(lower(replace(full_name, ' ', '')), 'àáảãạăằắẳẵặâầấẩẫậèéẻẽẹêềếểễệìíỉĩịòóỏõọôồốổỗộơờớởỡợùúủũụưừứửữựỳýỷỹỵđ', 'aaaaaaaaaaaaaaaaaeeeeeeeeeeeiiiiiooooooooooooooooouuuuuuuuuuuyyyyyd') || idx || '@gmail.com' $$;

-- -----------------------------------------------------------------------------
-- 1. Giáo viên và học sinh demo đăng ký từ trước tháng 7/2026
-- -----------------------------------------------------------------------------
CREATE TEMP TABLE early_teachers (idx int PRIMARY KEY, full_name text, created timestamptz) ON COMMIT DROP;
INSERT INTO early_teachers VALUES
    (11, 'Trương Hải Đăng',   pg_temp.vn('2025-01-10 09:00')),
    (12, 'Lý Thanh Hương',    pg_temp.vn('2025-03-05 10:30')),
    (13, 'Mai Văn Quý',       pg_temp.vn('2025-05-20 14:00')),
    (14, 'Phan Bích Ngọc',    pg_temp.vn('2025-07-15 08:15')),
    (15, 'Đinh Quang Vinh',   pg_temp.vn('2025-08-10 16:40')),
    (16, 'Cao Thị Mỹ Duyên',  pg_temp.vn('2025-10-02 11:20')),
    (17, 'Tạ Minh Khôi',      pg_temp.vn('2026-01-12 09:45')),
    (18, 'Hồ Thùy Dương',     pg_temp.vn('2026-04-08 13:10'));

INSERT INTO "Users" ("UserId", "RoleId", "FullName", "Email", "Provider", "EmailVerified", "Status", "IsDeleted", "CreatedAt", "UpdatedAt")
SELECT md5('seed-teacher-user-' || idx)::uuid, 2, full_name, pg_temp.mail(full_name, idx),
       'local', true, 'Active', false, created, created
FROM early_teachers
ON CONFLICT DO NOTHING;

INSERT INTO "TeacherProfiles" ("TeacherId", "UserId", "IsVip", "IsDeleted", "CreatedAt", "UpdatedAt")
SELECT md5('seed-teacher-profile-' || idx)::uuid, md5('seed-teacher-user-' || idx)::uuid, false, false, created, created
FROM early_teachers
ON CONFLICT DO NOTHING;

-- 40 học sinh (idx 31..70) đăng ký rải đều 1/2025 -> 6/2026.
CREATE TEMP TABLE early_students (idx int PRIMARY KEY, full_name text, created timestamptz) ON COMMIT DROP;
INSERT INTO early_students
SELECT 30 + g,
       (ARRAY['Nguyễn','Trần','Lê','Phạm','Hoàng','Vũ','Đặng','Bùi','Đỗ','Ngô'])[1 + g % 10] || ' ' ||
       (ARRAY['Anh','Bảo','Châu','Đạt','Giang','Hà','Khánh','Linh','Minh','Nhi','Phương','Quỳnh','Sang','Trang','Việt','Yến'])[1 + pg_temp.h('hs' || g) % 16],
       pg_temp.vn((timestamp '2025-01-08 09:00' + (g * 12 * interval '1 day') + ((g % 9) * interval '1 hour')))
FROM generate_series(1, 40) g;

INSERT INTO "Users" ("UserId", "RoleId", "FullName", "Email", "Provider", "EmailVerified", "Status", "IsDeleted", "CreatedAt", "UpdatedAt")
SELECT md5('seed-student-user-' || idx)::uuid, 3, full_name, pg_temp.mail(full_name, idx),
       'local', true, 'Active', false, created, created
FROM early_students
ON CONFLICT DO NOTHING;

INSERT INTO "StudentProfiles" ("StudentId", "UserId", "IsDeleted", "CreatedAt", "UpdatedAt")
SELECT md5('seed-student-profile-' || idx)::uuid, md5('seed-student-user-' || idx)::uuid, false, created, created
FROM early_students
ON CONFLICT DO NOTHING;

-- -----------------------------------------------------------------------------
-- 2. Lớp demo: số lớp mở mỗi tháng (mùa vụ: cao điểm tháng 8-9 và đầu năm)
-- -----------------------------------------------------------------------------
CREATE TEMP TABLE class_plan (y int, m int, n int) ON COMMIT DROP;
INSERT INTO class_plan VALUES
    (2025,1,3),(2025,2,2),(2025,3,2),(2025,4,2),(2025,5,2),(2025,6,3),(2025,7,4),(2025,8,7),(2025,9,8),(2025,10,4),(2025,11,3),(2025,12,4),
    (2026,1,4),(2026,2,3),(2026,3,2),(2026,4,2),(2026,5,3),(2026,6,4),(2026,7,5),(2026,8,9),(2026,9,10),(2026,10,5);

CREATE TEMP TABLE seed_class AS
WITH slots AS (
    SELECT row_number() OVER (ORDER BY p.y, p.m, g) AS n, p.y, p.m, g,
           pg_temp.vn(make_timestamp(p.y, p.m, 1 + pg_temp.h('day' || p.y || '-' || p.m || '-' || g) % 27,
                                     8 + pg_temp.h('hour' || p.y || '-' || p.m || '-' || g) % 10, 0, 0)) AS created
    FROM class_plan p, generate_series(1, p.n) g
), typed AS (
    SELECT s.*,
           -- môn: Toán chiếm nhiều nhất
           (ARRAY['Toán','Toán','Toán','Toán','Tiếng Anh','Tiếng Anh','Vật lý','Hóa học','Ngữ văn','Ngữ văn','Lịch sử','Sinh học','Tin học','Khác'])
               [1 + pg_temp.h('subj' || s.n) % 14] AS subject_name,
           (ARRAY['Grade6','Grade7','Grade8','Grade9','Grade9','Grade9','Grade10','Grade10','Grade11','Grade12','Grade12','University','University','College'])
               [1 + pg_temp.h('grade' || s.n) % 14] AS grade_level,
           4 + pg_temp.h('size' || s.n) % 13 AS student_count,
           pg_temp.h('status' || s.n) % 100 AS r,
           (extract(year FROM age(timestamptz '2026-12-20 12:00+00', s.created)) * 12
            + extract(month FROM age(timestamptz '2026-12-20 12:00+00', s.created)))::int AS age_months
    FROM slots s
)
SELECT t.*,
       CASE
           WHEN t.age_months >= 4 AND t.r < 70 THEN 'Completed'
           WHEN t.age_months >= 4 AND t.r < 78 THEN 'Cancelled'
           WHEN t.age_months >= 1 AND t.r < 5  THEN 'Cancelled'
           ELSE 'Active'
       END AS status
FROM typed t;

ALTER TABLE seed_class ADD COLUMN closed_at timestamptz, ADD COLUMN teacher_profile uuid, ADD COLUMN subject_id uuid, ADD COLUMN class_name text;
UPDATE seed_class SET closed_at = CASE status
    WHEN 'Completed' THEN created + ((3 + pg_temp.h('close' || n) % 2) * interval '1 month')
    WHEN 'Cancelled' THEN created + ((1 + pg_temp.h('close' || n) % 3) * interval '1 week' * 2)
    ELSE created END;
-- Giáo viên: một giáo viên demo đã đăng ký trước ngày mở lớp (xoay vòng theo số thứ tự).
UPDATE seed_class c SET teacher_profile = (
    SELECT x."TeacherId" FROM (
        SELECT tp."TeacherId", row_number() OVER (ORDER BY u."UserId") AS rn, count(*) OVER () AS cnt
        FROM "Users" u JOIN "TeacherProfiles" tp ON tp."UserId" = u."UserId"
        WHERE u."UserId" IN (SELECT md5('seed-teacher-user-' || g)::uuid FROM generate_series(1, 18) g) AND u."CreatedAt" <= c.created) x
    WHERE x.rn = 1 + pg_temp.h('teacher' || c.n) % x.cnt);
UPDATE seed_class c SET subject_id = s."SubjectId" FROM "Subjects" s WHERE s."SubjectName" = c.subject_name AND NOT s."IsDeleted";
UPDATE seed_class SET class_name = subject_name || ' ' ||
    CASE WHEN grade_level ~ '^Grade' THEN regexp_replace(grade_level, 'Grade', '')
         WHEN grade_level = 'University' THEN 'ĐH' ELSE 'CĐ' END || ' - Nhóm ' || n;

DELETE FROM seed_class WHERE teacher_profile IS NULL OR subject_id IS NULL;

INSERT INTO "Classes" ("ClassId", "TeacherId", "SubjectId", "ClassName", "Description", "FeeType", "FeeAmount", "Status", "IsDeleted",
    "CreatedAt", "UpdatedAt", "GradeLevel", "NormalizedClassName", "CancelReason")
SELECT md5('seed-class-' || n)::uuid, teacher_profile, subject_id, class_name, '[seed] lớp demo cho thống kê admin', 'Free', 0, status, false,
       created, closed_at, grade_level, upper(class_name),
       CASE WHEN status = 'Cancelled'
            THEN (ARRAY['Không đủ học sinh đăng ký','Giáo viên bận lịch','Trùng lịch với lớp khác','Học sinh chuyển sang lớp khác'])[1 + pg_temp.h('why' || n) % 4]
       END
FROM seed_class
ON CONFLICT DO NOTHING;

-- Học sinh trong lớp: cửa sổ liên tiếp trong danh sách học sinh demo (không trùng trong cùng một lớp).
INSERT INTO "ClassStudents" ("ClassStudentId", "ClassId", "StudentId", "JoinedAt", "Status", "IsDeleted", "CreatedAt", "UpdatedAt")
SELECT md5('seed-class-student-' || c.n || '-' || p.rn)::uuid, md5('seed-class-' || c.n)::uuid, p."StudentId",
       LEAST(c.created + ((p.rn % 5 + 1) * interval '1 day'), timestamptz '2026-12-20 12:00+00'), 'Active', false,
       c.created, c.created
FROM seed_class c
JOIN (SELECT sp."StudentId", row_number() OVER (ORDER BY u."CreatedAt", u."UserId") - 1 AS rn, count(*) OVER () AS total
      FROM "StudentProfiles" sp JOIN "Users" u ON u."UserId" = sp."UserId"
      WHERE u."UserId" IN (SELECT md5('seed-student-user-' || g)::uuid FROM generate_series(1, 70) g)) p
  ON ((p.rn - pg_temp.h('start' || c.n)) % p.total + p.total) % p.total < c.student_count
WHERE c.status <> 'Cancelled' OR pg_temp.h('keep' || c.n || p.rn) % 3 = 0
ON CONFLICT DO NOTHING;

-- (rn dùng để đặt JoinedAt; hàm trên chọn đúng student_count học sinh liên tiếp tính từ vị trí ngẫu nhiên.)

SELECT 'lớp demo' AS what, count(*) FROM "Classes" WHERE "Description" = '[seed] lớp demo cho thống kê admin'
UNION ALL SELECT '  - Completed', count(*) FROM "Classes" WHERE "Description" = '[seed] lớp demo cho thống kê admin' AND "Status" = 'Completed'
UNION ALL SELECT '  - Cancelled', count(*) FROM "Classes" WHERE "Description" = '[seed] lớp demo cho thống kê admin' AND "Status" = 'Cancelled'
UNION ALL SELECT '  - Active', count(*) FROM "Classes" WHERE "Description" = '[seed] lớp demo cho thống kê admin' AND "Status" = 'Active'
UNION ALL SELECT 'học sinh trong lớp demo', count(*) FROM "ClassStudents" WHERE "ClassId" IN (SELECT "ClassId" FROM "Classes" WHERE "Description" = '[seed] lớp demo cho thống kê admin');

COMMIT;

-- =============================================================================
-- Gỡ dữ liệu seed này (chạy tay nếu cần):
--
--   BEGIN;
--   DELETE FROM "ClassStudents" WHERE "ClassId" IN (SELECT "ClassId" FROM "Classes" WHERE "Description" = '[seed] lớp demo cho thống kê admin');
--   DELETE FROM "Classes" WHERE "Description" = '[seed] lớp demo cho thống kê admin';
--   -- Giáo viên / học sinh demo (cùng dùng với kịch bản doanh thu) chỉ xóa khi đã gỡ kịch bản doanh thu:
--   --   xem phần "Gỡ" cuối 2026-12-21_seed-demo-revenue-data.sql
--   COMMIT;
-- =============================================================================
