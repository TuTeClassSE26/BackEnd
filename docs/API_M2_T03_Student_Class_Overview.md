# API Contract — M2-T03 Student Class Overview

Dành cho **Vy (FE)**. Backend owner: **Kiệt**.

Version: Day 1 (membership + class meta real; KPI/modals stub).

---

## Endpoint

| Item | Value |
|------|--------|
| Method / Path | `GET /api/classes/student-overview` |
| Query | `classId` (optional, UUID) |
| Auth | `Authorization: Bearer <accessToken>` |
| Role | Student (có `StudentProfile`) |
| Topbar profile | `GET /api/users/me` — không nằm trong overview |

## Hành vi

- Không truyền `classId` → BE chọn lớp Active đầu theo `JoinedAt` asc.
- Đổi lớp ở drawer → gọi lại `?classId=...`.
- `available: false` / list rỗng → FE empty state; modal vẫn mở được.
- Join / “Tham gia lớp” → API của **Lâm**, không thuộc endpoint này.

## Demo seed (Dev)

| Email | Password | Ghi chú |
|-------|----------|---------|
| `student1@tuteclass.local` | `Password123!` | 2 lớp: Toán 9A + Anh ĐH |
| `student2@tuteclass.local` | `Password123!` | Chỉ Toán 9A |
| `student3@tuteclass.local` | `Password123!` | Chỉ Anh ĐH |
| `teacher@tuteclass.local` | `Password123!` | Expect **403** |

Fixed class IDs:

- Toán 9A: `55555555-5555-5555-5555-555555555501`
- Anh giao tiếp ĐH: `55555555-5555-5555-5555-555555555502`

## Errors

| HTTP | Khi nào |
|------|---------|
| 401 | Thiếu/sai token |
| 403 | Không phải student / không có StudentProfile |
| 404 | `classId` không tồn tại hoặc chưa Active member |

Body: `{ "status": 404, "title": "...", "errors": null }`

## Response shape

```json
{
  "selectedClassId": "55555555-5555-5555-5555-555555555501",
  "classes": [
    {
      "classId": "55555555-5555-5555-5555-555555555501",
      "className": "Toán 9A",
      "subjectName": "Toán",
      "gradeLevel": "9",
      "teacherDisplayName": "Nguyễn Lan",
      "enrollmentStatus": "Active"
    }
  ],
  "overview": {
    "classId": "55555555-5555-5555-5555-555555555501",
    "className": "Toán 9A",
    "subjectName": "Toán",
    "gradeLevel": "9",
    "teacherDisplayName": "Nguyễn Lan",
    "kpis": {
      "grades": { "available": false },
      "tuition": { "available": false },
      "nextDueAssignment": { "available": false },
      "nextSession": { "available": false },
      "attendance": { "available": false }
    },
    "upcomingSchedule": [],
    "upcomingAssignments": [],
    "studyPlan": { "available": false, "items": [] },
    "modals": {
      "grades": { "available": false },
      "tuition": { "available": false },
      "attendance": { "available": false },
      "dueAssignments": { "available": false },
      "scheduleCalendar": { "available": false, "events": [], "upcoming": [] }
    }
  }
}
```

Không có lớp: `selectedClassId: null`, `classes: []`, `overview: null`.

`enrollmentStatus` Day 1 trong list: chỉ `Active`.

## Mock FE

1. Fixture JSON theo shape trên (mock có thể `available: true` cho UI đẹp; API thật Day 1 là stub).
2. Đổi `classId` → đổi `selectedClassId` + overview.
3. Wire drawer từ `classes[]`; header/KPI từ `overview`.
