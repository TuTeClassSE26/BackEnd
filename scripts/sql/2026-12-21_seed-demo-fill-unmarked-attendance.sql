-- Điểm danh bù cho các buổi học đã diễn ra nhưng chưa có Lesson/Attendance trong các lớp có student1..10
-- (vd. "Toán 10 Demo"): trước đây các buổi này bị tính vào mẫu số "buổi đã học" nhưng không phải có mặt/nghỉ,
-- làm thống kê học tập ra "Nghỉ 0" mà chuyên cần chỉ 85%.
-- Có mặt cho mọi học sinh đang học, ~10% nghỉ (trừ student1). Idempotent: chỉ đụng buổi chưa có Lesson.
BEGIN;
CREATE TEMP TABLE todo ON COMMIT DROP AS
SELECT s."SessionId", s."ClassId", s."StartDateTime", s."EndDateTime", md5('seed-fill-lesson-' || s."SessionId")::uuid AS lesson_id
FROM "ClassSessions" s
WHERE NOT s."IsDeleted" AND s."Status" <> 'Cancelled' AND s."EndDateTime" < now()
  AND NOT EXISTS (SELECT 1 FROM "Lessons" l WHERE l."SessionId" = s."SessionId")
  AND s."ClassId" IN (SELECT cs."ClassId" FROM "ClassStudents" cs
        WHERE cs."Status" = 'Active'
          AND cs."StudentId" BETWEEN '22222222-2222-2222-2222-222222222202' AND '22222222-2222-2222-2222-22222222220b');

INSERT INTO "Lessons" ("LessonId","SessionId","Title","IsDeleted","CreatedAt","AttendanceOpenedAt","AttendanceSavedAt","AttendanceVersion")
SELECT lesson_id, "SessionId", 'Buổi học ngày ' || to_char("StartDateTime" AT TIME ZONE 'Asia/Ho_Chi_Minh', 'DD/MM'),
       false, "StartDateTime", "StartDateTime" + interval '5 minutes', "EndDateTime", 1
FROM todo;

INSERT INTO "Attendance" ("AttendanceId","LessonId","StudentId","Status","Reason","CheckedAt","IsDeleted","CreatedAt")
SELECT md5('seed-fill-att-' || t.lesson_id || cs."StudentId")::uuid, t.lesson_id, cs."StudentId",
       CASE WHEN cs."StudentId" <> '22222222-2222-2222-2222-222222222202'
             AND get_byte(decode(md5(t.lesson_id::text || cs."StudentId"::text), 'hex'), 0) % 10 = 0 THEN 'Absent' ELSE 'Present' END,
       CASE WHEN cs."StudentId" <> '22222222-2222-2222-2222-222222222202'
             AND get_byte(decode(md5(t.lesson_id::text || cs."StudentId"::text), 'hex'), 0) % 10 = 0 THEN 'Việc gia đình' END,
       t."EndDateTime", false, t."StartDateTime"
FROM todo t JOIN "ClassStudents" cs ON cs."ClassId" = t."ClassId" AND cs."Status" = 'Active';

SELECT count(*) AS buoi_duoc_diem_danh FROM todo;
COMMIT;
