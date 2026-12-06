-- =============================================================================
-- Đổi id 3 lớp demo từ dạng 55555555-...-5555555555xx sang UUID v4 ngẫu nhiên.
-- Khớp với SeedConstants.ClassToan9Id / ClassAnhUniversityId / ClassToan9BId.
--
-- PHẢI chạy TRƯỚC khi deploy bản BackEnd có id mới. Nếu deploy trước mà
-- SeedOnStartup = true, ClassSeeder sẽ không thấy lớp theo id mới, cố tạo lại
-- "Toán 9A"... và vỡ unique index UX_Classes_TeacherId_NormalizedClassName.
--
-- Cách chạy (PostgreSQL, trên VPS):
--   docker exec -i <postgres-container> psql -U <user> -d <db> -v ON_ERROR_STOP=1 \
--     < 2026-12-06_rename-demo-class-ids.sql
--
-- Toàn bộ nằm trong 1 transaction: lỗi ở bất kỳ bước nào thì không có gì thay đổi.
-- Chạy lại lần 2 là vô hại (id cũ không còn thì bỏ qua).
--
-- Script làm gì:
--   1. Tạm tắt trigger nghiệp vụ; tìm mọi khoá ngoại trỏ (trực tiếp hoặc dây chuyền) tới "Classes"."ClassId",
--      tạm drop, đổi giá trị, rồi tạo lại đúng định nghĩa cũ.
--   2. Đổi các cột uuid khác không có khoá ngoại (vd Notifications.RelatedEntityId).
--   3. Thay chuỗi id cũ trong mọi cột text/varchar/json/jsonb (payload thông báo,
--      outbox, cache phân tích...).
-- =============================================================================

BEGIN;

CREATE TEMP TABLE class_id_map (old_id uuid PRIMARY KEY, new_id uuid NOT NULL UNIQUE) ON COMMIT DROP;
INSERT INTO class_id_map (old_id, new_id) VALUES
    ('55555555-5555-5555-5555-555555555501', 'a3b53a6f-749a-4dfe-9436-1e7225529ff1'), -- Toán 9A
    ('55555555-5555-5555-5555-555555555502', '3c18dbbe-422d-4a50-85d7-1391f45d7b32'), -- Anh giao tiếp ĐH
    ('55555555-5555-5555-5555-555555555503', 'e2a78d5e-c0d9-40d2-86b3-fa31811a95f9'); -- Toán 9B

DO $$
DECLARE
    classes_rel regclass := '"Classes"'::regclass;
    fk          record;
    col         record;
    m           record;
    n           bigint;
BEGIN
    -- Chỉ xử lý những cặp mà id cũ còn tồn tại.
    DELETE FROM class_id_map mp
    WHERE NOT EXISTS (SELECT 1 FROM "Classes" c WHERE c."ClassId" = mp.old_id);

    IF NOT EXISTS (SELECT 1 FROM class_id_map) THEN
        RAISE NOTICE 'Không còn lớp nào mang id cũ — không có gì để đổi.';
        RETURN;
    END IF;

    IF EXISTS (SELECT 1 FROM "Classes" c JOIN class_id_map mp ON c."ClassId" = mp.new_id) THEN
        RAISE EXCEPTION 'Id mới đã tồn tại trong "Classes" — dừng lại.';
    END IF;

    -- Các cột cần đổi: Classes.ClassId + mọi cột khoá ngoại trỏ tới nó (đệ quy, vd ClassSettings.ClassId).
    CREATE TEMP TABLE fk_defs ON COMMIT DROP AS
    WITH RECURSIVE cols(rel, attnum) AS (
        SELECT classes_rel::oid, a.attnum
        FROM pg_attribute a
        WHERE a.attrelid = classes_rel AND a.attname = 'ClassId'
        UNION
        SELECT con.conrelid, con.conkey[1]
        FROM pg_constraint con
        JOIN cols ON con.confrelid = cols.rel AND con.confkey[1] = cols.attnum
        WHERE con.contype = 'f'
    )
    SELECT con.oid                         AS con_oid,
           con.conrelid::regclass          AS tbl,
           con.conname                     AS conname,
           pg_get_constraintdef(con.oid)   AS def,
           a.attname                       AS colname,
           cardinality(con.conkey)         AS ncols
    FROM pg_constraint con
    JOIN cols ON con.confrelid = cols.rel AND con.confkey[1] = cols.attnum
    JOIN pg_attribute a ON a.attrelid = con.conrelid AND a.attnum = con.conkey[1]
    WHERE con.contype = 'f';

    IF EXISTS (SELECT 1 FROM fk_defs WHERE ncols <> 1) THEN
        RAISE EXCEPTION 'Có khoá ngoại nhiều cột trỏ tới ClassId — script không xử lý, cần xem tay.';
    END IF;

    FOR fk IN SELECT * FROM fk_defs LOOP
        EXECUTE format('ALTER TABLE %s DROP CONSTRAINT %I', fk.tbl, fk.conname);
    END LOOP;

    -- Tạm tắt trigger nghiệp vụ (vd attendance_schedule_guard chặn đổi ClassId của buổi
    -- đã điểm danh). Ở đây chỉ đổi tên id của cùng một lớp, không phải chuyển lớp.
    CREATE TEMP TABLE user_triggers ON COMMIT DROP AS
    SELECT t.tgrelid::regclass AS tbl, t.tgname
    FROM pg_trigger t
    JOIN pg_class c ON c.oid = t.tgrelid
    JOIN pg_namespace ns ON ns.oid = c.relnamespace
    WHERE NOT t.tgisinternal AND t.tgenabled <> 'D' AND ns.nspname = 'public';

    FOR col IN SELECT * FROM user_triggers LOOP
        EXECUTE format('ALTER TABLE %s DISABLE TRIGGER %I', col.tbl, col.tgname);
    END LOOP;

    FOR m IN SELECT * FROM class_id_map LOOP
        UPDATE "Classes" SET "ClassId" = m.new_id WHERE "ClassId" = m.old_id;

        FOR fk IN SELECT DISTINCT tbl, colname FROM fk_defs LOOP
            EXECUTE format('UPDATE %s SET %I = $1 WHERE %I = $2', fk.tbl, fk.colname, fk.colname)
                USING m.new_id, m.old_id;
            GET DIAGNOSTICS n = ROW_COUNT;
            IF n > 0 THEN
                RAISE NOTICE '%.% : % dòng (% -> %)', fk.tbl, fk.colname, n, m.old_id, m.new_id;
            END IF;
        END LOOP;

        -- Mọi cột uuid khác không có khoá ngoại (vd *ClassId, Notifications.RelatedEntityId).
        -- Id cũ là GUID riêng của lớp nên giá trị trùng chắc chắn là tham chiếu tới lớp đó.
        FOR col IN
            SELECT format('%I.%I', c.table_schema, c.table_name) AS tbl, c.column_name
            FROM information_schema.columns c
            JOIN information_schema.tables t
              ON t.table_schema = c.table_schema AND t.table_name = c.table_name AND t.table_type = 'BASE TABLE'
            WHERE c.table_schema = 'public'
              AND c.data_type = 'uuid'
              AND NOT (c.table_name = 'Classes' AND c.column_name = 'ClassId')
              AND NOT EXISTS (
                  SELECT 1 FROM fk_defs f
                  WHERE f.tbl = format('%I.%I', c.table_schema, c.table_name)::regclass
                    AND f.colname = c.column_name)
        LOOP
            EXECUTE format('UPDATE %s SET %I = $1 WHERE %I = $2', col.tbl, col.column_name, col.column_name)
                USING m.new_id, m.old_id;
            GET DIAGNOSTICS n = ROW_COUNT;
            IF n > 0 THEN
                RAISE NOTICE '%.% (không FK) : % dòng', col.tbl, col.column_name, n;
            END IF;
        END LOOP;

        -- Id nằm trong chuỗi / JSON.
        FOR col IN
            SELECT format('%I.%I', c.table_schema, c.table_name) AS tbl, c.column_name, c.data_type
            FROM information_schema.columns c
            JOIN information_schema.tables t
              ON t.table_schema = c.table_schema AND t.table_name = c.table_name AND t.table_type = 'BASE TABLE'
            WHERE c.table_schema = 'public'
              AND c.data_type IN ('text', 'character varying', 'json', 'jsonb')
              AND c.table_name <> '__EFMigrationsHistory'
        LOOP
            IF col.data_type IN ('json', 'jsonb') THEN
                EXECUTE format(
                    'UPDATE %1$s SET %2$I = replace(replace(%2$I::text, $2, $1), upper($2), upper($1))::%3$s
                     WHERE %2$I::text ILIKE ''%%'' || $2 || ''%%''',
                    col.tbl, col.column_name, col.data_type)
                    USING m.new_id::text, m.old_id::text;
            ELSE
                EXECUTE format(
                    'UPDATE %1$s SET %2$I = replace(replace(%2$I, $2, $1), upper($2), upper($1))
                     WHERE %2$I ILIKE ''%%'' || $2 || ''%%''',
                    col.tbl, col.column_name)
                    USING m.new_id::text, m.old_id::text;
            END IF;
            GET DIAGNOSTICS n = ROW_COUNT;
            IF n > 0 THEN
                RAISE NOTICE '%.% (chuỗi) : % dòng', col.tbl, col.column_name, n;
            END IF;
        END LOOP;
    END LOOP;

    FOR col IN SELECT * FROM user_triggers LOOP
        EXECUTE format('ALTER TABLE %s ENABLE TRIGGER %I', col.tbl, col.tgname);
    END LOOP;

    FOR fk IN SELECT * FROM fk_defs LOOP
        EXECUTE format('ALTER TABLE %s ADD CONSTRAINT %I %s', fk.tbl, fk.conname, fk.def);
    END LOOP;

    RAISE NOTICE 'Đã đổi % lớp.', (SELECT count(*) FROM class_id_map);
END $$;

-- Kiểm tra nhanh: phải ra 3 dòng mang id mới.
SELECT "ClassId", "ClassName" FROM "Classes"
WHERE "ClassId" IN (SELECT new_id FROM class_id_map)
ORDER BY "ClassName";

COMMIT;
