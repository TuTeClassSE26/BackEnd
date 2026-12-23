-- =====================================================================================
-- Seed demo: dữ liệu học tập cho 10 học sinh student1..student10 trong lớp Toán 9A.
-- Mục tiêu: trang "Thống kê học tập" của học sinh (tổng quan) và trang "Đánh giá học sinh"
-- không còn trống / chỉ có 1 điểm trên biểu đồ.
--
-- Cách làm (chỉ INSERT dữ liệu mới, không sửa bài đã có):
--   * Nhân bản 10 đề trắc nghiệm demo (a1..a10 của StudentAssessmentDemoSeeder) thành 10 đề mới
--     rải từ 12/08 đến 16/12/2026. 6 đề đầu (tháng 8-10) để biểu đồ điểm theo tháng có nhiều điểm;
--     4 đề cuối (24/11, 01/12, 08/12, 15/12) nằm trong khoảng "30 ngày" và gắn vào buổi học thật.
--   * Bài làm của mỗi học sinh được SAO CHÉP đáp án từng câu từ bài làm của chính học sinh đó ở đề gốc,
--     nên điểm và điểm mạnh/yếu theo chương, theo mức độ nhận thức vẫn đúng persona
--     (Minh Anh giỏi, Ngọc Lan yếu, Thảo Vy tiến bộ, Mai Chi chỉ làm 2 bài đầu, Gia Hân không làm bài...).
--   * Thêm một ít buổi nghỉ (Absent) cho nhóm học sinh yếu/ít đi học cho khớp đánh giá.
--
-- Idempotent: chạy lại sẽ xóa các đề nhân bản (ID md5('seed-learn-...')) rồi tạo lại.
-- Gỡ bỏ: xem cuối file.
-- Chạy: psql -v ON_ERROR_STOP=1 -f 2026-12-21_seed-demo-student-learning.sql
-- =====================================================================================
BEGIN;

-- ---- cấu hình: đề gốc -> đề mới ------------------------------------------------------
CREATE TEMP TABLE spec (k int, tpl uuid, title text, day date, link_day date) ON COMMIT DROP;
INSERT INTO spec VALUES
 (1,  '47767595-b6a5-6049-a703-1c4bc5423604', 'KT 15'' — Ôn tập phương trình đầu năm',            '2026-08-12', NULL),
 (2,  '2c2055e4-5056-7847-b9b5-c3bf811842a4', 'KT 15'' — Phương trình bậc nhất hai ẩn',           '2026-08-26', NULL),
 (3,  'e3809581-5c0a-d943-a436-dbfabf30ff70', 'KT — Hệ phương trình bậc nhất hai ẩn (Đề 2)',      '2026-09-09', NULL),
 (4,  'd49eedc9-0072-bb48-aaa8-c5800c0b79eb', 'KT — Bất đẳng thức cơ bản',                        '2026-09-23', NULL),
 (5,  '91c0485c-a020-5c45-bad1-5f8f00055ebb', 'KT 15'' — Bất phương trình bậc nhất một ẩn',       '2026-10-07', NULL),
 (6,  '5edbb3c4-4e72-3c4b-bfce-a827a43ae6fe', 'Kiểm tra giữa kỳ I — Chương 1–2',                  '2026-10-21', NULL),
 (7,  '5d7ec3ed-a895-4c4c-b4fb-33c889571b26', 'KT 15'' — Căn bậc hai (Đề 2)',                     '2026-11-24', '2026-11-28'),
 (8,  '3484b6c1-2505-2d4d-984d-24fe7d7ae6e7', 'KT — Biến đổi căn thức bậc hai',                   '2026-12-01', '2026-12-05'),
 (9,  '943b6332-2ad6-db47-8df8-9271bcb487f7', 'KT — Hệ thức lượng trong tam giác vuông (Đề 2)',   '2026-12-08', '2026-12-09'),
 (10, '2385ae5c-afe1-e44e-9f24-da609039e583', 'KT 15'' — Đường tròn và vị trí tương đối',        '2026-12-15', '2026-12-16');

-- ID mới + thời điểm nộp (đề có link_day lấy theo giờ bắt đầu của buổi học thật + 2 giờ)
CREATE TEMP TABLE plan ON COMMIT DROP AS
SELECT s.k, s.tpl, s.title, md5('seed-learn-asg-' || s.k)::uuid AS new_id,
       sess."SessionId" AS session_id, les."LessonId" AS lesson_id,
       COALESCE(sess."StartDateTime" + interval '2 hours',
                (s.day::timestamp + time '09:30') AT TIME ZONE 'Asia/Ho_Chi_Minh') AS ts
FROM spec s
LEFT JOIN LATERAL (
    SELECT cs."SessionId", cs."StartDateTime" FROM "ClassSessions" cs
    WHERE s.link_day IS NOT NULL AND cs."ClassId" = 'a3b53a6f-749a-4dfe-9436-1e7225529ff1'
      AND NOT cs."IsDeleted" AND cs."Status" <> 'Cancelled'
      AND (cs."StartDateTime" AT TIME ZONE 'Asia/Ho_Chi_Minh')::date = s.link_day
      AND EXISTS (SELECT 1 FROM "Lessons" l WHERE l."SessionId" = cs."SessionId" AND NOT l."IsDeleted")
    ORDER BY cs."StartDateTime" LIMIT 1) sess ON true
LEFT JOIN "Lessons" les ON les."SessionId" = sess."SessionId" AND NOT les."IsDeleted";

-- ---- dọn bản seed trước (nếu có) ---------------------------------------------------
DELETE FROM "StudentAnswers" WHERE "AttemptId" IN
  (SELECT "AttemptId" FROM "AssignmentAttempts" WHERE "AssignmentId" IN (SELECT new_id FROM plan));
DELETE FROM "AssignmentAttempts" WHERE "AssignmentId" IN (SELECT new_id FROM plan);
DELETE FROM "AssignmentQuestionOptions" WHERE "QuestionId" IN
  (SELECT "QuestionId" FROM "AssignmentQuestions" WHERE "AssignmentId" IN (SELECT new_id FROM plan));
DELETE FROM "AssignmentQuestions" WHERE "AssignmentId" IN (SELECT new_id FROM plan);
DELETE FROM "Assignments" WHERE "AssignmentId" IN (SELECT new_id FROM plan);

-- ---- đề ------------------------------------------------------------------------------
INSERT INTO "Assignments"
 ("AssignmentId","ClassId","LessonId","Title","Description","IsExam","AssignmentType","AllowLateSubmission","AI_Generated",
  "Deadline","DurationMinutes","TotalScore","CreatedByTeacherId","Status","IsDeleted","CreatedAt","UpdatedAt",
  "CreatedByUserId","SessionId","ConcurrencyToken","IsRemovedFromBank")
SELECT p.new_id, a."ClassId", p.lesson_id, p.title, a."Description", true, a."AssignmentType", false, false,
       p.ts + interval '3 days', a."DurationMinutes", a."TotalScore", a."CreatedByTeacherId", 'Published', false,
       p.ts - interval '2 days', p.ts - interval '2 days', a."CreatedByUserId", p.session_id, gen_random_uuid(), false
FROM plan p JOIN "Assignments" a ON a."AssignmentId" = p.tpl;

-- ---- câu hỏi + đáp án (giữ nguyên thẻ chương / mức độ nhận thức) -----------------------
CREATE TEMP TABLE qmap ON COMMIT DROP AS
SELECT p.k, q."QuestionId" AS old_q, md5('seed-learn-q-' || p.k || '-' || q."OrderIndex")::uuid AS new_q
FROM plan p JOIN "AssignmentQuestions" q ON q."AssignmentId" = p.tpl AND NOT q."IsDeleted";

INSERT INTO "AssignmentQuestions"
 ("QuestionId","AssignmentId","QuestionType","Content","Score","OrderIndex","IsDeleted","CreatedAt","UpdatedAt","Rubric",
  "TeacherReferenceJson","PublishedQuestionVersion","PublishedSnapshotHash","PublishedVisualOperationId","CognitiveLevel",
  "CurriculumNodeId","TagConfidence","TagConfirmed","TagSource","MatchingText")
SELECT m.new_q, p.new_id, q."QuestionType", q."Content", q."Score", q."OrderIndex", false, p.ts - interval '2 days', NULL, q."Rubric",
       q."TeacherReferenceJson", q."PublishedQuestionVersion", q."PublishedSnapshotHash", q."PublishedVisualOperationId",
       q."CognitiveLevel", q."CurriculumNodeId", q."TagConfidence", q."TagConfirmed", q."TagSource", q."MatchingText"
FROM qmap m JOIN plan p ON p.k = m.k JOIN "AssignmentQuestions" q ON q."QuestionId" = m.old_q;

CREATE TEMP TABLE omap ON COMMIT DROP AS
SELECT m.k, o."OptionId" AS old_o, m.new_q,
       md5('seed-learn-o-' || m.k || '-' || o."OptionId")::uuid AS new_o
FROM qmap m JOIN "AssignmentQuestionOptions" o ON o."QuestionId" = m.old_q AND NOT o."IsDeleted";

INSERT INTO "AssignmentQuestionOptions" ("OptionId","QuestionId","Content","IsCorrect","OrderIndex","IsDeleted","CreatedAt")
SELECT om.new_o, om.new_q, o."Content", o."IsCorrect", o."OrderIndex", false, p.ts - interval '2 days'
FROM omap om JOIN plan p ON p.k = om.k JOIN "AssignmentQuestionOptions" o ON o."OptionId" = om.old_o;

-- ---- bài làm: sao chép từ bài làm của chính học sinh ở đề gốc ---------------------------
CREATE TEMP TABLE amap ON COMMIT DROP AS
SELECT p.k, t."AttemptId" AS old_a, md5('seed-learn-att-' || p.k || '-' || t."StudentId")::uuid AS new_a,
       t."StudentId",
       p.ts + (get_byte(decode(md5(t."StudentId"::text || p.k), 'hex'), 0) % 25) * interval '1 minute' AS submitted,
       18 + get_byte(decode(md5(t."StudentId"::text || p.k), 'hex'), 1) % 10 AS took_min
FROM plan p
JOIN "AssignmentAttempts" t ON t."AssignmentId" = p.tpl AND NOT t."IsDeleted" AND t."Status" = 'Graded'
WHERE t."StudentId" BETWEEN '22222222-2222-2222-2222-222222222202' AND '22222222-2222-2222-2222-22222222220b';

INSERT INTO "AssignmentAttempts"
 ("AttemptId","AssignmentId","StudentId","StartedAt","SubmittedAt","Score","Status","IsDeleted","CreatedAt","ConcurrencyToken",
  "ExpiresAt","ViolationCount","TeacherFeedback","GradesPublishedAt")
SELECT am.new_a, p.new_id, am."StudentId", am.submitted - am.took_min * interval '1 minute', am.submitted, t."Score", 'Graded', false,
       am.submitted - am.took_min * interval '1 minute', gen_random_uuid(),
       am.submitted - am.took_min * interval '1 minute' + interval '30 minutes', 0,
       replace(COALESCE(t."TeacherFeedback", p.title), (SELECT "Title" FROM "Assignments" WHERE "AssignmentId" = p.tpl), p.title),
       am.submitted + interval '30 minutes'
FROM amap am JOIN plan p ON p.k = am.k JOIN "AssignmentAttempts" t ON t."AttemptId" = am.old_a;

INSERT INTO "StudentAnswers"
 ("AnswerId","AttemptId","QuestionId","AnswerText","SelectedOptionId","Score","Feedback","IsDeleted","CreatedAt","UpdatedAt",
  "AiFeedbackJson","AiSuggestedScore","GradedBy","GradingStatus")
SELECT md5('seed-learn-ans-' || am.k || '-' || sa."AnswerId")::uuid, am.new_a, qm.new_q, sa."AnswerText", om.new_o, sa."Score",
       sa."Feedback", false, am.submitted - am.took_min * interval '1 minute', NULL,
       sa."AiFeedbackJson", sa."AiSuggestedScore", sa."GradedBy", sa."GradingStatus"
FROM amap am
JOIN "StudentAnswers" sa ON sa."AttemptId" = am.old_a AND NOT sa."IsDeleted"
JOIN qmap qm ON qm.k = am.k AND qm.old_q = sa."QuestionId"
LEFT JOIN omap om ON om.k = am.k AND om.old_o = sa."SelectedOptionId";

-- ---- buổi nghỉ: khớp persona (số buổi nghỉ mỗi học sinh) --------------------------------
-- Không đụng tới học sinh đã có sẵn vắng mặt (Bảo Khang, Quang Huy) hay Minh Anh (giỏi, đi đủ).
CREATE TEMP TABLE absent_plan (student_id uuid, n int) ON COMMIT DROP;
INSERT INTO absent_plan VALUES
 ('22222222-2222-2222-2222-222222222204', 1),  -- Thảo Vy: tiến bộ
 ('22222222-2222-2222-2222-222222222205', 3),  -- Hoàng Phúc: trung bình
 ('22222222-2222-2222-2222-222222222206', 5),  -- Ngọc Lan: yếu
 ('22222222-2222-2222-2222-222222222208', 4),  -- Mai Chi: dần bỏ học
 ('22222222-2222-2222-2222-222222222209', 1),  -- Đức Anh
 ('22222222-2222-2222-2222-22222222220a', 2),  -- Phương Linh
 ('22222222-2222-2222-2222-22222222220b', 4);  -- Gia Hân: ít đi học

CREATE TEMP TABLE att_rank ON COMMIT DROP AS
SELECT a."AttendanceId", ap.n,
       row_number() OVER (PARTITION BY a."StudentId" ORDER BY md5(a."AttendanceId"::text)) AS rn
FROM "Attendance" a
JOIN absent_plan ap ON ap.student_id = a."StudentId"
JOIN "Lessons" l ON l."LessonId" = a."LessonId"
JOIN "ClassSessions" cs ON cs."SessionId" = l."SessionId"
WHERE NOT a."IsDeleted" AND cs."ClassId" = 'a3b53a6f-749a-4dfe-9436-1e7225529ff1'
  AND cs."EndDateTime" < now() AND cs."Status" <> 'Cancelled'
  AND (a."Status" = 'Present' OR a."Reason" IN ('Nghỉ ốm','Việc gia đình','Đi khám bệnh','Về quê'));

UPDATE "Attendance" a SET "Status" = 'Absent',
       "Reason" = (ARRAY['Nghỉ ốm','Việc gia đình','Đi khám bệnh','Về quê'])[1 + get_byte(decode(md5(a."AttendanceId"::text), 'hex'), 0) % 4]
FROM att_rank r WHERE r."AttendanceId" = a."AttendanceId" AND r.rn <= r.n;
-- chạy lại: trả các buổi nghỉ do seed này tạo nhưng không còn nằm trong top n về Present
UPDATE "Attendance" a SET "Status" = 'Present', "Reason" = NULL
FROM att_rank r WHERE r."AttendanceId" = a."AttendanceId" AND r.rn > r.n AND a."Status" = 'Absent';

-- ---- kiểm tra nhanh -----------------------------------------------------------------------
SELECT to_char(date_trunc('month', t."SubmittedAt" AT TIME ZONE 'Asia/Ho_Chi_Minh'), 'YYYY-MM') AS thang,
       count(*) AS so_bai, round(avg(t."Score" / a."TotalScore" * 10), 2) AS diem_tb_he_10
FROM "AssignmentAttempts" t JOIN "Assignments" a USING ("AssignmentId")
WHERE a."ClassId" = 'a3b53a6f-749a-4dfe-9436-1e7225529ff1' AND t."Status" = 'Graded' AND NOT t."IsDeleted" AND a."IsExam"
  AND t."StudentId" BETWEEN '22222222-2222-2222-2222-222222222202' AND '22222222-2222-2222-2222-22222222220b'
GROUP BY 1 ORDER BY 1;

SELECT u."FullName", count(*) AS so_bai, round(avg(t."Score" / a."TotalScore" * 10), 2) AS diem_tb_he_10
FROM "AssignmentAttempts" t JOIN "Assignments" a USING ("AssignmentId")
JOIN "StudentProfiles" sp ON sp."StudentId" = t."StudentId" JOIN "Users" u ON u."UserId" = sp."UserId"
WHERE a."ClassId" = 'a3b53a6f-749a-4dfe-9436-1e7225529ff1' AND t."Status" = 'Graded' AND NOT t."IsDeleted" AND a."IsExam"
  AND t."StudentId" BETWEEN '22222222-2222-2222-2222-222222222202' AND '22222222-2222-2222-2222-22222222220b'
GROUP BY 1 ORDER BY 3 DESC;

COMMIT;

-- Gỡ bỏ (chạy tay nếu cần):
--   BEGIN;
--   DELETE FROM "StudentAnswers" WHERE "AttemptId" IN (SELECT "AttemptId" FROM "AssignmentAttempts" WHERE "AssignmentId" IN (SELECT md5('seed-learn-asg-' || g)::uuid FROM generate_series(1,10) g));
--   DELETE FROM "AssignmentAttempts" WHERE "AssignmentId" IN (SELECT md5('seed-learn-asg-' || g)::uuid FROM generate_series(1,10) g);
--   DELETE FROM "AssignmentQuestionOptions" WHERE "QuestionId" IN (SELECT "QuestionId" FROM "AssignmentQuestions" WHERE "AssignmentId" IN (SELECT md5('seed-learn-asg-' || g)::uuid FROM generate_series(1,10) g));
--   DELETE FROM "AssignmentQuestions" WHERE "AssignmentId" IN (SELECT md5('seed-learn-asg-' || g)::uuid FROM generate_series(1,10) g);
--   DELETE FROM "Assignments" WHERE "AssignmentId" IN (SELECT md5('seed-learn-asg-' || g)::uuid FROM generate_series(1,10) g);
--   COMMIT;
-- (buổi nghỉ có Reason 'Nghỉ ốm' / 'Việc gia đình' / 'Đi khám bệnh' / 'Về quê' có thể trả về Present nếu cần.)
