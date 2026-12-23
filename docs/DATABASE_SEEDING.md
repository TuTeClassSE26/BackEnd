# Database seeding — TuteClass Backend

Tài liệu **bắt buộc đồng bộ** với code trong `Infrastructure/Persistence/Seeders/`.

**Mỗi khi thêm / sửa / xóa data seed → phải cập nhật file này trong cùng PR**, đồng thời bump `SeedConstants.CurrentVersion` nếu nội dung data đổi.

---

## 1. Mục tiêu

- Dev/local có sẵn Roles, môn học, user demo, lớp + membership để test FE/BE.
- Lần đầu start API (khi bật seed) tạo data; lần sau **không** nhân bản.
- Đổi seeder → bump version; `AllowReseed=true` chạy lại các seeder theo thứ tự, không xóa dữ liệu trước. `AllowReseed=false` chỉ chạy targeted repairs và cập nhật marker version.

---

## 2. Cấu trúc code

```text
Infrastructure/Persistence/Seeders/
  DbSeeder.cs              # Điều phối migrate + version + gọi từng seeder
  IDataSeeder.cs
  SeedConstants.cs         # CurrentVersion, fixed Guid, email, password demo
  SeedHistory.cs           # Bảng marker __SeedHistory
  RoleSeeder.cs
  ServicePlanSeeder.cs    # Catalog Free / Monthly / Yearly / CreditPack, insert-only
  TeacherSubscriptionSeeder.cs # Gói Tháng còn hiệu lực cho teacher demo
  SubjectSeeder.cs
  CurriculumSeeder.cs     # Cây chương trình theo bộ sách, gồm RequirementLevel
  UserSeeder.cs
  ClassSeeder.cs
  ClassWorkspaceSeeder.cs
  ScheduleSeeder.cs
  ExamImportReviewSeeder.cs
  AssignmentSeeder.cs
  StudentAssessmentDemoSeeder.cs  # Tagged MCQ + graded attempts (popup đánh giá)
  StudentAssessmentTaxonomySeeder.cs  # Essay Toán 9 + errors[] verified (taxonomy)
  DatabaseOptions.cs
```

`DbSeeder` **không** chứa data demo — chỉ điều phối.

---

## 3. Config

Section `Database` trong `appsettings` / `.env`:

| Key | Dev khuyến nghị | Production |
|---|---|---|
| `ApplyMigrationsOnStartup` | `true` | tùy ops |
| `SeedOnStartup` | `true` | thường `false` hoặc chạy job riêng |
| `AllowReseed` | `true` | **`false`** |

Startup: `Program.cs` gọi `DbSeeder.InitializeAsync` trước `app.Run()`.

Version hiện tại trong code: **`SeedConstants.CurrentVersion` = `2026.11.10.1`** (đổi khi sửa data seed).

---

## 4. Luồng runtime

```text
Start API
  → Migrate (nếu ApplyMigrationsOnStartup)
  → SeedOnStartup = false? → dừng seed
  → Đọc __SeedHistory (Id = 1)
       ├─ Version khớp → targeted repairs → kết thúc, giữ marker
       ├─ Chưa có history → chạy toàn bộ IDataSeeder theo Order → cập nhật marker
       └─ Version lệch
            ├─ AllowReseed = true → chạy toàn bộ seeder theo Order → cập nhật marker
            └─ AllowReseed = false → targeted repairs → cập nhật marker
```

Targeted repairs hiện gọi `ServicePlanSeeder`, `TeacherSubscriptionSeeder`, rồi `UserSeeder`, `CurriculumSeeder`, `ClassSeeder`, `AssignmentSeeder`, `StudentAssessmentDemoSeeder`, `StudentAssessmentTaxonomySeeder`. Vì vậy AllowReseed=false không đồng nghĩa với không ghi database; SeedOnStartup=false mới bỏ qua toàn bộ seed. Migration vẫn có thể chạy nếu ApplyMigrationsOnStartup=true.

`ServicePlanSeeder` chỉ chèn mã gói chưa tồn tại, không cập nhật giá/quyền/trạng thái của bản ghi đã có. `AssignmentSeeder` / `StudentAssessmentDemoSeeder` / `StudentAssessmentTaxonomySeeder` idempotent (không wipe attempt demo). Marker version chỉ ghi phiên bản điều phối đã xử lý, không chứng minh mọi seeder đã chạy trong nhánh targeted repairs.

`WipeSeedOwnedDataAsync` và các helper xóa còn tồn tại trong file DbSeeder nhưng **không được RunAsync gọi**. Không cần reset/wipe dữ liệu để bổ sung gói dịch vụ.

Chi tiết helper wipe hiện có (không được RunAsync gọi):

Wipe chỉ xóa row thuộc fixed Guid/email trong `SeedConstants` (không xóa Roles hệ thống).
Trước khi xóa `Classes`, wipe phải xóa các bảng con FK `Restrict` (vd. `ClassInvitations`, sessions, lessons, assignments…).
`Attendance` và `Lessons` không còn `ClassId`: wipe theo `Lesson → ClassSession.ClassId` (xóa Attendance trước, rồi Lesson, rồi ClassSession / SchedulePattern).
`ExamImportJobs` FK `SessionId` + optional `AssignmentId`: wipe corrections / processed events / outbox / jobs **trước** Assignments và ClassSessions.
Chat (`ChatOutbox` → `ChatMessagePins` / `ChatReactions` / `ChatMessageMentions` / `ChatMessageUserStates` → `ChatAttachments` → `ChatMessages` / `ChatReadStates` / `ChatMembershipPeriods` → `ChatConversations`) phải xóa **trước** `Classes` vì FK Restrict. Wipe theo conversation thuộc seed classes; **không** seed lịch sử chat Removed cũ.
Assignments: xóa StudentAnswers → Attempts → QuestionOptions → Questions → Attachments → Grades → Submissions → Assignments.
Ngoài `SeedClassIds`, wipe còn xóa **mọi lớp** của seed teacher (`TeacherProfileId`) — lớp tạo qua API Create Class — để không chặn xóa `TeacherProfiles`.
Trước `TeacherProfiles`: xóa `TeacherSubscriptions`, rồi `SubscriptionPayments`, rồi `SubscriptionOrders` của giáo viên demo (kể cả đơn seed Tháng).

---
## 5. Danh sách seeder (Order)

| Order | Class | Trách nhiệm |
|---|---|---|
| 10 | `RoleSeeder` | Ensure Admin / Teacher / Student (bổ sung cho EF `HasData` Roles) |
| 20 | `SubjectSeeder` | Catalog 17 môn chuẩn |
| 25 | `ServicePlanSeeder` | Chèn catalog Free/Monthly/Yearly/CreditPack nếu chưa có; giữ giá và trạng thái admin |
| 30 | `UserSeeder` | User demo + profile + TeacherSubjects |
| 32 | `TeacherSubscriptionSeeder` | Gói Tháng đã thanh toán, còn hiệu lực, cho `teacher@tuteclass.local` |
| 35 | `CurriculumSeeder` | Cây chương / bài / yêu cầu cần đạt theo bộ sách. Cập nhật nút đã có, kể cả `RequirementLevel` (`Recognize`, `Understand`, `Apply`, `ApplyHigh`) |
| 40 | `ClassSeeder` | Lớp demo + ClassStudents |
| 45 | `ClassWorkspaceSeeder` | ClassNotes + ClassTodos (Overview) |
| 50 | `ScheduleSeeder` | SchedulePatterns + ClassSessions + Lessons + Attendance demo |
| 55 | `ExamImportReviewSeeder` | ReviewRequired import job + S3 `result.json` (wizard không cần AI) |
| 60 | `AssignmentSeeder` | Published MCQ exam (có tag curriculum) + essay exam (idempotent) trên Toán 9A |
| 65 | `StudentAssessmentDemoSeeder` | 10 MCQ tagged `cd.toan.9` + graded attempts theo persona + attendance + `StudentClassNotes` |
| 66 | `StudentAssessmentTaxonomySeeder` | Essay `essay-ch01` tagged Toán 9 + `AiFeedbackJson` errors[] verified theo persona; backfill MCQ `ERROR_CAUSE_UNKNOWN` |

Thêm seeder mới: tạo class `IDataSeeder`, đăng ký DI, cập nhật bảng này + section 6.

---

## 6. Data đã seed (inventory)

Cập nhật section này mỗi khi đổi data.

### 6.1 Roles

| RoleId | RoleName | Nguồn |
|---|---|---|
| 1 | Admin | EF `HasData` + `RoleSeeder` ensure |
| 2 | Teacher | EF `HasData` + `RoleSeeder` ensure |
| 3 | Student | EF `HasData` + `RoleSeeder` ensure |

### 6.2 Subjects (catalog hệ thống)

| SubjectName | NormalizedName | Fixed Guid (`SeedConstants`) |
|---|---|---|
| Toán | `toan` | `SubjectToanId` |
| Số học | `so hoc` | `SubjectSoHocId` |
| Đại số | `dai so` | `SubjectDaiSoId` |
| Đại số và Giải tích | `dai so va giai tich` | `SubjectDaiSoVaGiaiTichId` |
| Giải tích | `giai tich` | `SubjectGiaiTichId` |
| Hình học | `hinh hoc` | `SubjectHinhHocId` |
| Ngữ văn | `ngu van` | `SubjectVanId` |
| Tiếng Anh | `tieng anh` | `SubjectAnhId` |
| Vật lý | `vat ly` | `SubjectLyId` |
| Hóa học | `hoa hoc` | `SubjectHoaId` |
| Sinh học | `sinh hoc` | `SubjectSinhHocId` |
| Lịch sử | `lich su` | `SubjectLichSuId` |
| Địa lý | `dia ly` | `SubjectDiaLyId` |
| Tin học | `tin hoc` | `SubjectTinHocId` |
| GDCD | `gdcd` | `SubjectGdcdId` |
| Công nghệ | `cong nghe` | `SubjectCongNgheId` |
| Khác | `khac` | `SubjectKhacId` |

Status: `Active`.

### 6.3 Users (password chung: `Password123!`)

| Email | FullName | Role | Fixed UserId |
|---|---|---|---|
| `admin@tuteclass.local` | System Admin | Admin | `AdminUserId` |
| `teacher@tuteclass.local` | Nguyễn Lan | Teacher | `TeacherUserId` |
| `student1@tuteclass.local` | Minh Anh | Student | `Student1UserId` |
| `student2@tuteclass.local` | Bảo Khang | Student | `Student2UserId` |
| `student3@tuteclass.local` | Thảo Vy | Student | `Student3UserId` |
| `student4@tuteclass.local` … `student10@tuteclass.local` | Hoàng Phúc, Ngọc Lan, Quang Huy, Mai Chi, Đức Anh, Phương Linh, Gia Hân | Student | `SharedClassStudents` |
| `student11@tuteclass.local` … `student20@tuteclass.local` | Khánh Vy, Minh Khoa, Hà My, Tuấn Kiệt, Thanh Hà, Quốc Bảo, Lan Anh, Nhật Minh, Bảo Trâm, Hoàng Nam | Student | `ClassToan9BStudents` |

Profiles:

| Profile | Fixed Id | User |
|---|---|---|
| TeacherProfile | `TeacherProfileId` | teacher |
| StudentProfile | `Student1ProfileId` | student1 |
| StudentProfile | `Student2ProfileId` | student2 |
| StudentProfile | `Student3ProfileId` | student3 |

TeacherSubjects (teacher dạy): Toán, Anh.

Teacher Time Window mặc định **07:00–21:00** (cột `TeacherProfiles`, schema default — không seed riêng).
ClassSettings.SessionDurationMinutes mặc định **90** (schema default).

### 6.4 Classes + membership

| ClassName | Subject | GradeLevel | Fee | Fixed ClassId |
|---|---|---|---|---|
| Toán 9A | Toán | `9` | Monthly 1.200.000 | `ClassToan9Id` |
| Anh giao tiếp ĐH | Anh | `University` | PerSession 150.000 | `ClassAnhUniversityId` |
| Toán 9B | Toán | `9` | Monthly 1.200.000 | `ClassToan9BId` |

Teacher: Nguyễn Lan (`TeacherProfileId`). Status: `Active`. Mỗi lớp **10 học viên** đang học.

| Lớp | Sĩ số | Học viên |
|---|---|---|
| Toán 9A | 10 | Minh Anh, Bảo Khang, Thảo Vy + `SharedClassStudents` (student4–10) |
| Anh giao tiếp ĐH | 10 | Cùng 10 người với Toán 9A |
| Toán 9B | 10 | `ClassToan9BStudents` (student11–20), không trùng Toán 9A |

**Tái sử dụng lớp demo đã có:** `ClassSeeder` giải từng lớp demo về dòng đang giữ nó trước khi chèn. Nếu `Fixed ClassId` chưa có nhưng giáo viên demo đã có lớp **chưa xóa** cùng `NormalizedClassName` (DB cũ seed lớp demo dưới Guid khác), seeder dùng lại `ClassId` đó (log `ClassSeeder: demo class ... reusing it`) thay vì chèn mới, tránh vi phạm `UX_Classes_TeacherId_NormalizedClassName`. Membership và sửa `JoinedAt` Toán 9A gắn vào `ClassId` đã giải. Thay đổi này chỉ đổi cách seeder tìm dòng, không đổi data seed nên không bump `CurrentVersion`.

Membership cố định cũ vẫn giữ: `ClassStudentToanS1Id`, `ClassStudentToanS2Id`, `ClassStudentToanS3Id`, `ClassStudentAnhS1Id`, `ClassStudentAnhS3Id`. Học viên bổ sung dùng Guid `66666666-6666-6666-6666-6666666666{series}{slot}`.

Change Class demo: Bảo Khang vẫn chỉ ở Toán 9A (không ở Toán 9B), nên chuyển Toán 9A → Toán 9B vẫn được.

### 6.5 ClassNotes (Toán 9A — teacher tạo)

| Id | Content (rút gọn) |
|---|---|
| `ClassNoteToan1Id` | Luôn làm bài tập trước khi đến lớp. |
| `ClassNoteToan2Id` | Thứ 6 đi học để làm kiểm tra chương 4. |
| `ClassNoteToan3Id` | Cân nhắc nộp bài đúng hạn hơn mỗi tuần. |

### 6.6 ClassTodos (riêng từng user trên Toán 9A)

| Id | Owner | Title | Completed |
|---|---|---|---|
| `ClassTodoTeacherToan1Id` | teacher | Chấm bài kiểm tra chương 3 | yes |
| `ClassTodoTeacherToan2Id` | teacher | Chuẩn bị slide bài mới | no |
| `ClassTodoStudent1Toan1Id` | student1 | Ôn hình học chương 4 | no |
| `ClassTodoStudent1Toan2Id` | student1 | Nộp bài tập tuần 18 | yes |

### 6.7 Schedules (Toán 9A + Anh ĐH)

Giờ trên lịch là **ICT (UTC+7)**; DB lưu UTC. Ngày buổi neo theo **thứ Hai tuần hiện tại** lúc seed (calendar luôn có data quanh hôm nay).

| Pattern | Class | Rule | Repeat | Fixed PatternId |
|---|---|---|---|---|
| T2/T4/T6 18:00–20:00 | Toán 9A | 6 buổi (tuần này + tuần sau) | `AfterOccurrences` = 6 | `PatternToan9AWeeknightsId` |
| T7 19:00–21:00 | Toán 9A | 4 thứ Bảy | `UntilDate` | `PatternToan9ASaturdayId` |
| T3 19:00–21:00 | Anh ĐH | 4 buổi | `AfterOccurrences` = 4 | `PatternAnhUniversityId` |

Mỗi session có 1 `Lesson`. Session đã kết thúc → `Completed`; buổi thứ 3 của mỗi rule nếu đã qua được giữ `Status = Scheduled` và soft-delete (`IsDeleted = true`) để kiểm tra audit/query filter; còn lại `Scheduled`.

Session/Lesson sinh từ pattern dùng Guid kết hợp `PatternId + index`, giữ byte phân biệt pattern để không trùng ID giữa các rule.

Điểm danh mẫu (Toán 9A, 2 buổi đầu rule T2/T4/T6):

| Lesson | Minh Anh | Bảo Khang |
|---|---|---|
| Buổi 1 | Present | Absent (xin phép) |
| Buổi 2 | Present | Present |

### 6.8 Dữ liệu test Session Detail / Edit Single Session

Các session không lặp dưới đây thuộc lớp Toán 9A, dùng fixed Guid để test trực tiếp:

| Mục đích | Fixed SessionId | Thời gian ICT | Status | Lesson |
|---|---|---|---|---|
| GET detail + PATCH thành công | `ScheduleTestEditableSessionId` (`aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaa01`) | Thứ Hai tuần sau, 08:00–09:30 | `Scheduled` | Có (`ScheduleTestEditableLessonId`) |
| GET detail với lesson null | `ScheduleTestNoLessonSessionId` (`aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaa02`) | Thứ Ba tuần sau, 08:00–09:30 | `Scheduled` | Không |
| PATCH bị chặn bởi status | `ScheduleTestCompletedSessionId` (`aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaa03`) | Thứ Hai tuần trước, 08:00–09:30 | `Completed` | Không |
| PATCH session đã xóa trả 404 | `ScheduleTestDeletedSessionId` (`aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaa04`) | Thứ Tư tuần sau, 08:00–09:30 | `Scheduled`, `IsDeleted = true` | Không |
| Tạo tình huống overlap | `ScheduleTestOverlapBlockerSessionId` (`aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaa05`) | Thứ Hai tuần sau, 10:00–11:30 | `Scheduled` | Không |
| Convert buổi đơn → lịch lặp | `ScheduleTestConvertToRecurringSessionId` (`aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaa06`) | Thứ Sáu tuần sau, 19:00–20:30 | `Scheduled`, `PatternId = null` | Không |
| GET detail + khôi phục buổi nghỉ | `ScheduleTestCancelledSessionId` (`aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaa07`) | Thứ Năm tuần sau, 08:00–09:30 | `Cancelled`, có `CancellationReason` | Không |

Tài khoản test:

```text
teacher@tuteclass.local / Password123!
student1@tuteclass.local / Password123!
```

- Teacher dùng GET/PATCH; Student 1 dùng GET để kiểm tra quyền enrollment và nhận `403` khi PATCH.
- PATCH session editable sang khoảng 10:30–12:00 ICT cùng thứ Hai tuần sau sẽ giao với overlap blocker và trả `409 Schedule.Session.Overlap`.
- PATCH `/status` trên session cancelled dùng để kiểm tra detail reason và luồng `Cancelled -> Scheduled`.
- Mọi thời gian được tính theo thứ Hai tuần seed chạy; DB vẫn lưu UTC.

### 6.9 Dữ liệu test Recurring Edit (PUT pattern)

Pattern cố định `PatternRecurringEditId` (`99999999-9999-9999-9999-999999999904`) thuộc lớp Toán 9A: thứ Hai + thứ Tư, 08:00–09:30 ICT, `RepeatType = Occurrences` (4 buổi).

| Mục đích | Fixed Id | Thời gian ICT | Status |
|---|---|---|---|
| Future Scheduled — in-place update giờ | `ScheduleTestRecurringMonScheduledId` | Thứ Hai tuần sau, 08:00–09:30 | `Scheduled`, không lesson |
| Future Scheduled — cập nhật tại chỗ khi đổi thứ | `ScheduleTestRecurringWedScheduledId` | Thứ Tư tuần sau, 08:00–09:30 | `Scheduled`, không lesson |
| KEEP vì Completed | `ScheduleTestRecurringMonCompletedId` | Thứ Hai tuần seed, 08:00–09:30 | `Completed` |
| KEEP vì lesson có nội dung | `ScheduleTestRecurringWedProtectedLessonId` | Thứ Tư tuần +2, 08:00–09:30 | `Scheduled` + lesson `ScheduleTestRecurringProtectedLessonId` |

Ví dụ PUT cùng thứ, đổi giờ:

```http
PUT /api/schedules/patterns/99999999-9999-9999-9999-999999999904
Authorization: Bearer {teacher token}
```

```json
{
  "daysOfWeek": ["Monday", "Wednesday"],
  "startTime": "09:00",
  "endTime": "10:30",
  "repeatType": "Occurrences",
  "occurrences": 4,
  "location": "Phòng 202",
  "effectiveFrom": "2026-08-24T00:00:00"
}
```

Teacher: `teacher@tuteclass.local` / `Password123!`.

### 6.10 Convert buổi đơn + GET pattern (Edit Sidebar)

- **GET pattern:** dùng `PatternRecurringEditId` (`99999999-9999-9999-9999-999999999904`).
  - `location` / `meetingLink` lấy từ session Scheduled đại diện (gần nhất từ UtcNow; fallback buổi Scheduled mới nhất). Pattern entity không lưu 2 field này.
- **Convert:** dùng `ScheduleTestConvertToRecurringSessionId` (`aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaa06`).

```http
POST /api/schedules/sessions/aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaa06/convert-to-recurring
Authorization: Bearer {teacher token}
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

```http
GET /api/schedules/patterns/99999999-9999-9999-9999-999999999904
Authorization: Bearer {teacher or enrolled student token}
```

### 6.11 Published exam (Student Exam API)

Một bài `IsExam = true`, `Status = Published` trên lớp **Toán 9A** (Minh Anh + Bảo Khang enrolled). Không seed attempt — student start mới khi test.

| Mục | Fixed Guid |
|---|---|
| AssignmentId (examId) | `SeedPublishedExamId` (`eeeeeeee-eeee-eeee-eeee-eeeeeeeeee01`) |
| Question 1 (đáp án A = 11) | `SeedPublishedExamQuestion1Id` (`…ee11`) |
| Question 2 (đáp án B = x = 2) | `SeedPublishedExamQuestion2Id` (`…ee12`) |
| Question 3 (đáp án C = 16) | `SeedPublishedExamQuestion3Id` (`…ee13`) |

| Field | Giá trị |
|---|---|
| Title | Kiểm tra 15 phút — Đại số lớp 9 |
| Class | Toán 9A |
| Lesson | `ScheduleTestEditableLessonId` |
| DurationMinutes | 45 |
| TotalScore | 10.0 (câu 4+3+3) |
| Deadline | UtcNow + 30 ngày lúc seed |
| AssignmentType | `Exam` |
| Tags | `TagConfirmed` + `CurriculumNodeId` (`cd.toan.9.ch01.b01.k03` / `ch05.b01.k01`) |

Tài khoản:

```text
student1@tuteclass.local / Password123!   # Minh Anh — thấy bài, start/submit
student2@tuteclass.local / Password123!   # Bảo Khang — cùng lớp Toán 9A
student3@tuteclass.local / Password123!   # Thảo Vy — cùng lớp Toán 9A
teacher@tuteclass.local / Password123!    # Student APIs trả 403 (role Teacher)
```

```http
POST /api/auth/login
GET  /api/student/exams
GET  /api/student/exams/eeeeeeee-eeee-eeee-eeee-eeeeeeeeee01
POST /api/student/exams/eeeeeeee-eeee-eeee-eeee-eeeeeeeeee01/attempts
GET  /api/student/attempts/{attemptId}
PUT  /api/student/attempts/{attemptId}/answers/{questionId}
POST /api/student/attempts/{attemptId}/submit
GET  /api/student/attempts/{attemptId}/result
```

Đáp án đúng để ra 3/3:

| Câu | OptionId đúng |
|---|---|
| 1 | `eeeeeeee-eeee-eeee-eeee-eeeeeeeeee21` |
| 2 | `eeeeeeee-eeee-eeee-eeee-eeeeeeeeee32` |
| 3 | `eeeeeeee-eeee-eeee-eeee-eeeeeeeeee43` |

Body lưu đáp án:

```json
{ "selectedOptionId": "eeeeeeee-eeee-eeee-eeee-eeeeeeeeee21", "answerText": null }
```

Exam import (upload/review/verify/publish) **có** seed ReviewRequired job (section 6.12) để demo wizard khi AI offline. Publish seed job sẽ tạo thêm 1 bài Published mới — chỉ dùng preview/editor, tránh Publish trừ khi chấp nhận 2 bản ghi.

### 6.11b Student assessment demo (popup học sinh)

`StudentAssessmentDemoSeeder` (Order 65) nạp dữ liệu đủ cho overview / list fields / notes trên **Toán 9A**.

**10 bài MCQ Published** (GUID = `SeedConstants.AssessmentDemoId("a1"…"a10")`), mỗi câu `Score=1`, `TagConfirmed=true`, gắn knowledge `cd.toan.9…`:

| Key | Title | Chương trình | Câu |
|---|---|---|---|
| a1 | KT 15' — Phương trình quy về bậc nhất | `ch01.b01` | 6 |
| a2 | KT — Phương trình & hệ bậc nhất hai ẩn | `ch01.b02` | 6 |
| a3 | KT — Giải hệ bậc nhất hai ẩn | `ch01.b03` | 6 |
| a4 | KT — Bất đẳng thức | `ch02.b01` | 6 |
| a5 | KT — Bất phương trình bậc nhất một ẩn | `ch02.b02` | 6 |
| a6 | Ôn tập Chương 1–2 | trộn ch01–ch02 | 8 |
| a7 | KT — Căn thức cơ bản | `ch05.b01` (Chương Căn thức trong catalog CD) | 6 |
| a8 | KT — Phép tính căn bậc hai | `ch05.b02` | 6 |
| a9 | KT — Hệ thức lượng tam giác vuông | `ch06.b01` | 6 |
| a10 | KT — Đường tròn cơ bản | `ch07.b01` | 6 |

**Persona học sinh (attempt `Status=Graded`):**

| Học sinh | Persona | Số bài graded | Ghi chú list |
|---|---|---|---|
| Minh Anh | Xuất sắc / Up | 10 | `hasNote` |
| Bảo Khang | Giỏi, yếu Apply (đặc biệt Ch2) | 10 | — |
| Thảo Vy | Khá, tiến bộ | 10 | `hasNote` |
| Hoàng Phúc | Trung bình, lệch chương | 10 | — |
| Ngọc Lan | Kém → `LowAcademic` | 10 | — |
| Quang Huy | Khá + vắng ≥30% buổi → `FrequentAbsence` | 10 | — |
| Mai Chi | Chỉ a1–a2 → trend Insufficient | 2 | — |
| Đức Anh | Giỏi căn (ch05), yếu Ch1 | 10 | — |
| Phương Linh | Khá ổn định | 10 | `hasNote` |
| Gia Hân | Không attempt | 0 | — |

Attendance: mọi buổi completed Toán 9A có phiếu; Quang Huy `Absent` ~30% buổi đầu. Notes: 3 `StudentClassNotes` (Minh Anh, Thảo Vy, Phương Linh).

**Verify checklist**

1. Restart API với `SeedOnStartup=true` (targeted repair đủ nếu version đã apply).
2. Teacher → Toán 9A → danh sách: có điểm / học lực / icon ghi chú / cảnh báo.
3. Popup Minh Anh: ≥10 điểm biểu đồ, strengths/weaknesses không rỗng khi đủ ≥3 câu/nhóm.
4. Mai Chi: trend Insufficient; Gia Hân: `—`; Ngọc Lan: Weak; Quang Huy: FrequentAbsence.

### 6.11c Taxonomy essay errors (Toán 9A)

`StudentAssessmentTaxonomySeeder` (Order 66) bổ sung bài **`AssessmentDemoId("essay-ch01")`** — 2 câu ESSAY, `TagConfirmed=true`:

| Câu | Knowledge | Nội dung ngắn |
|---|---|---|
| q1 | `cd.toan.9.ch01.b01.k03` | PT tích / nhân tử |
| q2 | `cd.toan.9.ch02.b02.k02` | BPT / đổi chiều |

**Không** ghi taxonomy lên `SeedEssayExamId` (Toán 12 AI grading demo, đã untag khỏi analytics 9A).

| Học sinh | Verified root errors (ý) | Overview ERROR |
|---|---|---|
| Ngọc Lan | ≥2 (`FACTORISATION` + `CONDITION`/`LOGICAL`) | `EVALUATED` |
| Hoàng Phúc | ≥2 (ch02 condition) | `EVALUATED` |
| Bảo Khang | ≥2 (algebraic Apply) | `EVALUATED` |
| Đức Anh | ≥2 (ch01 factorisation) | `EVALUATED` |
| Thảo Vy | 1 verified + 1 `AI_DETECTED` | `INSUFFICIENT_DATA` |
| Minh Anh / Mai Chi / Gia Hân | không attempt essay-ch01 | không taxonomy essay |

MCQ a1–a10: answers sai được backfill `{ resultStatus: WRONG_ANSWER, errorCause: ERROR_CAUSE_UNKNOWN }` (không map taxonomy kiến thức).

**Verify checklist**

1. Restart API (`SeedOnStartup=true`) sau bump version `2026.11.10.1`.
2. Ngọc Lan popup / assessment: dimension ERROR `EVALUATED`, `VerifiedErrorCount ≥ 2`, reason `VERIFIED_CATEGORY:*` / `VERIFIED_CODE:*`.
3. Thảo Vy: ERROR vẫn insufficient (chỉ 1 root verified).
4. Essay Toán 12 vẫn không có `CurriculumNodeId` Toán 9.

### 6.12 Draft assignment + ReviewRequired import job (Teacher wizard)

| Mục | Fixed Guid |
|---|---|
| Draft AssignmentId | `SeedDraftAssignmentId` (`eeeeeeee-eeee-eeee-eeee-eeeeeeeeee02`) |
| Import JobId | `SeedReviewJobId` (`ffffffff-ffff-ffff-ffff-ffffffffff01`) |
| DocumentId | `SeedReviewDocumentId` (`…fff02`) |

| Field | Giá trị |
|---|---|
| Draft title | Nháp — Ôn tập phương trình bậc nhất |
| Draft status | `Draft` |
| Draft session | `ScheduleTestEditableSessionId` (tab Theo buổi) |
| Job status | `ReviewRequired` |
| Job → AssignmentId | = draft id (list API trả `importJobId`) |
| Artifact | S3 `imports/{jobId}/result.json` (3 MCQ) |

FE smoke:

```text
Login: teacher@tuteclass.local / Password123!
List: /teacher/assignments?classId=a3b53a6f-749a-4dfe-9436-1e7225529ff1
Click draft → /teacher/assignments/imports/ffffffff-ffff-ffff-ffff-ffffffffff01?classId=...&step=editor
```

Fallback URL trực tiếp (không cần click list):

```text
http://localhost:8081/teacher/assignments/imports/ffffffff-ffff-ffff-ffff-ffffffffff01?step=editor&classId=a3b53a6f-749a-4dfe-9436-1e7225529ff1
```

### 6.13 ServicePlans — Gói dịch vụ giáo viên

Nguồn: `ServicePlanSeeder`, Order = 25, đăng ký bằng IDataSeeder trong Infrastructure DI. Các GUID được khai báo trực tiếp trong SQL của seeder, chưa có hằng tương ứng trong SeedConstants.

| ServicePlanId | Code | Name | PriceVnd | DurationMonths | AllowsAi | IsAvailable |
|---|---|---|---|---|---|---|
| 99999999-0000-0000-0000-000000000001 | Free | Free | 0 | 0 | false | true |
| 99999999-0000-0000-0000-000000000002 | Monthly | Tháng | 0 | 1 | true | false |
| 99999999-0000-0000-0000-000000000003 | Yearly | Năm | 0 | 12 | true | false |
| 99999999-0000-0000-0000-000000000004 | CreditPack | Điểm AI mua thêm | 0 | 0 | false | false |

- `AiCreditQuota` seed: Free 0, Monthly 20000, Yearly 240000, CreditPack 5000 (số điểm cộng thêm mỗi lần mua).
- CreditPack không tạo kỳ mới: điểm được cộng vào kỳ đang chạy và hết hạn cùng kỳ đó. Migration `20261218054013_AddCreditPackPlan` cũng chèn sẵn bản ghi này.

- IsDeleted=false, CreatedAt=NOW(); các trường audit nullable còn lại không được seeder gán.
- Giá 0 của Monthly/Yearly/CreditPack là giá chưa cấu hình, **không phải gói trả phí miễn phí**. Admin cần đặt giá dương trước khi mở bán.
- Dùng INSERT ... ON CONFLICT (Code) DO NOTHING. Chạy lại không tạo bản sao và không ghi đè giá, tên, quyền hoặc trạng thái đã chỉnh; không tự khôi phục gói bị xóa mềm có cùng Code.
- Catalog không seed SubscriptionPayments và không cập nhật `TeacherProfiles.IsVip`. Quyền AI đọc từ `TeacherSubscriptions`, không từ `IsVip`.
- Phải áp dụng migration `20260918043751_AddTeacherSubscriptions` trước khi chạy seeder. Migration này không tự chèn catalog.
- SeedOnStartup=true: `ServicePlanSeeder` chạy trong full seed và targeted repairs, kể cả khi AllowReseed=false hoặc version đã khớp. SeedOnStartup=false: phải chủ động chạy seed qua quy trình triển khai.

`TeacherSubscriptionSeeder` (Order 32, sau `UserSeeder`) cấp gói Tháng cho giáo viên demo:

| Mục | Giá trị |
|---|---|
| Teacher | `teacher@tuteclass.local` / `TeacherProfileId` |
| SubscriptionOrderId | `SeedTeacherMonthlyOrderId` (`99999999-0000-0000-0000-000000000101`) |
| TeacherSubscriptionId | `SeedTeacherMonthlySubscriptionId` (`…0102`) |
| RequestId | `SeedTeacherMonthlyRequestId` (`…0103`) |
| OrderCode | `1` (dưới sequence PayOS bắt đầu ở `1000000000`) |
| Plan | Monthly, `DurationMonths = 1`, `AllowsAi = true`, `Status = Paid` |
| AmountVnd | `1` — mức danh nghĩa để thỏa `CK_SubscriptionOrders_Values` (`AmountVnd > 0`). Không phải giá bán. |
| Kỳ hiệu lực | `StartsAt = UtcNow`, `EndsAt = UtcNow + 1 tháng` lúc seed |

- Không tạo `SubscriptionPayments` và không gọi PayOS. Đơn `Paid` nên worker đối soát bỏ qua.
- Chạy lại khi kỳ seed còn hiệu lực: không tạo bản sao, không đẩy `EndsAt`.
- Kỳ seed đã hết và giáo viên không có gói Tháng/Năm khác đang hiệu lực: gia hạn thêm 1 tháng từ UtcNow.
- Giáo viên đã có kỳ `AllowsAi` khác còn hiệu lực: không cấp thêm và không gia hạn bản seed.
- Thiếu hồ sơ giáo viên demo hoặc thiếu gói Monthly: bỏ qua, không ném lỗi.
- Cùng `ServicePlanSeeder`, seeder này nằm trong targeted repairs. Restart API với `SeedOnStartup=true` là đủ để tài khoản demo có gói Tháng, kể cả khi version seed đã khớp.

Schema, quan hệ và index: mục 22 của [TuteClass_Database_Design.md](TuteClass_Database_Design.md). API quản trị giá: [SUBSCRIPTIONS.md](SUBSCRIPTIONS.md).

### 6.14 Chưa seed

Tuition, Materials, Notifications, … — thêm sau thì ghi vào section này.

---

## 7. Checklist khi seed thêm / sửa

1. [ ] Sửa / thêm file seeder tương ứng (không nhét vào `DbSeeder.cs`).
2. [ ] Thêm fixed Guid/email vào `SeedConstants` (+ mảng wipe nếu cần).
3. [ ] Cập nhật wipe order trong `DbSeeder` nếu có bảng mới.
4. [ ] **Bump** `SeedConstants.CurrentVersion`.
5. [ ] **Cập nhật file này** (section 5–6, version ở section 3).
6. [ ] Đăng ký DI nếu seeder mới; cập nhật [STRUCTURE.md](STRUCTURE.md) nếu đổi folder.
7. [ ] Dev: `AllowReseed=true` → restart API để verify reseed.

**PR thiếu cập nhật `DATABASE_SEEDING.md` khi đổi seed → chưa đạt review.**

---

## 8. Liên kết

- Quy chuẩn / sync doc: [CODING_STANDARDS.md](CODING_STANDARDS.md)
- Folder layout: [STRUCTURE.md](STRUCTURE.md)
- Schema Classes / Subjects: [TuteClass_Database_Design.md](TuteClass_Database_Design.md)
- Enum cấp lớp: `Domain/Enums/ClassGradeLevel.cs`, `ClassGradeLevels.cs`
