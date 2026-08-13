# GET /api/classes/mine — Teacher class drawer

**Consumer (FE):** Huân · **Auth:** Bearer JWT · Role `Teacher`

```http
GET /api/classes/mine
```

Teacher lấy từ JWT (không nhận `teacherId` từ FE). Chỉ lớp của teacher hiện tại (soft-delete bị loại bởi global filter). Không có lớp → `200` `[]`.

## Response `200`

```json
[
  {
    "classId": "55555555-5555-5555-5555-555555555501",
    "className": "Lớp Toán 9A",
    "studentCount": 2,
    "imageUrl": null
  }
]
```

| Field | Ý nghĩa |
|-------|---------|
| `classId` | Điều hướng `/teacher/students?classId=...` |
| `className` | Tên thẻ lớp |
| `studentCount` | Số enrollment **Active** (Đang học) |
| `imageUrl` | Ảnh lớp; `null` hợp lệ |

Thứ tự: `CreatedAt` giảm dần (lớp mới trước).

## Errors

| Status | When |
|--------|------|
| `401` | Missing / invalid token |
| `403` | Not a teacher |

## Seed smoke

Login `teacher@tuteclass.local` / `Password123!` → 2 lớp (Toán 9A, Anh ĐH).
