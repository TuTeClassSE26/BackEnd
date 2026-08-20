# M3 — Convert buổi đơn + GET Pattern (handoff FE)

## Routes

| Case | Method | Route | Auth |
|---|---|---|---|
| Prefill form series | `GET` | `/api/schedules/patterns/{patternId}` | Teacher sở hữu lớp **hoặc** student Active enrollment |
| Convert không-lặp → lặp | `POST` | `/api/schedules/sessions/{sessionId}/convert-to-recurring` | Teacher sở hữu lớp |

`PUT /api/schedules/patterns/{patternId}` và `PATCH /api/schedules/sessions/{sessionId}` giữ nguyên.

## Quyết định nghiệp vụ

1. **Buổi gốc khi convert:** gắn `PatternId` mới; cập nhật giờ/location/meetingLink theo request; **không** tạo session trùng cùng ngày với buổi nguồn. `generatedSessionsCount` = tổng session thuộc pattern sau convert (nguồn + buổi mới).
2. **Overlap convert:** `409` + code `Schedule.Session.Overlap` (teacher overlap, giống Edit).
3. **GET pattern `location` / `meetingLink`:** Pattern entity **không** lưu; lấy từ session `Scheduled` gần nhất (`StartDateTime >= UtcNow`), không có thì fallback buổi `Scheduled` mới nhất; vẫn không có → `null`.

## Sample — GET pattern

```http
GET /api/schedules/patterns/99999999-9999-9999-9999-999999999904
```

```json
{
  "patternId": "99999999-9999-9999-9999-999999999904",
  "classId": "55555555-5555-5555-5555-555555555501",
  "daysOfWeek": ["Monday", "Wednesday"],
  "startTime": "08:00",
  "endTime": "09:30",
  "startDate": "2026-08-24",
  "endDate": "...",
  "repeatType": "Occurrences",
  "occurrences": 4,
  "location": "Phòng Recurring Edit",
  "meetingLink": null
}
```

`repeatType` dialect: `Occurrences` | `AfterOccurrences` | `UntilDate` | `None` (khớp PUT).

## Sample — Convert

Seed session: `aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaa06` (`PatternId = null`, Scheduled).

```http
POST /api/schedules/sessions/aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaa06/convert-to-recurring
```

```json
{
  "daysOfWeek": ["Friday", "Monday"],
  "startTime": "19:00",
  "endTime": "20:30",
  "startDate": "2026-08-28",
  "repeatType": "Occurrences",
  "occurrences": 4,
  "location": "Phòng Convert",
  "meetingLink": null
}
```

```json
{
  "patternId": "<new-uuid>",
  "sourceSessionId": "aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaa06",
  "generatedSessionsCount": 4,
  "message": "Đã chuyển buổi thành lịch lặp."
}
```

## Error codes (ổn định cho FE)

| Situation | Status | Code |
|---|---|---|
| Validation FluentValidation | 400 | `ValidationFailed` (middleware) |
| End ≤ Start (time range) | 400 | `Schedule.Session.InvalidTimeRange` |
| Session không Scheduled | 400 | `Schedule.Session.InvalidStatus` |
| Session đã có patternId | 400 | `Schedule.Session.AlreadyRecurring` |
| PatternId / SessionId empty | 400 | `Schedule.Pattern.PatternIdRequired` / `Schedule.Session.SessionIdRequired` |
| Overlap teacher | 409 | `Schedule.Session.Overlap` |
| Not found | 404 | — |
| Forbidden | 403 | — |
| Unauthorized | 401 | — |

## Seed

- Version: `2026.08.20.2`
- Chi tiết: [DATABASE_SEEDING.md](DATABASE_SEEDING.md) §6.8–6.10
