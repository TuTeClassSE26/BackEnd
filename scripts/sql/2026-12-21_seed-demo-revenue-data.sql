-- =============================================================================
-- Seed dữ liệu demo để biểu đồ doanh thu "đầy đặn" (chỉ dùng cho demo / test, KHÔNG dùng cho production thật).
--
-- Làm đầy 2 nơi:
--   A. Trang Tổng quan của Admin: thu vào theo tháng (đơn gói Tháng/Năm), chi AI theo tháng,
--      tăng trưởng người dùng, bảng "Hiệu quả theo gói".
--   B. Biểu đồ học phí của lớp Toán 9A và Toán 9B (Tuần / Tháng / Năm).
--
-- Cách chạy (PostgreSQL, trên VPS):
--   docker exec -i <postgres-container> psql -U <user> -d <db> -v ON_ERROR_STOP=1 \
--     < 2026-12-21_seed-demo-revenue-data.sql
--
-- Tính chất:
--   * Một transaction: lỗi ở đâu thì không có gì thay đổi.
--   * Idempotent: ID sinh từ md5 cố định + ON CONFLICT DO NOTHING, chạy lại không nhân đôi.
--   * Chỉ THÊM dòng mới, không sửa / xóa dữ liệu có sẵn.
--   * Mọi dòng seed đều nhận diện được (xem phần "Gỡ" cuối file).
--
-- Dữ liệu sinh ra (ngày giả lập từ tháng 7/2026 đến 20/12/2026):
--   * 10 giáo viên + 30 học sinh demo, email dạng tenkhongdau{số}@gmail.com, đăng ký rải theo tháng.
--   * 28 đơn gói đã thanh toán (Tháng 299.000đ, Năm 2.999.000đ) + gói giáo viên + thanh toán.
--   * ~800 lượt gọi AI (797) với chi phí USD tăng dần theo tháng.
--   * Học phí 9A và 9B từ 1/2022 đến 10/2026 (đã thu, ~50% nộp đầu tháng sau), số học sinh tăng dần theo năm.
-- Lưu ý: học phí các tháng trước 11/2026 là "lịch sử giả lập" (lớp tạo 14/11/2026), PeriodNumber = 0
-- để không làm lệch số kỳ của các khoản thu thật.
-- =============================================================================

BEGIN;

-- Số ngẫu nhiên giả lập nhưng cố định theo khóa (để chạy lại ra đúng kết quả cũ).
CREATE FUNCTION pg_temp.h(k text) RETURNS int LANGUAGE sql IMMUTABLE AS
$$ SELECT abs(('x' || substr(md5(k), 1, 7))::bit(28)::int) $$;

-- Giờ Việt Nam cho mốc đầu tháng / ngày.
CREATE FUNCTION pg_temp.vn(d timestamp) RETURNS timestamptz LANGUAGE sql IMMUTABLE AS
$$ SELECT d AT TIME ZONE 'Asia/Ho_Chi_Minh' $$;

-- Email trông như thật: tên không dấu + số thứ tự, domain gmail.com.
CREATE FUNCTION pg_temp.mail(full_name text, idx int) RETURNS text LANGUAGE sql IMMUTABLE AS
$$ SELECT translate(lower(replace(full_name, ' ', '')), 'àáảãạăằắẳẵặâầấẩẫậèéẻẽẹêềếểễệìíỉĩịòóỏõọôồốổỗộơờớởỡợùúủũụưừứửữựỳýỷỹỵđ', 'aaaaaaaaaaaaaaaaaeeeeeeeeeeeiiiiiooooooooooooooooouuuuuuuuuuuyyyyyd') || idx || '@gmail.com' $$;

-- -----------------------------------------------------------------------------
-- 1. Người dùng demo (giáo viên + học sinh) đăng ký rải theo tháng
-- -----------------------------------------------------------------------------
CREATE TEMP TABLE seed_teachers (idx int PRIMARY KEY, full_name text, created timestamptz) ON COMMIT DROP;
INSERT INTO seed_teachers VALUES
    (1,  'Nguyễn Thị Lan Anh',   pg_temp.vn('2026-07-02 09:10')),
    (2,  'Trần Quốc Bảo',        pg_temp.vn('2026-07-14 14:30')),
    (3,  'Lê Hoàng Yến',         pg_temp.vn('2026-08-20 10:05')),
    (4,  'Phạm Minh Tuấn',       pg_temp.vn('2026-09-20 08:45')),
    (5,  'Võ Thu Hà',            pg_temp.vn('2026-10-05 16:20')),
    (6,  'Đặng Gia Huy',         pg_temp.vn('2026-10-12 11:00')),
    (7,  'Bùi Ngọc Diệp',        pg_temp.vn('2026-11-08 09:30')),
    (8,  'Hoàng Đức Thịnh',      pg_temp.vn('2026-11-18 15:15')),
    (9,  'Ngô Khánh Linh',       pg_temp.vn('2026-12-05 10:40')),
    (10, 'Đỗ Anh Khoa',          pg_temp.vn('2026-12-15 13:25'));

INSERT INTO "Users" ("UserId", "RoleId", "FullName", "Email", "Provider", "EmailVerified", "Status", "IsDeleted", "CreatedAt", "UpdatedAt")
SELECT md5('seed-teacher-user-' || idx)::uuid, 2, full_name, pg_temp.mail(full_name, idx),
       'local', true, 'Active', false, created, created
FROM seed_teachers
ON CONFLICT DO NOTHING;

INSERT INTO "TeacherProfiles" ("TeacherId", "UserId", "IsVip", "IsDeleted", "CreatedAt", "UpdatedAt")
SELECT md5('seed-teacher-profile-' || idx)::uuid, md5('seed-teacher-user-' || idx)::uuid, false, false, created, created
FROM seed_teachers
ON CONFLICT DO NOTHING;

-- 30 học sinh: số lượng tăng dần theo tháng (3, 4, 5, 7, 6, 5).
CREATE TEMP TABLE seed_students (idx int PRIMARY KEY, full_name text, created timestamptz) ON COMMIT DROP;
WITH names(first_name) AS (VALUES
    ('An'),('Bình'),('Chi'),('Dũng'),('Giang'),('Hải'),('Hương'),('Khôi'),('Lam'),('Mai'),
    ('Nam'),('Oanh'),('Phát'),('Quân'),('Rin'),('Sơn'),('Thảo'),('Uyên'),('Vân'),('Xuân'),
    ('Yên'),('Bảo'),('Cường'),('Duyên'),('Em'),('Phúc'),('Gia'),('Hiếu'),('Kiên'),('Lộc')),
numbered AS (SELECT first_name, row_number() OVER () AS idx FROM names),
surnames(s, n) AS (VALUES ('Nguyễn',0),('Trần',1),('Lê',2),('Phạm',3),('Hoàng',4),('Vũ',5),('Đặng',6))
INSERT INTO seed_students
SELECT n.idx,
       (SELECT s FROM surnames WHERE surnames.n = n.idx % 7) || ' ' || n.first_name,
       CASE
           WHEN n.idx <= 3  THEN pg_temp.vn('2026-07-05 09:00') + (n.idx * interval '8 days')
           WHEN n.idx <= 7  THEN pg_temp.vn('2026-08-03 09:00') + ((n.idx - 3) * interval '6 days')
           WHEN n.idx <= 12 THEN pg_temp.vn('2026-09-02 09:00') + ((n.idx - 7) * interval '5 days')
           WHEN n.idx <= 19 THEN pg_temp.vn('2026-10-01 09:00') + ((n.idx - 12) * interval '4 days')
           WHEN n.idx <= 25 THEN pg_temp.vn('2026-11-01 09:00') + ((n.idx - 19) * interval '4 days')
           ELSE                  pg_temp.vn('2026-12-02 09:00') + ((n.idx - 25) * interval '3 days')
       END
FROM numbered n;

INSERT INTO "Users" ("UserId", "RoleId", "FullName", "Email", "Provider", "EmailVerified", "Status", "IsDeleted", "CreatedAt", "UpdatedAt")
SELECT md5('seed-student-user-' || idx)::uuid, 3, full_name, pg_temp.mail(full_name, idx),
       'local', true, 'Active', false, created, created
FROM seed_students
ON CONFLICT DO NOTHING;

INSERT INTO "StudentProfiles" ("StudentId", "UserId", "IsDeleted", "CreatedAt", "UpdatedAt")
SELECT md5('seed-student-profile-' || idx)::uuid, md5('seed-student-user-' || idx)::uuid, false, created, created
FROM seed_students
ON CONFLICT DO NOTHING;

-- -----------------------------------------------------------------------------
-- 2. Đơn gói giáo viên đã thanh toán + gói đang dùng + thanh toán
--    (n, giáo viên, gói, ngày thanh toán). Gói Tháng 299.000đ / 20.000 điểm, gói Năm 2.999.000đ / 240.000 điểm.
-- -----------------------------------------------------------------------------
CREATE TEMP TABLE seed_orders (n int PRIMARY KEY, teacher_idx int, plan text, paid_at timestamptz) ON COMMIT DROP;
INSERT INTO seed_orders (n, teacher_idx, plan, paid_at)
SELECT row_number() OVER (ORDER BY d), t, p, pg_temp.vn(d)
FROM (VALUES
    (1,  'Monthly', '2026-07-06 10:12'::timestamp), (2,  'Monthly', '2026-07-19 15:40'),
    (1,  'Monthly', '2026-08-06 09:55'),            (2,  'Monthly', '2026-08-19 20:05'), (3, 'Monthly', '2026-08-25 11:30'),
    (1,  'Monthly', '2026-09-06 10:20'),            (2,  'Yearly',  '2026-09-20 14:10'), (3, 'Monthly', '2026-09-25 09:15'), (4, 'Monthly', '2026-09-28 16:45'),
    (1,  'Monthly', '2026-10-06 08:50'),            (3,  'Monthly', '2026-10-25 13:00'), (4, 'Monthly', '2026-10-28 19:20'),
    (5,  'Monthly', '2026-10-09 12:35'),            (6,  'Yearly',  '2026-10-15 10:05'),
    (1,  'Monthly', '2026-11-06 09:40'),            (3,  'Monthly', '2026-11-25 14:50'), (4, 'Monthly', '2026-11-28 11:10'),
    (5,  'Monthly', '2026-11-09 17:25'),            (7,  'Monthly', '2026-11-12 10:30'), (8, 'Monthly', '2026-11-20 15:55'),
    (1,  'Monthly', '2026-12-06 10:00'),            (3,  'Monthly', '2026-12-18 09:20'), (4, 'Monthly', '2026-12-18 16:35'),
    (5,  'Monthly', '2026-12-09 13:45'),            (7,  'Monthly', '2026-12-12 11:15'), (8, 'Monthly', '2026-12-17 20:10'),
    (9,  'Yearly',  '2026-12-10 10:50'),            (10, 'Monthly', '2026-12-19 14:05')
) AS v(t, p, d);

INSERT INTO "SubscriptionOrders" ("SubscriptionOrderId", "TeacherId", "ServicePlanId", "RequestId", "OrderCode", "PlanCode",
    "AmountVnd", "DurationMonths", "AllowsAi", "AiCredits", "Status", "PaymentLinkId", "ExpiresAt", "PaidAt", "LastCheckedAt",
    "IsDeleted", "CreatedAt", "UpdatedAt")
SELECT md5('seed-order-' || o.n)::uuid, md5('seed-teacher-profile-' || o.teacher_idx)::uuid, sp."ServicePlanId",
       md5('seed-order-request-' || o.n)::uuid, 9000000000 + o.n, o.plan,
       CASE o.plan WHEN 'Yearly' THEN 2999000 ELSE 299000 END,
       CASE o.plan WHEN 'Yearly' THEN 12 ELSE 1 END,
       true,
       CASE o.plan WHEN 'Yearly' THEN 240000 ELSE 20000 END,
       'Paid', 'seed-payment-link-' || o.n, o.paid_at + interval '15 minutes', o.paid_at, o.paid_at,
       false, o.paid_at - interval '3 minutes', o.paid_at
FROM seed_orders o
JOIN "ServicePlans" sp ON sp."Code" = o.plan
ON CONFLICT DO NOTHING;

INSERT INTO "SubscriptionPayments" ("SubscriptionPaymentId", "SubscriptionOrderId", "Reference", "AmountVnd", "Currency", "PaidAt",
    "IsDeleted", "CreatedAt", "UpdatedAt")
SELECT md5('seed-order-payment-' || o.n)::uuid, md5('seed-order-' || o.n)::uuid, 'SEEDPAY' || lpad(o.n::text, 4, '0'),
       CASE o.plan WHEN 'Yearly' THEN 2999000 ELSE 299000 END, 'VND', o.paid_at, false, o.paid_at, o.paid_at
FROM seed_orders o
ON CONFLICT DO NOTHING;

-- Gói giáo viên: điểm AI đã dùng tỉ lệ theo thời gian đã trôi qua (tối đa ~70%).
INSERT INTO "TeacherSubscriptions" ("TeacherSubscriptionId", "TeacherId", "SubscriptionOrderId", "PlanCode", "AllowsAi",
    "StartsAt", "EndsAt", "AiCreditLimit", "AiCreditsUsed", "AiCreditsReserved", "IsDeleted", "CreatedAt", "UpdatedAt")
SELECT md5('seed-teacher-subscription-' || o.n)::uuid, md5('seed-teacher-profile-' || o.teacher_idx)::uuid, md5('seed-order-' || o.n)::uuid,
       o.plan, true, o.paid_at,
       o.paid_at + CASE o.plan WHEN 'Yearly' THEN interval '12 months' ELSE interval '1 month' END,
       lim.v,
       (lim.v * 0.7 * LEAST(1.0, GREATEST(0.0,
           extract(epoch FROM (LEAST(timestamptz '2026-12-20 12:00+00', o.paid_at + CASE o.plan WHEN 'Yearly' THEN interval '12 months' ELSE interval '1 month' END) - o.paid_at))
           / extract(epoch FROM (CASE o.plan WHEN 'Yearly' THEN interval '12 months' ELSE interval '1 month' END)))
           * (0.6 + (pg_temp.h('credit-' || o.n) % 40) / 100.0)))::int,
       0, false, o.paid_at, o.paid_at
FROM seed_orders o
CROSS JOIN LATERAL (SELECT CASE o.plan WHEN 'Yearly' THEN 240000 ELSE 20000 END AS v) lim
ON CONFLICT DO NOTHING;

-- -----------------------------------------------------------------------------
-- 3. Lượt gọi AI: chi phí (USD) tăng dần theo tháng, do giáo viên demo đã đăng ký thực hiện
-- -----------------------------------------------------------------------------
CREATE TEMP TABLE seed_ai_months (m date PRIMARY KEY, requests int, total_usd numeric) ON COMMIT DROP;
INSERT INTO seed_ai_months VALUES
    ('2026-07-01',  60,  8.40), ('2026-08-01',  80, 12.60), ('2026-09-01', 110, 20.90),
    ('2026-10-01', 150, 27.30), ('2026-11-01', 190, 38.50), ('2026-12-01', 210, 44.10);

WITH reqs AS (
    SELECT am.m, g AS i, am.requests, am.total_usd,
           -- ngày trong tháng; tháng 12 chỉ đến ngày 20
           pg_temp.vn((am.m + ((pg_temp.h('d-' || am.m || '-' || g) % (CASE WHEN am.m = '2026-12-01' THEN 19 ELSE 27 END)) * interval '1 day')
                          + ((8 + pg_temp.h('hh-' || am.m || '-' || g) % 12) * interval '1 hour'))::timestamp) AS at
    FROM seed_ai_months am, generate_series(1, am.requests) g
), who AS (
    SELECT r.*, t.idx,
           row_number() OVER (PARTITION BY r.m, r.i ORDER BY t.idx) AS rn
    FROM reqs r
    JOIN seed_teachers t ON t.created <= r.at
), pick AS (
    SELECT w.*, count(*) OVER (PARTITION BY w.m, w.i) AS c
    FROM who w
)
INSERT INTO "AIRequests" ("AIRequestId", "UserId", "FeatureType", "Prompt", "Response", "TokenUsed", "Cost", "CreatedAt")
SELECT md5('seed-ai-' || p.m || '-' || p.i)::uuid,
       md5('seed-teacher-user-' || p.idx)::uuid,
       (ARRAY['AssignmentGenerate','ExamImport','RubricGenerate','EssayGrading','StudentInsights','QuestionEdit'])[1 + pg_temp.h('f-' || p.m || '-' || p.i) % 6],
       '[seed] yêu cầu AI demo', NULL,
       800 + pg_temp.h('tok-' || p.m || '-' || p.i) % 6000,
       round(p.total_usd / p.requests * (0.5 + (pg_temp.h('c-' || p.m || '-' || p.i) % 100) / 100.0), 6),
       p.at
FROM pick p
WHERE p.rn = 1 + pg_temp.h('who-' || p.m || '-' || p.i) % p.c
ON CONFLICT DO NOTHING;

-- -----------------------------------------------------------------------------
-- 4. Học phí lớp Toán 9A (50.000đ x số buổi/tháng) và Toán 9B (1.200.000đ/tháng), 1/2022 -> 10/2026
--    Số học sinh đóng tăng dần theo thời gian. Học phí tháng M được thu trong tháng M+1:
--    ~50% nộp trong 5 ngày đầu tháng, phần còn lại chia đều các ngày sau đó.
--    Chạy lại script sẽ dựng lại các hóa đơn demo này (xóa theo PeriodNumber = 0) rồi tạo mới.
-- -----------------------------------------------------------------------------
CREATE TEMP TABLE seed_classes (class_id uuid PRIMARY KEY, code text, unit numeric, per_session boolean) ON COMMIT DROP;
INSERT INTO seed_classes VALUES
    ('a3b53a6f-749a-4dfe-9436-1e7225529ff1', 'Toan9A', 50000,   true),
    ('e2a78d5e-c0d9-40d2-86b3-fa31811a95f9', 'Toan9B', 1200000, false);

-- Dựng lại từ đầu phần học phí demo (nếu đã chạy bản cũ): chỉ xóa hóa đơn demo của đúng 2 lớp này (PeriodNumber = 0).
DELETE FROM "TuitionPayments" WHERE "InvoiceId" IN (
    SELECT "InvoiceId" FROM "TuitionInvoices"
    WHERE "PeriodNumber" = 0 AND "FeeType" = 'Monthly' AND "ClassId" IN (SELECT class_id FROM seed_classes));
DELETE FROM "TuitionInvoices"
WHERE "PeriodNumber" = 0 AND "FeeType" = 'Monthly' AND "ClassId" IN (SELECT class_id FROM seed_classes);

CREATE TEMP TABLE seed_invoice AS
SELECT md5('seed-inv-' || sc.class_id || cs."StudentId" || mo.m)::uuid AS invoice_id,
       sc.class_id, sc.code, cs."StudentId" AS student_id, sp."UserId" AS student_user_id, tp."UserId" AS teacher_user_id,
       mo.m,
       sc.unit AS unit_amount,
       CASE WHEN sc.per_session THEN 12 + pg_temp.h('units-' || mo.m || cs."StudentId") % 5 ELSE 1 END AS units,
       pg_temp.vn(mo.m::timestamp) AS period_start,
       pg_temp.vn((mo.m + interval '1 month')::timestamp) AS period_end,
       pg_temp.h('st-' || sc.class_id || cs."StudentId" || mo.m) AS r
FROM seed_classes sc
JOIN "Classes" c ON c."ClassId" = sc.class_id
JOIN "TeacherProfiles" tp ON tp."TeacherId" = c."TeacherId"
JOIN "ClassStudents" cs ON cs."ClassId" = sc.class_id AND cs."Status" = 'Active'
JOIN "StudentProfiles" sp ON sp."StudentId" = cs."StudentId"
CROSS JOIN (SELECT g::date FROM generate_series(timestamp '2022-01-01', timestamp '2026-10-01', interval '1 month') g) AS mo(m)
-- Lớp nhỏ dần về quá khứ: học sinh nào cũng có ngưỡng riêng, tháng càng cũ càng ít học sinh (25% -> 100%).
WHERE pg_temp.h('cap-' || sc.class_id || cs."StudentId") % 100
      < 25 + 75 * ((extract(year FROM mo.m)::int - 2022) * 12 + extract(month FROM mo.m)::int - 1) / 57;

ALTER TABLE seed_invoice ADD COLUMN amount numeric, ADD COLUMN paid boolean, ADD COLUMN paid_at timestamptz;
UPDATE seed_invoice SET amount = unit_amount * units;
UPDATE seed_invoice SET
    -- Tháng M thu trong tháng M+1: 50% trong 5 ngày đầu, 50% còn lại chia đều các ngày 6-28.
    -- Kỳ 10/2026 (gần đây) có thêm vài khoản nộp trễ rải trong tháng 12 và vài khoản hôm 21/12, ~3% chưa đóng.
    paid = NOT (m = date '2026-10-01' AND r % 100 >= 97),
    paid_at = pg_temp.vn(
        CASE
            WHEN m = date '2026-10-01' AND r % 100 >= 80 AND r % 100 < 92
                THEN timestamp '2026-12-01 08:00' + ((r / 100 % 20) * interval '1 day') + ((r % 600) * interval '1 minute')
            WHEN m = date '2026-10-01' AND r % 100 >= 92 AND r % 100 < 97
                THEN timestamp '2026-12-21 07:00' + ((r % 700) * interval '1 minute')
            WHEN r % 100 < 50
                THEN (m + interval '1 month')::timestamp + ((r / 100 % 5) * interval '1 day') + interval '8 hours' + ((r % 600) * interval '1 minute')
            ELSE (m + interval '1 month')::timestamp + ((5 + r / 100 % 23) * interval '1 day') + interval '8 hours' + ((r % 600) * interval '1 minute')
        END);

INSERT INTO "TuitionInvoices" ("InvoiceId", "ClassId", "StudentId", "Month", "Year", "Amount", "Status", "DueDate", "IsDeleted", "CreatedAt",
    "UpdatedAt", "FeeType", "PeriodMonths", "UnitAmount", "Units", "CycleSessions", "PeriodStart", "PeriodEnd", "PeriodNumber", "PublishedAt")
SELECT invoice_id, class_id, student_id, extract(month FROM m)::int, extract(year FROM m)::int, amount,
       CASE WHEN paid THEN 'Paid' ELSE 'Unpaid' END,
       period_end + interval '7 days', false, period_end, COALESCE(paid_at, period_end),
       'Monthly', 1, unit_amount, units, 0, period_start, period_end, 0, period_end
FROM seed_invoice
WHERE NOT EXISTS (SELECT 1 FROM "TuitionInvoices" x WHERE x."ClassId" = seed_invoice.class_id AND x."StudentId" = seed_invoice.student_id
                  AND x."PeriodStart" = seed_invoice.period_start AND NOT x."IsDeleted")
ON CONFLICT DO NOTHING;

INSERT INTO "TuitionPayments" ("PaymentId", "InvoiceId", "Amount", "PaymentMethod", "PaidAt", "Note", "IsDeleted", "CreatedAt", "UpdatedAt",
    "BankAccountHolderName", "BankAccountNumber", "BankBin", "ReportedByUserId", "ReviewedAt", "ReviewedByUserId", "Status", "TransferContent")
SELECT md5('seed-pay-' || si.invoice_id)::uuid, si.invoice_id, si.amount,
       CASE WHEN si.r % 3 = 0 THEN 'Cash' ELSE 'VietQR' END, si.paid_at,
       CASE WHEN si.r % 3 = 0 THEN NULL ELSE si.code || '-T' || extract(month FROM si.m)::int || '/' || extract(year FROM si.m)::int END,
       false, si.paid_at, si.paid_at + interval '2 hours',
       NULL, NULL, CASE WHEN si.r % 3 = 0 THEN NULL ELSE '970422' END,
       CASE WHEN si.r % 3 = 0 THEN si.teacher_user_id ELSE si.student_user_id END,
       si.paid_at + interval '2 hours', si.teacher_user_id, 'Confirmed',
       CASE WHEN si.r % 3 = 0 THEN NULL ELSE si.code || '-T' || extract(month FROM si.m)::int || '/' || extract(year FROM si.m)::int END
FROM seed_invoice si
JOIN "TuitionInvoices" ti ON ti."InvoiceId" = si.invoice_id
WHERE si.paid
ON CONFLICT DO NOTHING;

-- -----------------------------------------------------------------------------
-- Kiểm tra nhanh trước khi COMMIT
-- -----------------------------------------------------------------------------
SELECT 'users demo'        AS what, count(*) FROM "Users" WHERE "UserId" IN (SELECT md5('seed-teacher-user-' || g)::uuid FROM generate_series(1, 18) g UNION ALL SELECT md5('seed-student-user-' || g)::uuid FROM generate_series(1, 70) g)
UNION ALL SELECT 'đơn gói demo (Paid)', count(*) FROM "SubscriptionOrders" WHERE "PaymentLinkId" LIKE 'seed-payment-link-%'
UNION ALL SELECT 'lượt AI demo', count(*) FROM "AIRequests" WHERE "Prompt" = '[seed] yêu cầu AI demo'
UNION ALL SELECT 'hóa đơn học phí demo', count(*) FROM "TuitionInvoices" WHERE "PeriodNumber" = 0 AND "FeeType" = 'Monthly'
UNION ALL SELECT 'thanh toán học phí demo', count(*) FROM "TuitionPayments" WHERE "PaymentId" IN (SELECT md5('seed-pay-' || invoice_id)::uuid FROM seed_invoice);

COMMIT;

-- =============================================================================
-- Gỡ toàn bộ dữ liệu seed này (chạy tay nếu cần, theo đúng thứ tự):
--
--   BEGIN;
--   DELETE FROM "TuitionPayments" WHERE "InvoiceId" IN (SELECT "InvoiceId" FROM "TuitionInvoices" WHERE "PeriodNumber" = 0 AND "FeeType" = 'Monthly');
--   DELETE FROM "TuitionInvoices" WHERE "PeriodNumber" = 0 AND "FeeType" = 'Monthly';
--   DELETE FROM "AIRequests" WHERE "Prompt" = '[seed] yêu cầu AI demo';
--   DELETE FROM "TeacherSubscriptions" WHERE "SubscriptionOrderId" IN (SELECT "SubscriptionOrderId" FROM "SubscriptionOrders" WHERE "PaymentLinkId" LIKE 'seed-payment-link-%');
--   DELETE FROM "SubscriptionPayments" WHERE "Reference" LIKE 'SEEDPAY%';
--   DELETE FROM "SubscriptionOrders" WHERE "PaymentLinkId" LIKE 'seed-payment-link-%';
--   DELETE FROM "StudentProfiles" WHERE "UserId" IN (SELECT "UserId" FROM "Users" WHERE "UserId" IN (SELECT md5('seed-teacher-user-' || g)::uuid FROM generate_series(1, 18) g UNION ALL SELECT md5('seed-student-user-' || g)::uuid FROM generate_series(1, 70) g));
--   DELETE FROM "TeacherProfiles" WHERE "UserId" IN (SELECT "UserId" FROM "Users" WHERE "UserId" IN (SELECT md5('seed-teacher-user-' || g)::uuid FROM generate_series(1, 18) g UNION ALL SELECT md5('seed-student-user-' || g)::uuid FROM generate_series(1, 70) g));
--   DELETE FROM "Users" WHERE "UserId" IN (SELECT md5('seed-teacher-user-' || g)::uuid FROM generate_series(1, 18) g UNION ALL SELECT md5('seed-student-user-' || g)::uuid FROM generate_series(1, 70) g);
--   COMMIT;
--
-- (Hóa đơn học phí seed nhận diện bằng PeriodNumber = 0 vì BackEnd luôn đánh số kỳ từ 1.)
-- =============================================================================
