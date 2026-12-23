# TuteClass Database Design Document

## 1. Giới thiệu

TuteClass là hệ thống quản lý lớp học thêm tích hợp AI, phục vụ chính cho giáo viên dạy thêm và học sinh.

**Database:** PostgreSQL 17 + Npgsql (EF Core 8).

Database được thiết kế theo hướng:

- Hỗ trợ quản lý lớp học, lịch học, buổi học, điểm danh, học phí, bài tập/kiểm tra, tài liệu, thông báo.
- **Bài tập và kiểm tra dùng chung model `Assignments`**, phân biệt bằng cờ `IsExam` (không tách bảng `Tests`).
- **Nhập đề AI** dùng `ExamImportJobs` + `ExamImportQuestionCorrections`; khi giáo viên publish thì tạo `Assignment` (`IsExam = true`, `Status = Published`) — học sinh chỉ làm bài đã publish, không đọc `result.json` trên object storage.
- Tích hợp AI qua **Outbox** (`OutboxMessages`) và **inbox** (`ProcessedEvents`); file lớn nằm object storage, queue chỉ mang metadata.
- Mỗi giáo viên có **ngân hàng đề (`QuestionBankItems`)** để tái sử dụng cho nhiều lớp.
- Có bảng `Subjects` để gom dữ liệu theo môn học, phục vụ AI và analytics.
- Giáo viên dạy nhiều môn qua `TeacherSubjects`; môn mới qua `SubjectRequests` (admin duyệt).
- Các entity nghiệp vụ có kế thừa soft delete dùng cơ chế xóa mềm; không áp dụng bộ field này cho mọi bảng. `ExamViolations` là lịch sử event, không có soft delete riêng (mục 9.12).

---

## 2. Quy ước chung

### 2.1 Database & kiểu dữ liệu (PostgreSQL)

| Kiểu cũ (SQL Server) | Kiểu dùng (PostgreSQL) |
|---|---|
| `bit` | `boolean` |
| `uniqueidentifier` | `uuid` |
| `nvarchar(n)` | `varchar(n)` |
| `nvarchar(max)` | `text` |
| `datetime` | `timestamptz` |
| `GETDATE()` | `NOW()` |
| Filtered index `WHERE IsDeleted = 0` | Partial index `WHERE "IsDeleted" = false` |

**ASP.NET Core Identity:** bảng `Users` / `Roles` là schema nghiệp vụ. Map bằng custom user store tới Identity, hoặc đồng bộ Id với `AspNetUsers` — MVP không bắt buộc hai bộ bảng user song song.

### 2.2 Soft Delete + Audit

| Field | Type | Description |
|---|---|---|
| IsDeleted | boolean | Xóa mềm |
| DeletedAt | timestamptz null | Thời điểm xóa mềm |
| DeletedByUserId | uuid null | Người xóa mềm |
| CreatedAt | timestamptz | Thời điểm tạo |
| CreatedByUserId | uuid null | Người tạo (audit) |
| UpdatedAt | timestamptz null | Cập nhật gần nhất |
| UpdatedByUserId | uuid null | Người cập nhật (audit) |

```sql
UPDATE "Classes"
SET
    "IsDeleted" = true,
    "DeletedAt" = NOW(),
    "DeletedByUserId" = @CurrentUserId
WHERE "ClassId" = @ClassId;
```

### 2.3 Unique Index với Soft Delete

Partial index chỉ áp dụng bản ghi còn sống:

```sql
WHERE "IsDeleted" = false
```

---

# 3. User & Permission Management

## 3.1 Roles

### Mục đích

Định nghĩa vai trò hệ thống (Admin, Teacher, Student) và phân quyền nghiệp vụ.

### Fields

| Field | Type | Description |
|---|---|---|
| RoleId | int PK | Khóa chính (identity) |
| RoleName | varchar(50) | Tên role: Admin, Teacher, Student |
| Description | text null | Mô tả vai trò |
| IsDeleted | boolean | Xóa mềm |
| DeletedAt | timestamptz null | Thời điểm xóa mềm |
| DeletedByUserId | uuid null | Người xóa mềm |
| CreatedAt | timestamptz | Thời điểm tạo |
| UpdatedAt | timestamptz null | Cập nhật gần nhất |

### Quan hệ

```text
Roles (1) ---- (N) Users
```

### Index

```sql
CREATE UNIQUE INDEX UX_Roles_RoleName ON "Roles"("RoleName") WHERE "IsDeleted" = false;
```

---

## 3.2 Users

### Mục đích

Tài khoản người dùng — đăng nhập Local/Google OAuth, gắn một role và profile giáo viên hoặc học sinh.

### Fields

| Field | Type | Description |
|---|---|---|
| UserId | uuid PK | Khóa chính |
| RoleId | int FK | Vai trò (`Roles`) |
| FullName | varchar(255) | Họ tên |
| Email | varchar(255) | Email đăng nhập |
| GoogleId | varchar(128) null | Id Google OAuth |
| Provider | varchar(30) | Local, Google |
| EmailVerified | boolean | Email đã xác minh |
| PasswordHash | varchar(512) null | Hash mật khẩu (Local) |
| Phone | varchar(20) null | Số điện thoại |
| AvatarUrl | varchar(500) null | URL ảnh đại diện |
| Status | varchar(30) | Active, Inactive, Banned |
| LastLoginAt | timestamptz null | Đăng nhập gần nhất |
| IsDeleted | boolean | Xóa mềm |
| DeletedAt | timestamptz null | Thời điểm xóa mềm |
| DeletedByUserId | uuid null | Người xóa mềm |
| CreatedAt | timestamptz | Thời điểm tạo |
| CreatedByUserId | uuid null | Audit — người tạo |
| UpdatedAt | timestamptz null | Cập nhật gần nhất |
| UpdatedByUserId | uuid null | Audit — người cập nhật |

### Quan hệ

```text
Roles (1) ---- (N) Users
Users (1) ---- (N) RefreshTokens
Users (1) ---- (N) UserTokens
Users (1) ---- (0..1) TeacherProfiles
Users (1) ---- (0..1) StudentProfiles
Users (1) ---- (N) Notifications
Users (1) ---- (N) AIRequests
Users (1) ---- (N) AIUsageLimits
Users (1) ---- (N) Comments
Users (1) ---- (N) ActivityLogs
```

### Index

```sql
CREATE UNIQUE INDEX UX_Users_Email ON "Users"("Email") WHERE "IsDeleted" = false;
CREATE INDEX IX_Users_RoleId ON "Users"("RoleId") WHERE "IsDeleted" = false;
```

---

## 3.3 TeacherProfiles

### Mục đích

Hồ sơ mở rộng cho giáo viên — bio, gói VIP, thông tin ngân hàng nhận học phí, khung giờ dạy (Teacher Time Window), liên kết lớp/môn.

### Fields

| Field | Type | Description |
|---|---|---|
| TeacherId | uuid PK | Khóa chính |
| UserId | uuid FK | User tương ứng (1-1) |
| Bio | text null | Giới thiệu |
| IsVip | boolean | Cờ cũ; quyền AI hiện xác định từ TeacherSubscriptions còn hiệu lực (mục 22) |
| BankAccountNumber | varchar(50) null | Số tài khoản ngân hàng (STK) |
| BankName | varchar(100) null | BIN ngân hàng nhận VietQR; tên/mã cũ được chuẩn hóa qua TuitionBanks khi đọc/cập nhật profile |
| BankAccountHolderName | varchar(255) null | Tên chủ tài khoản |
| TeachingWindowStart | time | Đầu khung giờ dạy (giờ Việt Nam UTC+7). Mặc định **07:00**. Áp dụng cho **mọi lớp** của giáo viên. |
| TeachingWindowEnd | time | Cuối khung giờ dạy (giờ Việt Nam UTC+7). Mặc định **21:00**. Session phải kết thúc không sau mốc này. |
| IsDeleted | boolean | Xóa mềm |
| DeletedAt | timestamptz null | Thời điểm xóa mềm |
| DeletedByUserId | uuid null | Người xóa mềm |
| CreatedAt | timestamptz | Thời điểm tạo |
| UpdatedAt | timestamptz null | Cập nhật gần nhất |

### Quan hệ

```text
Users (1) ---- (1) TeacherProfiles
TeacherProfiles (1) ---- (N) Classes
TeacherProfiles (1) ---- (N) TeacherSubjects
TeacherProfiles (1) ---- (N) SubjectRequests
TeacherProfiles (1) ---- (N) QuestionBankItems
TeacherProfiles (1) ---- (N) Assignments
TeacherProfiles (1) ---- (N) ExamImportJobs
```

### Index

```sql
CREATE UNIQUE INDEX UX_TeacherProfiles_UserId ON "TeacherProfiles"("UserId") WHERE "IsDeleted" = false;
```

---

## 3.4 StudentProfiles

### Mục đích

Hồ sơ học sinh — thông tin cá nhân, phụ huynh, tham gia lớp và nộp/làm bài.

### Fields

| Field | Type | Description |
|---|---|---|
| StudentId | uuid PK | Khóa chính |
| UserId | uuid FK | User tương ứng (1-1) |
| DateOfBirth | timestamptz null | Ngày sinh (optional) |
| SchoolName | varchar(255) null | Trường đang học |
| ParentName | varchar(255) null | Tên phụ huynh |
| ParentPhone | varchar(20) null | SĐT phụ huynh |
| IsDeleted | boolean | Xóa mềm |
| DeletedAt | timestamptz null | Thời điểm xóa mềm |
| DeletedByUserId | uuid null | Người xóa mềm |
| CreatedAt | timestamptz | Thời điểm tạo |
| UpdatedAt | timestamptz null | Cập nhật gần nhất |

### Quan hệ

```text
Users (1) ---- (1) StudentProfiles
StudentProfiles (1) ---- (N) ClassStudents
StudentProfiles (1) ---- (N) Attendance
StudentProfiles (1) ---- (N) AssignmentSubmissions
StudentProfiles (1) ---- (N) AssignmentAttempts
StudentProfiles (1) ---- (N) TuitionInvoices
StudentProfiles (1) ---- (N) StudentTopicPerformances
StudentProfiles (1) ---- (N) StudentRiskAlerts
```

### Index

```sql
CREATE UNIQUE INDEX UX_StudentProfiles_UserId ON "StudentProfiles"("UserId") WHERE "IsDeleted" = false;
```

---

## 3.5 RefreshTokens

### Mục đích

Lưu refresh token để cấp lại JWT access token mà không bắt đăng nhập lại.

### Chức năng

- Cấp refresh token khi login (Local / Google OAuth).
- Rotate / revoke khi logout hoặc nghi ngờ lộ token.
- Hỗ trợ nhiều thiết bị (nhiều token / user).

### Fields

| Field | Type | Description |
|---|---|---|
| RefreshTokenId | uuid PK | Khóa chính |
| UserId | uuid FK | Chủ sở hữu token |
| TokenHash | varchar(512) | Hash của refresh token (không lưu plain text) |
| ExpiresAt | timestamptz | Hết hạn |
| CreatedAt | timestamptz | Thời điểm tạo |
| CreatedByIp | varchar(64) null | IP tạo token |
| RevokedAt | timestamptz null | Thời điểm thu hồi |
| RevokedByIp | varchar(64) null | IP thu hồi |
| ReplacedByTokenHash | varchar(512) null | Token mới thay thế (rotation) |
| IsDeleted | boolean | Xóa mềm (optional; có thể hard-delete token hết hạn bằng job) |

### Quan hệ

```text
Users (1) ---- (N) RefreshTokens
```

### Index / Unique

```sql
CREATE UNIQUE INDEX UX_RefreshTokens_TokenHash
ON "RefreshTokens"("TokenHash")
WHERE "IsDeleted" = false;

CREATE INDEX IX_RefreshTokens_UserId_ExpiresAt
ON "RefreshTokens"("UserId", "ExpiresAt")
WHERE "IsDeleted" = false AND "RevokedAt" IS NULL;
```

### Công dụng index

- `UX_RefreshTokens_TokenHash`: tra token khi refresh nhanh, không trùng hash.
- `IX_RefreshTokens_UserId_ExpiresAt`: liệt kê / dọn token theo user.

---

## 3.6 UserTokens

### Mục đích

Lưu mã một lần dùng cho luồng xác minh email và đặt lại mật khẩu. Email verification dùng token dài trong link; password reset dùng OTP 6 số. Database chỉ lưu dạng hash, không lưu plain text.

### Chức năng

- Tạo token xác minh email khi user đăng ký hoặc yêu cầu gửi lại email xác minh.
- Tạo OTP đặt lại mật khẩu khi user quên mật khẩu.
- Đánh dấu token đã dùng (`UsedAt`) hoặc bị thu hồi (`RevokedAt`) để chặn dùng lại.
- Dọn token hết hạn theo `TokenType` và `ExpiresAt`.

### Fields

| Field | Type | Description |
|---|---|---|
| UserTokenId | uuid PK | Khóa chính |
| UserId | uuid FK | Chủ sở hữu token |
| TokenType | varchar(80) | Loại token: EmailVerification, PasswordReset |
| TokenHash | varchar(256) | Hash của token, không lưu plain text |
| ExpiresAt | timestamptz | Hết hạn |
| UsedAt | timestamptz null | Thời điểm token được dùng |
| RevokedAt | timestamptz null | Thời điểm token bị thu hồi |
| IsDeleted | boolean | Xóa mềm |
| DeletedAt | timestamptz null | Thời điểm xóa mềm |
| DeletedByUserId | uuid null | Người xóa mềm |
| CreatedAt | timestamptz | Thời điểm tạo |
| CreatedByUserId | uuid null | Audit - người tạo |
| UpdatedAt | timestamptz null | Cập nhật gần nhất |
| UpdatedByUserId | uuid null | Audit - người cập nhật |

### Quan hệ

```text
Users (1) ---- (N) UserTokens
```

### Check Constraint

```sql
ALTER TABLE "UserTokens"
ADD CONSTRAINT CK_UserTokens_TokenType
CHECK ("TokenType" IN ('EmailVerification', 'PasswordReset'));
```

### Index / Unique

```sql
CREATE UNIQUE INDEX UX_UserTokens_TokenHash
ON "UserTokens"("TokenHash")
WHERE "IsDeleted" = false;

CREATE INDEX IX_UserTokens_UserId_TokenType
ON "UserTokens"("UserId", "TokenType")
WHERE "IsDeleted" = false;

CREATE INDEX IX_UserTokens_TokenType_ExpiresAt
ON "UserTokens"("TokenType", "ExpiresAt")
WHERE "IsDeleted" = false;
```

### Công dụng index

- `UX_UserTokens_TokenHash`: tra token/OTP nhanh khi verify/reset và đảm bảo hash không trùng.
- `IX_UserTokens_UserId_TokenType`: tìm các token còn sống theo user để revoke token cũ trước khi cấp token mới.
- `IX_UserTokens_TokenType_ExpiresAt`: dọn token hết hạn theo loại.

---

# 4. Subject Management

## 4.1 Subjects

### Mục đích

Danh mục môn học chuẩn hóa — gom lớp, topic AI, ngân hàng đề theo môn.

### Catalog mặc định hệ thống (seed)

| SubjectName | NormalizedName |
|---|---|
| Toán | `toan` |
| Lý | `ly` |
| Hóa | `hoa` |
| Anh | `anh` |
| Văn | `van` |

### Fields

| Field | Type | Description |
|---|---|---|
| SubjectId | uuid PK | Khóa chính |
| SubjectName | varchar(255) | Tên hiển thị |
| NormalizedName | varchar(255) | Tên chuẩn hóa (lowercase, không dấu) |
| Description | text null | Mô tả môn |
| Status | varchar(30) | Active, Inactive |
| CreatedByUserId | uuid null | Admin/user tạo |
| IsDeleted | boolean | Xóa mềm |
| DeletedAt | timestamptz null | Thời điểm xóa mềm |
| DeletedByUserId | uuid null | Người xóa mềm |
| CreatedAt | timestamptz | Thời điểm tạo |
| UpdatedAt | timestamptz null | Cập nhật gần nhất |

### Quan hệ

```text
Subjects (1) ---- (N) Classes
Subjects (1) ---- (N) TeacherSubjects
Subjects (1) ---- (N) Topics
Subjects (1) ---- (N) SubjectRequests   -- sau khi duyệt
```

### Index

```sql
CREATE UNIQUE INDEX UX_Subjects_NormalizedName ON "Subjects"("NormalizedName") WHERE "IsDeleted" = false;
```

---

## 4.2 TeacherSubjects

### Mục đích

Gán môn giáo viên dạy; đánh dấu môn chính (`IsPrimary`).

### Fields

| Field | Type | Description |
|---|---|---|
| TeacherSubjectId | uuid PK | Khóa chính |
| TeacherId | uuid FK | Giáo viên (`TeacherProfiles`) |
| SubjectId | uuid FK | Môn học |
| IsPrimary | boolean | Môn chính của GV |
| IsDeleted | boolean | Xóa mềm |
| DeletedAt | timestamptz null | Thời điểm xóa mềm |
| DeletedByUserId | uuid null | Người xóa mềm |
| CreatedAt | timestamptz | Thời điểm tạo |
| UpdatedAt | timestamptz null | Cập nhật gần nhất |

### Quan hệ

```text
TeacherProfiles (1) ---- (N) TeacherSubjects
Subjects (1) ---- (N) TeacherSubjects
```

### Index

```sql
CREATE UNIQUE INDEX UX_TeacherSubjects_TeacherId_SubjectId
ON "TeacherSubjects"("TeacherId", "SubjectId") WHERE "IsDeleted" = false;
CREATE INDEX IX_TeacherSubjects_SubjectId ON "TeacherSubjects"("SubjectId") WHERE "IsDeleted" = false;
```

---

## 4.3 SubjectRequests

### Mục đích

Giáo viên đề xuất môn mới; admin duyệt Pending → Approved/Rejected.

### Fields

| Field | Type | Description |
|---|---|---|
| SubjectRequestId | uuid PK | Khóa chính |
| RequestedByTeacherId | uuid FK | GV gửi yêu cầu |
| SubjectName | varchar(255) | Tên môn đề xuất |
| NormalizedName | varchar(255) | Tên chuẩn hóa |
| Description | text null | Lý do / mô tả |
| Status | varchar(30) | Pending, Approved, Rejected |
| ReviewedByAdminId | uuid FK null | Admin duyệt (`Users`) |
| ReviewedAt | timestamptz null | Thời điểm duyệt |
| ReviewNote | text null | Ghi chú admin |
| ApprovedSubjectId | uuid FK null | Môn tạo sau duyệt (`Subjects`) |
| IsDeleted | boolean | Xóa mềm |
| DeletedAt | timestamptz null | Thời điểm xóa mềm |
| DeletedByUserId | uuid null | Người xóa mềm |
| CreatedAt | timestamptz | Thời điểm tạo |
| UpdatedAt | timestamptz null | Cập nhật gần nhất |

### Quan hệ

```text
TeacherProfiles (1) ---- (N) SubjectRequests
Users (1) ---- (N) SubjectRequests   -- ReviewedByAdminId
Subjects (1) ---- (N) SubjectRequests   -- ApprovedSubjectId
```

### Index

```sql
CREATE INDEX IX_SubjectRequests_Status ON "SubjectRequests"("Status") WHERE "IsDeleted" = false;
CREATE UNIQUE INDEX UX_SubjectRequests_Teacher_NormalizedName_Pending
ON "SubjectRequests"("RequestedByTeacherId", "NormalizedName")
WHERE "Status" = 'Pending' AND "IsDeleted" = false;
```

---

# 5. Class Management

## 5.1 Classes

### Mục đích

Lớp học của giáo viên theo môn — học phí, trạng thái, liên kết bài tập/kiểm tra qua `Assignments` (`IsExam`).

### Fields

| Field | Type | Description |
|---|---|---|
| ClassId | uuid PK | Khóa chính |
| TeacherId | uuid FK | Giáo viên chủ lớp |
| SubjectId | uuid FK | Môn học |
| ClassName | varchar(255) | Tên lớp |
| ImageUrl | varchar(1000) null | URL ảnh đại diện lớp học |
| GradeLevel | varchar(20) | Cấp lớp: `1`…`12`, `University` (Đại học), `College` (Cao đẳng), `Other` |
| Description | text null | Mô tả |
| FeeType | varchar(30) | Free, PerSession, Monthly |
| FeeAmount | decimal(12,2) | Mức học phí |
| Status | varchar(30) | Draft, Active, Completed, Archived |
| IsDeleted | boolean | Xóa mềm |
| DeletedAt | timestamptz null | Thời điểm xóa mềm |
| DeletedByUserId | uuid null | Người xóa mềm |
| CreatedAt | timestamptz | Thời điểm tạo |
| CreatedByUserId | uuid null | Audit |
| UpdatedAt | timestamptz null | Cập nhật gần nhất |
| UpdatedByUserId | uuid null | Audit |

### Quan hệ

```text
TeacherProfiles (1) ---- (N) Classes
Subjects (1) ---- (N) Classes
Classes (1) ---- (1) ClassSettings
Classes (1) ---- (N) ClassStudents
Classes (1) ---- (N) ClassInvitations
Classes (1) ---- (N) ClassNotes
Classes (1) ---- (N) ClassTodos
Classes (1) ---- (N) SchedulePatterns
Classes (1) ---- (N) ClassSessions
Classes (1) ---- (N) Assignments          -- IsExam phân biệt bài tập / kiểm tra
Classes (1) ---- (N) ExamImportJobs       -- gián tiếp qua ClassSessions.SessionId
Classes (1) ---- (N) LearningMaterials
Classes (1) ---- (N) TuitionInvoices
Classes (1) ---- (N) StudentRiskAlerts
```

### Index

```sql
CREATE UNIQUE INDEX UX_Classes_TeacherId_ClassName
ON "Classes"("TeacherId", "ClassName") WHERE "IsDeleted" = false;
CREATE INDEX IX_Classes_TeacherId ON "Classes"("TeacherId") WHERE "IsDeleted" = false;
CREATE INDEX IX_Classes_SubjectId ON "Classes"("SubjectId") WHERE "IsDeleted" = false;
CREATE INDEX IX_Classes_GradeLevel ON "Classes"("GradeLevel") WHERE "IsDeleted" = false;
```

---

## 5.2 ClassSettings

### Mục đích

Cấu hình thiết lập riêng cho từng lớp học (1:1 với `Classes`) — duyệt học sinh, cho phép rời lớp, xem điểm, hiển thị bảng tin, thời lượng buổi học.

### Fields

| Field | Type | Description |
|---|---|---|
| ClassId | uuid PK, FK | Khóa chính và khóa ngoại liên kết `Classes(ClassId)` |
| RequireStudentApproval | boolean | Yêu cầu duyệt học sinh khi tham gia (Mặc định: false) |
| AllowStudentLeave | boolean | Cho phép học sinh tự rời lớp (Mặc định: true) |
| AllowFeedActivity | boolean | Bật/tắt bảng tin hoạt động (Mặc định: true) |
| SessionDurationMinutes | int | Thời lượng một buổi học của lớp, phút. Mặc định **90**. Calendar dùng để tạo slot; Create/Edit Session phải đúng duration này. |
| TuitionCycleMonths | int | Số tháng/kỳ khi Monthly, nguyên dương 1–120, mặc định **1** |
| TuitionCycleSessions | int | Số buổi lớp hoàn thành/kỳ khi PerSession, nguyên dương 1–10000, mặc định **8** |
| TuitionStartMonth | int | Tháng bắt đầu chu kỳ (1–12), mặc định **1** |
| TuitionStartDate | date nullable | Ngày bắt đầu kỳ thu Monthly do giáo viên chọn; buổi hoàn thành từ ngày này được tính theo kỳ. |
| TuitionEndDate | date nullable | Ngày kết thúc kỳ Monthly do giáo viên chọn (tính cả ngày này); các kỳ tiếp theo tiếp tục theo độ dài TuitionCycleMonths. |

### Quan hệ

```text
Classes (1) ---- (1) ClassSettings
```

---

## 5.3 ClassStudents

### Mục đích

Học sinh tham gia lớp — trạng thái ghi danh, ngày vào lớp.

### Fields

| Field | Type | Description |
|---|---|---|
| ClassStudentId | uuid PK | Khóa chính |
| ClassId | uuid FK | Lớp |
| StudentId | uuid FK | Học sinh |
| JoinedAt | timestamptz | Ngày tham gia |
| Status | varchar(30) | Pending, Active, Rejected, Left, Removed |
| IsDeleted | boolean | Xóa mềm |
| DeletedAt | timestamptz null | Thời điểm xóa mềm |
| DeletedByUserId | uuid null | Người xóa mềm |
| CreatedAt | timestamptz | Thời điểm tạo |
| UpdatedAt | timestamptz null | Cập nhật gần nhất |

### Quan hệ

```text
Classes (1) ---- (N) ClassStudents
StudentProfiles (1) ---- (N) ClassStudents
```

### Index

```sql
CREATE UNIQUE INDEX UX_ClassStudents_ClassId_StudentId
ON "ClassStudents"("ClassId", "StudentId") WHERE "IsDeleted" = false;
CREATE INDEX IX_ClassStudents_StudentId ON "ClassStudents"("StudentId") WHERE "IsDeleted" = false;
```

---

## 5.3 ClassInvitations

### Mục đích

Mã/link mời học sinh vào lớp — có hạn và giới hạn lượt dùng.

### Fields

| Field | Type | Description |
|---|---|---|
| InvitationId | uuid PK | Khóa chính |
| ClassId | uuid FK | Lớp được mời |
| InviteCode | varchar(20) | Mã ngắn (human-readable) |
| InviteToken | varchar(128) | Token dài (URL) |
| MaxUses | int null | Số lượt tối đa (null = không giới hạn) |
| UsedCount | int | Đã dùng |
| ExpiresAt | timestamptz null | Hết hạn |
| IsActive | boolean | Còn hiệu lực |
| CreatedByUserId | uuid FK | GV tạo mời |
| IsDeleted | boolean | Xóa mềm |
| DeletedAt | timestamptz null | Thời điểm xóa mềm |
| DeletedByUserId | uuid null | Người xóa mềm |
| CreatedAt | timestamptz | Thời điểm tạo |
| UpdatedAt | timestamptz null | Cập nhật gần nhất |

### Quan hệ

```text
Classes (1) ---- (N) ClassInvitations
Users (1) ---- (N) ClassInvitations   -- CreatedByUserId
```

### Index

```sql
CREATE UNIQUE INDEX UX_ClassInvitations_InviteCode
ON "ClassInvitations"("InviteCode") WHERE "IsDeleted" = false;
CREATE UNIQUE INDEX UX_ClassInvitations_InviteToken
ON "ClassInvitations"("InviteToken") WHERE "IsDeleted" = false;
```

---

## 5.4 ClassNotes

### Mục đích

Ghi chú / nội quy / nhắc nhở của **giáo viên chủ lớp** — hiện trên Overview của GV và HS trong lớp. **Xóa cứng** (không soft-delete).

### Fields

| Field | Type | Description |
|---|---|---|
| ClassNoteId | uuid PK | Khóa chính |
| ClassId | uuid FK | Lớp |
| Content | text | Nội dung ghi chú |
| CreatedByUserId | uuid FK | GV tạo |
| CreatedAt | timestamptz | Thời điểm tạo |
| UpdatedAt | timestamptz null | Cập nhật gần nhất |
| UpdatedByUserId | uuid null | Người sửa gần nhất |

### Quan hệ

```text
Classes (1) ---- (N) ClassNotes
Users (1) ---- (N) ClassNotes   -- CreatedByUserId
```

### Index

```sql
CREATE INDEX IX_ClassNotes_ClassId_CreatedAt ON "ClassNotes"("ClassId", "CreatedAt");
```

---

## 5.5 ClassTodos

### Mục đích

Việc cần làm **riêng từng user** trong một lớp (GV hoặc HS). Chỉ owner đọc/sửa/xóa. **Xóa cứng**.

### Fields

| Field | Type | Description |
|---|---|---|
| ClassTodoId | uuid PK | Khóa chính |
| ClassId | uuid FK | Lớp |
| OwnerUserId | uuid FK | Chủ sở hữu todo |
| Title | varchar(500) | Tiêu đề |
| IsCompleted | boolean | Đã xong |
| DueAt | timestamptz null | Hạn (tuỳ chọn) |
| CreatedAt | timestamptz | Thời điểm tạo |
| UpdatedAt | timestamptz null | Cập nhật gần nhất |

### Quan hệ

```text
Classes (1) ---- (N) ClassTodos
Users (1) ---- (N) ClassTodos   -- OwnerUserId
```

### Index

```sql
CREATE INDEX IX_ClassTodos_ClassId_OwnerUserId_IsCompleted_CreatedAt
ON "ClassTodos"("ClassId", "OwnerUserId", "IsCompleted", "CreatedAt");
```

---

# 6. Schedule & Lesson Management

## 6.1 SchedulePatterns

### Mục đích

Mẫu lịch lặp theo tuần cho lớp — sinh `ClassSessions` tự động. FE gọi đây là **Teaching Schedule / Rule**. Một pattern = **một khung giờ + nhiều thứ** (vd. T2/T4/T6 18:00–20:00). Khung giờ khác (T7 19:00–21:00) = pattern mới.

Một lớp có nhiều pattern độc lập. Chi tiết create/edit: mục 19.2.

### Fields

| Field | Type | Description |
|---|---|---|
| PatternId | uuid PK | Khóa chính — FE dùng làm `scheduleId` |
| ClassId | uuid FK | Lớp |
| DaysOfWeek | varchar(64) | Ngày trong tuần (vd: Mon,Wed,Fri) |
| StartTime | varchar(8) | Giờ bắt đầu (HH:mm:ss) — chung cho mọi ngày của rule |
| EndTime | varchar(8) | Giờ kết thúc |
| StartDate | timestamptz | Ngày bắt đầu áp dụng |
| EndDate | timestamptz null | Ngày kết thúc đã tính (AfterOccurrences → ngày buổi cuối; UntilDate → until; None → = StartDate) |
| RepeatEndType | varchar(30) | `RepeatEndType`: None, AfterOccurrences, UntilDate |
| Occurrences | int null | Số buổi khi `AfterOccurrences`; null trong các trường hợp khác |
| IsDeleted | boolean | Xóa mềm |
| DeletedAt | timestamptz null | Thời điểm xóa mềm |
| DeletedByUserId | uuid null | Người xóa mềm |
| CreatedAt | timestamptz | Thời điểm tạo |
| UpdatedAt | timestamptz null | Cập nhật gần nhất |

### Quan hệ

```text
Classes (1) ---- (N) SchedulePatterns
SchedulePatterns (1) ---- (N) ClassSessions
```

### Index

```sql
CREATE INDEX IX_SchedulePatterns_ClassId ON "SchedulePatterns"("ClassId") WHERE "IsDeleted" = false;
```

---

## 6.2 ClassSessions

### Mục đích

Buổi học cụ thể trên lịch — có thể sinh từ pattern hoặc tạo thủ công.

### Fields

| Field | Type | Description |
|---|---|---|
| SessionId | uuid PK | Khóa chính |
| ClassId | uuid FK | Lớp |
| PatternId | uuid FK null | Pattern sinh ra (nullable) |
| StartDateTime | timestamptz | Bắt đầu buổi |
| EndDateTime | timestamptz | Kết thúc buổi |
| Location | varchar(255) null | Địa điểm |
| MeetingLink | varchar(500) null | Link online |
| Status | varchar(30) | `SessionStatus`: Scheduled, Completed, Cancelled. DB check constraint chỉ cho phép ba giá trị này |
| CancellationReason | varchar(500) null | Lý do nghỉ; chỉ dùng khi `Status = Cancelled` |
| IsDeleted | boolean | Xóa mềm |
| DeletedAt | timestamptz null | Thời điểm xóa mềm |
| DeletedByUserId | uuid null | Người xóa mềm |
| CreatedAt | timestamptz | Thời điểm tạo |
| UpdatedAt | timestamptz null | Cập nhật gần nhất |

### Quan hệ

```text
Classes (1) ---- (N) ClassSessions
SchedulePatterns (1) ---- (N) ClassSessions
ClassSessions (1) ---- (0..1) Lessons
ClassSessions (1) ---- (N) ExamImportJobs
```

### Index

```sql
CREATE INDEX IX_ClassSessions_ClassId_StartDateTime
ON "ClassSessions"("ClassId", "StartDateTime") WHERE "IsDeleted" = false;
CREATE INDEX IX_ClassSessions_PatternId ON "ClassSessions"("PatternId")
WHERE "PatternId" IS NOT NULL AND "IsDeleted" = false;
```

---

## 6.3 Lessons

### Mục đích

Nội dung giảng dạy của **một** `ClassSession` (0..1). Thời gian buổi lấy từ `ClassSession.StartDateTime` / `EndDateTime` (UTC / `timestamptz`). Lớp lấy qua `Lesson → Session → Class`.

### Fields

| Field | Type | Description |
|---|---|---|
| LessonId | uuid PK | Khóa chính |
| SessionId | uuid FK | Buổi lịch — bắt buộc, unique (một session tối đa một lesson) |
| Title | varchar(255) | Tiêu đề buổi |
| ContentSummary | text null | Tóm tắt nội dung |
| TeacherNote | text null | Ghi chú GV |
| IsDeleted | boolean | Xóa mềm |
| DeletedAt | timestamptz null | Thời điểm xóa mềm |
| DeletedByUserId | uuid null | Người xóa mềm |
| CreatedAt | timestamptz | Thời điểm tạo |
| UpdatedAt | timestamptz null | Cập nhật gần nhất |

### Quan hệ

```text
ClassSessions (1) ---- (0..1) Lessons
Lessons (1) ---- (N) Attendance
Lessons (1) ---- (N) LearningMaterials
Lessons (1) ---- (N) Assignments
Lessons (1) ---- (N) Comments
```

### Index

```sql
CREATE UNIQUE INDEX UX_Lessons_SessionId
ON "Lessons"("SessionId") WHERE "IsDeleted" = false;
```

---

## 6.4 Attendance

### Mục đích

Điểm danh học sinh theo buổi học (`Lesson`).

### Fields

| Field | Type | Description |
|---|---|---|
| AttendanceId | uuid PK | Khóa chính |
| LessonId | uuid FK | Buổi học |
| StudentId | uuid FK | Học sinh |
| Status | varchar(20) | `AttendanceStatus`: Present (mặc định khi điểm danh), Absent |
| Reason | text null | Lý do vắng (nếu có) |
| CheckedAt | timestamptz null | Thời điểm điểm danh |
| IsDeleted | boolean | Xóa mềm |
| DeletedAt | timestamptz null | Thời điểm xóa mềm |
| DeletedByUserId | uuid null | Người xóa mềm |
| CreatedAt | timestamptz | Thời điểm tạo |
| UpdatedAt | timestamptz null | Cập nhật gần nhất |

### Quan hệ

```text
Lessons (1) ---- (N) Attendance
StudentProfiles (1) ---- (N) Attendance
```

### Index

```sql
CREATE UNIQUE INDEX UX_Attendance_LessonId_StudentId
ON "Attendance"("LessonId", "StudentId") WHERE "IsDeleted" = false;
CREATE INDEX IX_Attendance_StudentId ON "Attendance"("StudentId") WHERE "IsDeleted" = false;
```

---

# 7. Tuition Management

## 7.1 TuitionInvoices

### Mục đích

Khoản học phí tự động theo lớp và học sinh, thu theo số tháng hoặc số buổi. Month/Year là tháng/năm bắt đầu kỳ; PeriodMonths hoặc CycleSessions xác định độ dài kỳ. PeriodStart/PeriodEnd lưu mốc thực tế. Đơn giá, số đơn vị và tổng tiền được lưu cố định khi phát hành; giáo viên không cần thao tác chốt học phí.

### Fields

| Field | Type | Description |
|---|---|---|
| InvoiceId | uuid PK | Khóa chính |
| ClassId | uuid FK | Lớp |
| StudentId | uuid FK | Học sinh |
| Month | int | Tháng bắt đầu kỳ (1–12) |
| Year | int | Năm bắt đầu kỳ |
| PeriodMonths | int | Số tháng của kỳ Monthly; bằng 0 với kỳ theo số buổi mới |
| PeriodStart | timestamptz | Bắt đầu kỳ, dùng cùng ClassId/StudentId để chống tạo trùng |
| PeriodEnd | timestamptz | Kết thúc kỳ: đầu kỳ kế tiếp với Monthly, lúc buổi cuối hoàn thành với PerSession |
| PeriodNumber | int | Thứ tự kỳ, lưu cố định để tạo nội dung KyN/năm |
| CycleSessions | int | Số buổi của kỳ PerSession; bằng 0 với kỳ Monthly và khoản thu cũ |
| FeeType | varchar(30) | Cách tính lúc phát hành: Monthly hoặc PerSession |
| UnitAmount | decimal(12,2) | Đơn giá tháng/buổi lúc phát hành |
| Units | int | Số tháng/buổi tính phí |
| Amount | decimal(12,2) | Số tiền |
| Status | varchar(30) | Unpaid (chưa nộp), Pending (chờ giáo viên xác nhận), Paid (đã nộp) |
| DueDate | timestamptz | Hạn thanh toán |
| IsDeleted | boolean | Xóa mềm |
| DeletedAt | timestamptz null | Thời điểm xóa mềm |
| DeletedByUserId | uuid null | Người xóa mềm |
| CreatedAt | timestamptz | Thời điểm tạo |
| UpdatedAt | timestamptz null | Cập nhật gần nhất |

### Quan hệ

```text
Classes (1) ---- (N) TuitionInvoices
StudentProfiles (1) ---- (N) TuitionInvoices
TuitionInvoices (1) ---- (N) TuitionPayments
```

### Index

```sql
CREATE UNIQUE INDEX UX_TuitionInvoices_ClassId_StudentId_PeriodStart
ON "TuitionInvoices"("ClassId", "StudentId", "PeriodStart") WHERE "IsDeleted" = false;
```

---

## 7.2 TuitionPayments

### Mục đích

Lưu lịch sử báo chuyển khoản và ghi nhận thu tiền mặt. Mỗi khoản thu có tối đa một giao dịch đang chờ hoặc đã xác nhận; các lần bị từ chối vẫn được giữ trong lịch sử. Luồng hiện tại thu đủ từng khoản, chưa hỗ trợ trả một phần.

### Fields

| Field | Type | Description |
|---|---|---|
| PaymentId | uuid PK | Khóa chính |
| InvoiceId | uuid FK | Hóa đơn |
| Amount | decimal(12,2) | Số tiền trả |
| PaymentMethod | varchar(50) | Cash hoặc VietQR |
| Status | varchar(30) | Pending, Confirmed hoặc Rejected |
| ReportedByUserId | uuid | Người báo chuyển khoản hoặc giáo viên ghi nhận thu tiền mặt; cột nghiệp vụ, không khai báo FK |
| ReviewedByUserId | uuid null | Giáo viên xử lý; không khai báo FK |
| ReviewedAt | timestamptz null | Thời điểm giáo viên xác nhận đã nhận/chưa nhận |
| BankBin | varchar(6) null | BIN ngân hàng tại thời điểm báo chuyển khoản |
| BankAccountNumber | varchar(50) null | Số tài khoản nhận tiền được lưu theo giao dịch |
| BankAccountHolderName | varchar(255) null | Tên người nhận được lưu theo giao dịch |
| TransferContent | varchar(25) null | Nội dung chuyển khoản rút gọn |
| PaidAt | timestamptz | Thời điểm nhận tiền, chỉ dùng khi Status = Confirmed; giao dịch chưa nhận giữ giá trị mặc định của entity |
| Note | text null | Ghi chú |
| IsDeleted | boolean | Xóa mềm |
| DeletedAt | timestamptz null | Thời điểm xóa mềm |
| DeletedByUserId | uuid null | Người xóa mềm |
| CreatedAt | timestamptz | Thời điểm tạo |
| UpdatedAt | timestamptz null | Cập nhật gần nhất |

### Quan hệ

```text
TuitionInvoices (1) ---- (N) TuitionPayments
```

### Index

```sql
CREATE UNIQUE INDEX "IX_TuitionPayments_InvoiceId" ON "TuitionPayments"("InvoiceId")
WHERE "IsDeleted" = false AND "Status" IN ('Pending', 'Confirmed');
```

### Luồng tháng/kỳ và xác nhận

- Theo tháng: đơn giá × số tháng học sinh đã tham gia trong kỳ; tháng tham gia tính trọn tháng. Theo buổi: đơn giá × số buổi Completed đã kết thúc, trong kỳ và bắt đầu từ ngày học sinh tham gia; không phụ thuộc điểm danh. Lớp Free không tạo khoản thu.
- Khoản thu tự phát hành khi tải danh sách: Monthly theo số tháng nguyên từ đầu kỳ; PerSession theo số buổi nguyên, chỉ phát hành khi lớp hoàn thành đủ số buổi. Sắp buổi Completed theo thời gian, bỏ buổi hủy/chưa hoàn thành; học sinh chỉ trả buổi từ JoinedAt. Phần chưa đủ số buổi chờ kỳ hoàn thành. Giáo viên không cần chốt; API chốt/preview thủ công đã gỡ.
- Hạn nộp mặc định là cuối kỳ với phí tháng, cuối kỳ cộng 7 ngày với phí buổi; mốc tháng/ngày tính theo UTC+7, lưu UTC. Các khoản chưa nộp trong kỳ cũ giữ hạn gốc và hiển thị quá hạn, vẫn cho phép thanh toán. Service ngăn kỳ chồng lấn và tạo trùng khi tải đồng thời.
- Checkout trả nội dung không dấu, không khoảng trắng theo mẫu `Toan9A-T10/2026-MinhAnh` hoặc `Toan9A-Ky1/2026-MinhAnh`. Kỳ dùng PeriodNumber lưu khi phát hành, năm là năm bắt đầu kỳ. Tên học sinh lấy hai từ cuối. Giữ tháng/kỳ và năm, rút gọn tên khi vượt 25 ký tự. Nội dung hiển thị, sao chép và QR giống nhau; lưu vào TuitionPayments.TransferContent và Note khi báo chuyển khoản.
- Quá hạn là thuộc tính tính từ DueDate và trạng thái chưa Paid, không phải giá trị lưu trong Status. FE ưu tiên nhãn chờ xác nhận khi Pending; quá hạn vẫn cho thanh toán.
- Học sinh báo đã chuyển: Unpaid → Pending, tạo giao dịch Pending và khóa checkout/báo thêm. Giáo viên Đã nhận: giao dịch Confirmed, khoản thu Paid. Giáo viên Chưa nhận: giao dịch Rejected, khoản thu Unpaid, mở lại checkout.
- Tiền mặt chỉ giáo viên ghi nhận trên khoản Unpaid, tạo giao dịch Cash/Confirmed và chuyển khoản thu sang Paid. Học sinh không cần thao tác.
- Thông tin ngân hàng được lưu trên giao dịch để đối soát sau khi giáo viên đổi profile. Các thao tác ghi dùng transaction và khóa bản ghi; chỉ khoản Confirmed được tính doanh thu.

Schema bổ sung bởi migration `20261005165148_AddTuitionSettlement`, đã áp dụng vào PostgreSQL local trong phiên triển khai này. Môi trường khác cần chạy migration riêng; không suy ra trạng thái triển khai từ tài liệu. Không thay đổi dữ liệu seed hoặc seed version.

Migration `20261005201227_AddSessionTuitionCycles` bổ sung chu kỳ buổi và mốc thời gian kỳ, đã áp dụng local. Khoản thu cũ được điền mốc thời gian từ Month/Year/PeriodMonths, giữ nguyên tiền/trạng thái/thanh toán. Index PeriodStart cho phép nhiều kỳ buổi trong cùng tháng. Cả hai chu kỳ dùng int, không hỗ trợ số lẻ. Đổi cài đặt không sửa khoản thu đã phát hành và không tạo kỳ mới chồng lấn. Chu kỳ buổi mặc định 8 cho lớp cũ, giáo viên có thể sửa.

---

# 8. Learning Material Management

## 8.1 LearningMaterials

### Mục đích

Kho tài liệu của giáo viên, hỗ trợ file và link; một tài liệu có thể được gắn vào nhiều buổi học qua `SessionMaterials`. Các cột `ExtractedText`, `AIProcessed`, `Summary` vẫn có trong schema; luồng Materials hiện tại không thực hiện trích xuất hoặc tóm tắt AI.

### Fields

| Field | Type | Description |
|---|---|---|
| MaterialId | uuid PK | Khóa chính |
| ClassId | uuid FK null | Lớp liên quan; tài liệu trong kho riêng có thể không thuộc lớp |
| LessonId | uuid FK null | Liên kết Lessons còn giữ trong schema; gắn tài liệu vào buổi học hiện dùng SessionMaterials |
| FolderId | uuid FK null | Thư mục MaterialFolders; null là thư mục gốc |
| Title | varchar(255) | Tiêu đề |
| FileName | varchar(255) null | Tên file gốc; link không có tên file |
| FileUrl | varchar(500) | Object key trên S3 đối với file; URL HTTP/HTTPS đối với link |
| FileSize | bigint | Dung lượng file theo byte; mặc định 0 |
| ContentType | varchar(150) null | MIME type của file |
| StorageBucket | varchar(255) null | Bucket lưu file |
| MaterialType | varchar(50) | Nhóm do service kiểm tra: media, docs, links; PDF thuộc docs |
| ExtractedText | text null | Nội dung trích xuất |
| AIProcessed | boolean | Đã xử lý AI |
| Summary | text null | Tóm tắt AI |
| UploadedByUserId | uuid FK | Người upload |
| IsDeleted | boolean | Xóa mềm |
| DeletedAt | timestamptz null | Thời điểm xóa mềm |
| DeletedByUserId | uuid null | Người xóa mềm |
| CreatedAt | timestamptz | Thời điểm tạo |
| UpdatedAt | timestamptz null | Cập nhật gần nhất |

### Quan hệ

```text
Classes (1) ---- (N) LearningMaterials
Lessons (1) ---- (N) LearningMaterials
Users (1) ---- (N) LearningMaterials   -- UploadedByUserId
MaterialFolders (1) ---- (N) LearningMaterials -- FolderId nullable
ClassSessions (1) ---- (N) SessionMaterials (N) ---- (1) LearningMaterials
```

### Index

```sql
CREATE INDEX IX_LearningMaterials_ClassId ON "LearningMaterials"("ClassId") WHERE "IsDeleted" = false;
CREATE INDEX IX_LearningMaterials_LessonId ON "LearningMaterials"("LessonId")
WHERE "LessonId" IS NOT NULL AND "IsDeleted" = false;
```

---

## 8.2 MaterialFolders

Thư mục riêng của giáo viên, tổ chức theo cây. `OwnerId` tham chiếu `Users.UserId`, không phải `TeacherProfiles.TeacherId`.

| Field | Type | Description |
|---|---|---|
| FolderId | uuid PK | Khóa chính |
| OwnerId | uuid FK | Chủ sở hữu trong Users |
| ParentFolderId | uuid FK null | Thư mục cha; null là cấp gốc |
| Name | varchar(255) | Tên hiển thị |
| NormalizedName | varchar(255) | Tên được chuẩn hóa Unicode và viết hoa để kiểm tra trùng |
| IsDeleted | boolean | Xóa mềm |
| DeletedAt | timestamptz null | Thời điểm xóa mềm |
| DeletedByUserId | uuid null | Người xóa mềm |
| CreatedAt | timestamptz | Thời điểm tạo |
| UpdatedAt | timestamptz null | Cập nhật gần nhất |

FK `OwnerId`, `ParentFolderId` và `LearningMaterials.FolderId` dùng `Restrict`. Service kiểm tra quyền sở hữu, trùng tên và ngăn chuyển thư mục vào chính nó hoặc thư mục con.

Index trong migration:

- `IX_MaterialFolders_OwnerId_NormalizedName`: unique `(OwnerId, NormalizedName)` khi `IsDeleted = false AND ParentFolderId IS NULL`.
- `IX_MaterialFolders_OwnerId_ParentFolderId_NormalizedName`: unique `(OwnerId, ParentFolderId, NormalizedName)` khi `IsDeleted = false AND ParentFolderId IS NOT NULL`.
- `IX_MaterialFolders_ParentFolderId`: index FK thư mục cha.
- `IX_LearningMaterials_FolderId`: index FK thư mục của tài liệu.

Xóa thư mục chuyển file và thư mục con trực tiếp lên thư mục cha, rồi giữ thư mục đã xóa ở trạng thái soft delete. Service thực hiện trong transaction và từ chối nếu gây trùng tên thư mục tại đích. Thao tác này giữ nguyên liên kết tài liệu với buổi học.

## 8.3 SessionMaterials

Bảng liên kết tài liệu với buổi học, cho phép dùng lại một tài liệu trong nhiều buổi.

| Field | Type | Description |
|---|---|---|
| SessionId | uuid PK, FK | Tham chiếu ClassSessions.SessionId |
| MaterialId | uuid PK, FK | Tham chiếu LearningMaterials.MaterialId |

- Khóa chính ghép `(SessionId, MaterialId)` ngăn gắn trùng một tài liệu vào cùng buổi.
- Hai FK dùng `Cascade` khi xóa vật lý bản ghi cha; bảng không có cột soft delete hoặc audit.
- `IX_SessionMaterials_MaterialId` hỗ trợ truy vấn theo tài liệu.
- Gỡ tài liệu khỏi buổi học chỉ xóa bản ghi liên kết, giữ tài liệu trong kho và file trên S3.
- Xóa tài liệu khỏi kho là soft delete; service từ chối nếu tài liệu còn gắn với buổi học chưa xóa. Luồng xóa kho hiện không xóa object trên S3.

Các thay đổi trên có trong migrations `20260928225625_AddSessionMaterialLibrary` và `20260928233130_AddMaterialLibraryFolders`. Đây là mô tả code/migration, không xác nhận database triển khai đã áp dụng chúng. Module Materials hiện chưa có seeder tạo dữ liệu mẫu.

---

# 9. Assignment & Exam Management (gộp bài tập + kiểm tra)

> **Quyết định thiết kế:** Không tách bảng `Tests`. Mọi bài giao cho lớp đều là `Assignments`.  
> Đánh dấu `IsExam = true` khi đó là bài kiểm tra (có thời gian làm bài, câu hỏi chấm điểm, attempt…).  
> `IsExam = false` → bài tập thường (nộp file / mô tả, có thể kèm câu hỏi tùy chọn).

## 9.1 Assignments

### Mục đích

Lưu bài giáo viên giao cho một lớp (và tùy chọn gắn buổi học) — vừa bài tập, vừa kiểm tra.

### Chức năng

- Tạo bài tập / bài kiểm tra cho lớp hoặc một buổi học.
- `IsExam`: phân biệt kiểm tra vs bài tập thường.
- Đính kèm file; AI hỗ trợ sinh đề.
- Có thể **lấy từ ngân hàng đề** (`SourceBankItemId`) hoặc **lưu vào ngân hàng** khi tạo/sửa.
- Theo dõi trạng thái Draft / Published / Closed.

### Fields

| Field | Type | Description |
|---|---|---|
| AssignmentId | uuid PK | Khóa chính |
| ClassId | uuid FK | Lớp được giao |
| LessonId | uuid FK null | Buổi học liên quan (nullable) |
| Title | varchar(255) | Tiêu đề |
| Description | text null | Mô tả / đề bài dạng text |
| IsExam | boolean | `true` = bài kiểm tra; `false` = bài tập thường |
| AssignmentType | varchar(50) null | Homework, Project, Reading, Quiz, Midterm, Final… |
| AllowLateSubmission | boolean | Cho phép nộp trễ (thường dùng khi không phải exam timed) |
| AI_Generated | boolean | Có hỗ trợ AI khi tạo |
| Deadline | timestamptz null | Hạn |
| DurationMinutes | int null | Thời gian làm bài (phút) — chủ yếu khi `IsExam = true` |
| TotalScore | decimal(5,2) null | Tổng điểm tối đa — khi có câu hỏi / exam |
| CreatedByTeacherId | uuid FK | Giáo viên tạo (`TeacherProfiles`) |
| SourceBankItemId | uuid FK null | Copy từ item ngân hàng đề (nullable) |
| FolderId | uuid FK null | Thư mục trong Assignment Bank; null là Root nếu bài còn thuộc kho |
| IsRemovedFromBank | boolean | Default false; loại khỏi kho, không xóa Assignment khỏi hệ thống |
| BankRemovedAt | timestamptz null | Thời điểm loại khỏi kho |
| BankRemovedByUserId | uuid null | User thực hiện loại khỏi kho |
| ConcurrencyToken | uuid | Optimistic concurrency khi tổ chức kho |
| Status | varchar(30) | Draft, Published, Closed |
| IsDeleted | boolean | Xóa mềm |
| DeletedAt | timestamptz null | Thời điểm xóa |
| DeletedByUserId | uuid null | Người xóa |
| CreatedAt | timestamptz | Ngày tạo |
| CreatedByUserId | uuid null | Audit |
| UpdatedAt | timestamptz null | Ngày cập nhật |
| UpdatedByUserId | uuid null | Audit |

### Quan hệ

```text
Classes (1) ---- (N) Assignments
Lessons (1) ---- (N) Assignments
TeacherProfiles (1) ---- (N) Assignments
QuestionBankItems (1) ---- (N) Assignments   -- SourceBankItemId

Assignments (1) ---- (N) AssignmentAttachments
Assignments (1) ---- (N) AssignmentQuestions
Assignments (1) ---- (N) AssignmentSubmissions
Assignments (1) ---- (N) AssignmentAttempts
Assignments (1) ---- (0..1) ExamImportJobs   -- AssignmentId sau khi publish (nullable, unique)
```

### Index

```sql
CREATE INDEX IX_Assignments_ClassId_Deadline
ON "Assignments"("ClassId", "Deadline")
WHERE "IsDeleted" = false;

CREATE INDEX IX_Assignments_ClassId_IsExam
ON "Assignments"("ClassId", "IsExam")
WHERE "IsDeleted" = false;

CREATE INDEX IX_Assignments_SourceBankItemId
ON "Assignments"("SourceBankItemId")
WHERE "SourceBankItemId" IS NOT NULL AND "IsDeleted" = false;
```

### Ghi chú nghiệp vụ

- Không unique `(ClassId, Title, Deadline)` — giáo viên có thể tạo nhiều bài trùng tên.
- Khi `IsExam = true`: nên có `DurationMinutes`, `TotalScore`, và/hoặc danh sách `AssignmentQuestions`.
- Khi `IsExam = false`: thường dùng nộp file qua `AssignmentSubmissions`; câu hỏi là tùy chọn.
- Exam import publish tạo `Assignment` với `IsExam = true`, `AssignmentType = Exam`, `AI_Generated = true`, `Status = Published`. Học sinh chỉ thấy bài `Published`.

---

## 9.2 AssignmentAttachments

### Mục đích

File đính kèm của bài (PDF đề, ảnh, Word…).

### Fields

| Field | Type | Description |
|---|---|---|
| AttachmentId | uuid PK | Khóa chính |
| AssignmentId | uuid FK | Bài |
| FileUrl | varchar(500) | URL (Cloudinary…) |
| FileName | varchar(255) | Tên file |
| FileType | varchar(50) | Loại file |
| IsDeleted | boolean | Xóa mềm |
| DeletedAt | timestamptz null | Thời điểm xóa |
| DeletedByUserId | uuid null | Người xóa |
| CreatedAt | timestamptz | Ngày tạo |
| UpdatedAt | timestamptz null | Ngày cập nhật |

### Index

```sql
CREATE INDEX IX_AssignmentAttachments_AssignmentId
ON "AssignmentAttachments"("AssignmentId")
WHERE "IsDeleted" = false;
```

---

## 9.3 AssignmentQuestions

### Mục đích

Câu hỏi thuộc một `Assignment` (đặc biệt khi `IsExam = true`; bài tập thường cũng có thể dùng).

### Fields

| Field | Type | Description |
|---|---|---|
| QuestionId | uuid PK | Khóa chính |
| AssignmentId | uuid FK | Bài chứa câu hỏi |
| QuestionType | varchar(30) | MCQ, Essay, TrueFalse, ShortAnswer… |
| Content | text | Nội dung câu hỏi |
| Rubric | text null | Tiêu chí/thang điểm chi tiết dạng JSON cho câu tự luận (ESSAY) |
| TeacherReferenceJson | text null | Nguồn lời giải giáo viên và phiên bản: text/tệp gốc, job OCR, kết quả nhận diện, trạng thái duyệt và approvedSolution; lưu riêng với Rubric. Cập nhật bằng compare-and-swap để loại kết quả cũ. |
| Score | decimal(5,2) | Điểm câu |
| OrderIndex | int | Thứ tự |
| CurriculumNodeId | uuid FK null | Nút kiến thức đã xác nhận. Chương và bài đọc từ cây cha. Restrict tới `CurriculumNodes` |
| CognitiveLevel | varchar(20) null | `Recognize`, `Understand`, `Apply` |
| TagSource | varchar(20) null | `Matrix`, `AiSuggested`, `Teacher` |
| TagConfidence | numeric(4,3) null | Độ tin cậy gợi ý AI, 0–1 |
| TagConfirmed | boolean | Mặc định false. Chỉ thẻ đã xác nhận được giữ khi publish |
| IsDeleted | boolean | Xóa mềm |
| DeletedAt | timestamptz null | Thời điểm xóa |
| DeletedByUserId | uuid null | Người xóa |
| CreatedAt | timestamptz | Ngày tạo |
| UpdatedAt | timestamptz null | Ngày cập nhật |

### Quan hệ

```text
Assignments (1) ---- (N) AssignmentQuestions
AssignmentQuestions (1) ---- (N) AssignmentQuestionOptions
AssignmentQuestions (1) ---- (N) QuestionTopics
AssignmentQuestions (1) ---- (N) StudentAnswers
CurriculumNodes (1) ---- (N) AssignmentQuestions
```

### Index

```sql
CREATE INDEX IX_AssignmentQuestions_AssignmentId_OrderIndex
ON "AssignmentQuestions"("AssignmentId", "OrderIndex")
WHERE "IsDeleted" = false;

CREATE INDEX IX_AssignmentQuestions_CurriculumNodeId
ON "AssignmentQuestions"("CurriculumNodeId");
```

---

## 9.4 AssignmentQuestionOptions

### Mục đích

Phương án trắc nghiệm cho câu `MCQ` / `TrueFalse`.

### Fields

| Field | Type | Description |
|---|---|---|
| OptionId | uuid PK | Khóa chính |
| QuestionId | uuid FK | Câu hỏi |
| Content | text | Nội dung lựa chọn |
| IsCorrect | boolean | Đáp án đúng |
| OrderIndex | int null | Thứ tự hiển thị |
| IsDeleted | boolean | Xóa mềm |
| DeletedAt | timestamptz null | Thời điểm xóa |
| DeletedByUserId | uuid null | Người xóa |
| CreatedAt | timestamptz | Ngày tạo |
| UpdatedAt | timestamptz null | Ngày cập nhật |

### Index

```sql
CREATE INDEX IX_AssignmentQuestionOptions_QuestionId
ON "AssignmentQuestionOptions"("QuestionId")
WHERE "IsDeleted" = false;
```

---

## 9.5 AssignmentSubmissions

### Mục đích

Bài nộp của học sinh (file/text) — dùng cho bài tập thường; với exam cũng có thể lưu file bổ sung nếu cần.

### Fields

| Field | Type | Description |
|---|---|---|
| SubmissionId | uuid PK | Khóa chính |
| AssignmentId | uuid FK | Bài |
| StudentId | uuid FK | Học sinh |
| Content | text null | Bài làm dạng text |
| FileUrl | varchar(500) null | File nộp |
| FileName | varchar(255) null | Tên file |
| Status | varchar(30) | Draft, Submitted, Late, Graded |
| SubmittedAt | timestamptz null | Thời điểm nộp |
| AIReview | text null | Nhận xét AI (nếu có) |
| SimilarityScore | decimal(5,2) null | Điểm tương đồng (nếu bật sau) |
| TeacherFeedback | text null | Nhận xét GV |
| IsDeleted | boolean | Xóa mềm |
| DeletedAt | timestamptz null | Thời điểm xóa |
| DeletedByUserId | uuid null | Người xóa |
| CreatedAt | timestamptz | Ngày tạo |
| UpdatedAt | timestamptz null | Ngày cập nhật |

### Quan hệ

```text
Assignments (1) ---- (N) AssignmentSubmissions
StudentProfiles (1) ---- (N) AssignmentSubmissions
AssignmentSubmissions (1) ---- (1) Grades
```

### Index

```sql
CREATE UNIQUE INDEX UX_AssignmentSubmissions_AssignmentId_StudentId
ON "AssignmentSubmissions"("AssignmentId", "StudentId")
WHERE "IsDeleted" = false;
```

---

## 9.6 AssignmentAttempts

### Mục đích

Lượt làm bài có chấm theo câu hỏi (chủ yếu khi `IsExam = true`).

### Fields

| Field | Type | Description |
|---|---|---|
| AttemptId | uuid PK | Khóa chính |
| AssignmentId | uuid FK | Bài kiểm tra / bài có câu hỏi |
| StudentId | uuid FK | Học sinh |
| StartedAt | timestamptz | Bắt đầu |
| ExpiresAt | timestamptz null | Hết giờ làm bài (server-authoritative; chốt lúc start, không đổi khi sửa Deadline bài) |
| SubmittedAt | timestamptz null | Nộp |
| ViolationCount | integer | Default 0; số incident được tính, không phải số raw event |
| SubmitReason | varchar(30) null | STUDENT_SUBMIT, TIME_EXPIRED; ANTI_CHEAT_VIOLATION giữ tương thích dữ liệu cũ |
| LastViolationAt | timestamptz null | Thời gian server của vi phạm được tính gần nhất |
| Score | decimal(5,2) null | Tổng điểm attempt |
| Status | varchar(30) | InProgress, Submitted, Graded, Expired, Failed |
| ConcurrencyToken | uuid | Optimistic concurrency khi lưu đáp án / nộp / hết giờ |
| TeacherFeedback | text null | Nhận xét chung của GV khi chấm attempt |
| GradesPublishedAt | timestamptz null | Attempt grade publication timestamp; null before publication. Students see score/answers only when set |
| IsDeleted | boolean | Xóa mềm |
| DeletedAt | timestamptz null | Thời điểm xóa |
| DeletedByUserId | uuid null | Người xóa |
| CreatedAt | timestamptz | Ngày tạo |
| UpdatedAt | timestamptz null | Ngày cập nhật |

### Quan hệ

```text
Assignments (1) ---- (N) AssignmentAttempts
StudentProfiles (1) ---- (N) AssignmentAttempts
AssignmentAttempts (1) ---- (N) StudentAnswers
AssignmentAttempts (1) ---- (N) ExamViolations
```

### Index

```sql
CREATE INDEX IX_AssignmentAttempts_AssignmentId_StudentId
ON "AssignmentAttempts"("AssignmentId", "StudentId")
WHERE "IsDeleted" = false;

CREATE INDEX IX_AssignmentAttempts_StudentId
ON "AssignmentAttempts"("StudentId")
WHERE "IsDeleted" = false;

CREATE UNIQUE INDEX UX_AssignmentAttempts_Active_AssignmentId_StudentId
ON "AssignmentAttempts"("AssignmentId", "StudentId")
WHERE "IsDeleted" = false AND "Status" = 'InProgress';
```

Mỗi học sinh chỉ có **một** attempt `InProgress` trên cùng một bài (unique partial index).

---

## 9.7 StudentAnswers

### Mục đích

Câu trả lời từng câu trong một attempt.

### Fields

| Field | Type | Description |
|---|---|---|
| AnswerId | uuid PK | Khóa chính |
| AttemptId | uuid FK | Lượt làm |
| QuestionId | uuid FK | Câu hỏi (`AssignmentQuestions`) |
| AnswerText | text null | Trả lời tự luận / short answer (có thể chứa markdown + `$latex$`) |
| SelectedOptionId | uuid FK null | Lựa chọn MCQ |
| Score | decimal(5,2) null | Điểm câu |
| Feedback | text null | Nhận xét theo câu |
| AiSuggestedScore | decimal(5,2) null | AI suggestion, separate from teacher Score |
| AiFeedbackJson | jsonb null | HTTP camelCase result or async step_evaluations/ai_result; overwritten on re-evaluation |
| GradingStatus | varchar(50) | UNGRADED (default), AI_SUGGESTED, AI_FAILED, TEACHER_CONFIRMED |
| GradedBy | varchar(50) null | Teacher decision source (GradedByTypes); async receiver also uses AI marker |
| IsDeleted | boolean | Xóa mềm |
| DeletedAt | timestamptz null | Thời điểm xóa |
| DeletedByUserId | uuid null | Người xóa |
| CreatedAt | timestamptz | Ngày tạo |
| UpdatedAt | timestamptz null | Ngày cập nhật |

### Quan hệ

```text
AssignmentAttempts (1) ---- (N) StudentAnswers
AssignmentQuestions (1) ---- (N) StudentAnswers
StudentAnswers (1) ---- (N) StudentAnswerAttachments
```

### Index

```sql
CREATE UNIQUE INDEX UX_StudentAnswers_AttemptId_QuestionId
ON "StudentAnswers"("AttemptId", "QuestionId")
WHERE "IsDeleted" = false;
```

---

## 9.7a StudentAnswerAttachments

### Mục đích

Tệp học sinh nộp kèm câu **tự luận** (ảnh PNG/JPEG/WEBP, PDF, DOCX). Backend lưu object storage; DOCX được enqueue convert → `PreviewKey` (PDF) để GV/HS xem trước.

Giới hạn MVP: tối đa **10** tệp / câu; mỗi tệp ≤ 5 MB.

### Fields

| Field | Type | Description |
|---|---|---|
| AttachmentId | uuid PK | Khóa chính |
| AnswerId | uuid FK | Câu trả lời (`StudentAnswers`) |
| FileName | varchar(255) | Tên object (guid + extension) |
| OriginalName | varchar(255) | Tên file client |
| ContentType | varchar(127) | MIME type |
| ObjectKey | varchar(500) | Key S3 file gốc |
| PreviewKey | varchar(500) null | Key PDF xem trước (DOCX → `.preview.pdf`; null với ảnh/PDF gốc) |
| SizeBytes | bigint | Kích thước |
| IsDeleted | boolean | Xóa mềm |
| DeletedAt | timestamptz null | Thời điểm xóa |
| DeletedByUserId | uuid null | Người xóa |
| CreatedAt | timestamptz | Ngày tạo |
| UpdatedAt | timestamptz null | Ngày cập nhật |

### Quan hệ

```text
StudentAnswers (1) ---- (N) StudentAnswerAttachments
```

FK `AnswerId` → `StudentAnswers` **Restrict**.

### Index

```sql
CREATE INDEX IX_StudentAnswerAttachments_AnswerId
ON "StudentAnswerAttachments"("AnswerId")
WHERE "IsDeleted" = false;
```

### Ghi chú API

- Upload: `POST /api/student/attempts/{attemptId}/answers/{questionId}/files`
- Xóa mềm: `DELETE /api/student/attempts/{attemptId}/answers/{questionId}/files/{attachmentId}`
- Response trả `Url` / `PreviewUrl` (presigned GET, tối đa 1 giờ)

---

## 9.7b AttemptAnswerAnnotations

### Mục đích

Layer chấm (nét, ghi chú, shape) của giáo viên trên **một tệp bài làm** (`StudentAnswerAttachments`). Gắn đúng `AttemptId` / `QuestionId` / `AttachmentId`. Không sửa file gốc.

### Fields

| Field | Type | Description |
|---|---|---|
| AnnotationId | uuid PK | Khóa chính |
| AttemptId | uuid FK | Lượt làm bài |
| QuestionId | uuid | Câu hỏi |
| AttachmentId | uuid FK | Tệp bài làm |
| PayloadJson | jsonb | Snapshot layers (`layerKey`, `pageIndex`, annotations) |
| Revision | int | Phiên bản optimistic concurrency |
| IsDeleted | boolean | Xóa mềm |
| DeletedAt | timestamptz null | Thời điểm xóa |
| DeletedByUserId | uuid null | Người xóa |
| CreatedAt | timestamptz | Ngày tạo |
| UpdatedAt | timestamptz null | Ngày cập nhật |

### Quan hệ

```text
AssignmentAttempts (1) ---- (N) AttemptAnswerAnnotations
StudentAnswerAttachments (1) ---- (N) AttemptAnswerAnnotations
```

### Index

```sql
CREATE UNIQUE INDEX UX_AttemptAnswerAnnotations_Attempt_Question_Attachment
ON "AttemptAnswerAnnotations"("AttemptId", "QuestionId", "AttachmentId")
WHERE "IsDeleted" = false;

CREATE INDEX IX_AttemptAnswerAnnotations_AttachmentId
ON "AttemptAnswerAnnotations"("AttachmentId");
```

### Ghi chú API

- GET/PUT `/api/assignments/{assignmentId}/attempts/{attemptId}/questions/{questionId}/attachments/{attachmentId}/annotations`
- PUT gửi `expectedRevision`; lệch → HTTP 409
- Chỉ ghi DB khi giáo viên bấm Lưu, không autosave từng nét

---

## 9.8 Grades

### Mục đích

Điểm chốt gắn với bài nộp (`AssignmentSubmissions`). Với exam, điểm từ attempt có thể đồng bộ vào đây hoặc chấm trực tiếp trên attempt — service quyết định; MVP giữ Grades gắn Submission khi có submission.

### Fields

| Field | Type | Description |
|---|---|---|
| GradeId | uuid PK | Khóa chính |
| SubmissionId | uuid FK | Bài nộp |
| Score | decimal(5,2) | Điểm |
| MaxScore | decimal(5,2) null | Thang điểm |
| Feedback | text null | Nhận xét |
| GradedByTeacherId | uuid FK null | Người chấm |
| GradedAt | timestamptz null | Thời điểm chấm |
| IsDeleted | boolean | Xóa mềm |
| DeletedAt | timestamptz null | Thời điểm xóa |
| DeletedByUserId | uuid null | Người xóa |
| CreatedAt | timestamptz | Ngày tạo |
| UpdatedAt | timestamptz null | Ngày cập nhật |

### Index

```sql
CREATE UNIQUE INDEX UX_Grades_SubmissionId
ON "Grades"("SubmissionId")
WHERE "IsDeleted" = false;
```

---

## 9.9 ExamImportJobs

### Mục đích

Job nhập đề thi từ PDF/DOCX: giáo viên upload → Backend lưu original lên object storage → Outbox publish `ExamImportRequested` → AI xử lý → Backend nhận progress/completed/failed → giáo viên review/verify/publish thành `Assignment`.

Student **không** đọc artifact AI (`preview.pdf` / `result.json`) trực tiếp.

### Fields

| Field | Type | Description |
|---|---|---|
| JobId | uuid PK | Khóa chính |
| DocumentId | uuid | Id tài liệu (correlation với AI; bắt buộc) |
| TeacherId | uuid FK | Giáo viên import (`TeacherProfiles`) |
| ExamName | varchar(255) | Tên đề |
| SubjectId | uuid FK | Môn |
| GradeId | varchar(50) | Khối/cấp (cùng convention `ClassGradeLevel`) |
| SessionId | uuid FK | Buổi học gắn đề (`ClassSessions`) |
| OriginalFileName | varchar(255) | Tên file client |
| OriginalBucket | varchar(100) null | Bucket file gốc |
| OriginalKey | varchar(500) null | Key file gốc (`imports/{jobId}/original/source.pdf\|.docx`) |
| PreviewBucket | varchar(100) null | Bucket preview AI |
| PreviewKey | varchar(500) null | Key `preview.pdf` |
| ResultBucket | varchar(100) null | Bucket `result.json` |
| ResultKey | varchar(500) null | Key `result.json` |
| Status | varchar(30) | Enum `ExamImportStatus` (string): Queued, Uploading, Processing, ReviewRequired, Verified, Published, Failed |
| Progress | int | 0–100 (`CK_ExamImportJobs_Progress`) |
| CurrentStage | varchar(100) null | Stage pipeline AI (queued, downloading, extracting, …) |
| ErrorCode | varchar(100) null | Mã lỗi an toàn cho FE |
| ErrorMessage | varchar(1000) null | Thông báo lỗi |
| CompletedAt | timestamptz null | Khi vào ReviewRequired / Published / Failed |
| ConcurrencyToken | uuid | Chống ghi đè khi event RabbitMQ stale |
| AssignmentId | uuid FK null | Assignment đã publish (1 job ↔ 1 exam) |
| IsDeleted | boolean | Xóa mềm |
| DeletedAt | timestamptz null | Thời điểm xóa mềm |
| DeletedByUserId | uuid null | Người xóa mềm |
| CreatedAt | timestamptz | Thời điểm tạo |
| CreatedByUserId | uuid null | Audit |
| UpdatedAt | timestamptz null | Cập nhật |
| UpdatedByUserId | uuid null | Audit |
| TextbookSeriesId | uuid FK null | Bộ sách dùng để gắn thẻ. Restrict tới `TextbookSeries` |
| QuestionPlanJson | text null | Kế hoạch câu của đề sinh bằng ma trận: sequence, nút kiến thức, mức độ |
| TaggingWarning | varchar(500) null | Cảnh báo khi gọi gắn thẻ thất bại; null khi ghi lại `result.json` thành công |

### Quan hệ

```text
TeacherProfiles (1) ---- (N) ExamImportJobs
TextbookSeries (1) ---- (N) ExamImportJobs
Subjects (1) ---- (N) ExamImportJobs
ClassSessions (1) ---- (N) ExamImportJobs
Assignments (1) ---- (0..1) ExamImportJobs
ExamImportJobs (1) ---- (N) ExamImportQuestionCorrections
ExamImportJobs (1) ---- (N) ExamImportQuestionAiEdits
```

FK `AssignmentId` → `Assignments` **Restrict**. FK `JobId` trên corrections / AI edits **Cascade**.

### Index

```sql
CREATE INDEX IX_ExamImportJobs_TeacherId
ON "ExamImportJobs"("TeacherId") WHERE "IsDeleted" = false;

CREATE INDEX IX_ExamImportJobs_Status
ON "ExamImportJobs"("Status") WHERE "IsDeleted" = false;

CREATE INDEX IX_ExamImportJobs_CreatedAt
ON "ExamImportJobs"("CreatedAt") WHERE "IsDeleted" = false;

CREATE INDEX IX_ExamImportJobs_TeacherId_CreatedAt
ON "ExamImportJobs"("TeacherId", "CreatedAt") WHERE "IsDeleted" = false;

CREATE UNIQUE INDEX UX_ExamImportJobs_AssignmentId
ON "ExamImportJobs"("AssignmentId")
WHERE "AssignmentId" IS NOT NULL AND "IsDeleted" = false;

CREATE INDEX IX_ExamImportJobs_TextbookSeriesId
ON "ExamImportJobs"("TextbookSeriesId");
```

### Transition

```text
Queued → Uploading | Processing | Failed
Uploading → Queued | Processing | Failed
Processing → ReviewRequired | Failed
ReviewRequired → Verified
Verified → Published
```

Publish idempotent: job đã `Published` + có `AssignmentId` thì trả exam sẵn có, không tạo bản sao.

---

## 9.10 ExamImportQuestionCorrections

### Mục đích

Lưu **chỉnh sửa của giáo viên** trên từng câu AI (không ghi đè `result.json` trên S3). Khi publish, Backend merge correction lên câu AI rồi copy sang `AssignmentQuestions` / `AssignmentQuestionOptions`.

### Fields

| Field | Type | Description |
|---|---|---|
| CorrectionId | uuid PK | Khóa chính |
| JobId | uuid FK | Job import |
| QuestionId | uuid | Id câu trong `result.json` (không phải `AssignmentQuestions.QuestionId`) |
| Content | text | Nội dung câu đã sửa |
| QuestionType | varchar(30) | Thường `MCQ`, `ESSAY` |
| Rubric | text null | JSON Rubric chấm tự luận được điều chỉnh trong quá trình review |
| Score | decimal(5,2) | Điểm câu |
| OrderIndex | int | Thứ tự |
| ChoicesJson | text | JSON options: OptionId, Content, IsCorrect, OrderIndex |
| Explanation | text null | Giải thích |
| IsDeleted | boolean | Xóa mềm |
| DeletedAt | timestamptz null | Thời điểm xóa mềm |
| DeletedByUserId | uuid null | Người xóa mềm |
| CreatedAt | timestamptz | Thời điểm tạo |
| CreatedByUserId | uuid null | Audit |
| UpdatedAt | timestamptz null | Cập nhật |
| UpdatedByUserId | uuid null | Audit |
| CurriculumNodeId | uuid FK null | Nút kiến thức giáo viên hoặc gợi ý AI đã lưu trên correction. Restrict tới `CurriculumNodes` |
| CognitiveLevel | varchar(20) null | `Recognize`, `Understand`, `Apply` |
| TagSource | varchar(20) null | `Matrix`, `AiSuggested`, `Teacher` |
| TagConfidence | numeric(4,3) null | Độ tin cậy khi nguồn là gợi ý AI |
| TagConfirmed | boolean | Mặc định false |

### Index

```sql
CREATE UNIQUE INDEX IX_ExamImportQuestionCorrections_JobId_QuestionId
ON "ExamImportQuestionCorrections"("JobId", "QuestionId");

CREATE INDEX IX_ExamImportQuestionCorrections_CurriculumNodeId
ON "ExamImportQuestionCorrections"("CurriculumNodeId");
```

Một câu trong một job chỉ có một correction (upsert).

---

## 9.11 AssignmentFolders — tổ chức Assignment Bank

Kho này tổ chức các `Assignments` đã tồn tại, khác với mẫu đề `QuestionBankItems` ở mục 10. Di chuyển trong kho không copy Assignment.

| Field | Type | Description |
|---|---|---|
| FolderId | uuid PK | Khóa chính |
| TeacherId | uuid FK | Chủ sở hữu, tham chiếu TeacherProfiles |
| ParentFolderId | uuid FK null | Thư mục cha; null là Root |
| Name | varchar(255) | Tên hiển thị |
| NormalizedName | varchar(255) | Tên chuẩn hóa để kiểm tra trùng |
| ConcurrencyToken | uuid | Optimistic concurrency |
| IsDeleted / DeletedAt / DeletedByUserId | boolean / timestamptz null / uuid null | Soft delete |
| CreatedAt / CreatedByUserId | timestamptz / uuid null | Audit tạo |
| UpdatedAt / UpdatedByUserId | timestamptz null / uuid null | Audit cập nhật |

FK TeacherId, ParentFolderId và Assignments.FolderId dùng `Restrict`. Check `CK_AssignmentFolders_NotOwnParent` ngăn tự làm cha; vòng lặp nhiều cấp được kiểm tra ở service.

- `UX_AssignmentFolders_RootName`: unique `(TeacherId, NormalizedName)` khi chưa xóa và ParentFolderId null.
- `UX_AssignmentFolders_ChildName`: unique `(TeacherId, ParentFolderId, NormalizedName)` khi chưa xóa và ParentFolderId khác null.
- `IX_AssignmentFolders_ParentFolderId`, `IX_Assignments_FolderId`: index FK.
- `IX_Assignments_BankListing`: `(CreatedByTeacherId, FolderId, CreatedAt, AssignmentId)`, filter `IsDeleted = false AND IsRemovedFromBank = false`.

Root chỉ chứa bài đủ điều kiện thuộc kho có FolderId null, không phải toàn bộ bài của giáo viên. Kho hiển thị Assignment Published/Closed theo ownership và trạng thái chưa xóa/chưa loại khỏi kho.

Xóa chỉ thư mục (`MOVE_TO_ROOT`) đưa Assignment và folder con trực tiếp lên **thư mục cha** của folder bị xóa, sau đó soft delete folder. Chỉ về Root nếu thư mục cha là null. Xóa tất cả khỏi kho (`REMOVE_FROM_BANK`) soft delete cây folder, đánh dấu Assignment bằng IsRemovedFromBank và metadata, đồng thời bỏ FolderId. Các cập nhật liên quan nằm trong transaction.

Không thay đổi AssignmentId, ClassId, SessionId, LessonId, câu hỏi, bài làm, điểm hoặc file vật lý. IsRemovedFromBank khác IsDeleted; không dùng soft delete toàn hệ thống để thay cho loại khỏi kho.

## 9.12 ExamViolations — lịch sử chống gian lận

| Field | Type | Description |
|---|---|---|
| Id | uuid PK | Khóa event |
| AttemptId | uuid FK | AssignmentAttempts |
| Type | varchar(30) | Loại event đã validate |
| IncidentId | uuid | Tín hiệu nhóm hành động, scoped theo attempt |
| OccurredAt | timestamptz | Thời gian server |
| ClientOccurredAt | timestamptz null | Tham khảo, không quyết định thời gian nghiệp vụ |
| Metadata | varchar(2048) null | Diagnostics; check octet_length tối đa 2048 byte |
| IdempotencyKey | uuid | Khóa retry request trong attempt |
| CountedViolationId | uuid FK null | Liên kết event đại diện được tính; event gốc có thể trỏ chính nó |
| RepresentativeType | varchar(30) null | Loại đại diện của incident |
| IsCounted | boolean | Event có tăng tổng vi phạm hay không |
| ResultViolationCount | integer | Count trả về khi xử lý request |
| ResultAction | varchar(30) | Action đã trả về |
| ResultSessionStatus | varchar(30) | SessionStatus đã trả về |
| ResultSubmitReason | varchar(30) null | Reason đã trả về |

FK AttemptId và CountedViolationId dùng Restrict. Unique `(AttemptId, IdempotencyKey)`; index `(AttemptId, OccurredAt)`, `(AttemptId, IncidentId, OccurredAt)` với filter IsCounted = true, và index CountedViolationId. Không cần thêm index riêng AttemptId vì đã là tiền tố các index ghép.

Entity này **không kế thừa soft delete/audit** ở mục 2.2; query filter dựa vào `!Attempt.IsDeleted`. Student không có API sửa/xóa lịch sử. Các field event và kết quả retry được giữ nguyên; loại đại diện của incident có thể được cập nhật trong cửa sổ nhóm.

- Cùng attempt/incident trong cửa sổ cố định 2 giây chỉ tăng một lần; duplicate không kéo dài cửa sổ. Incident khác vẫn tính riêng; reuse incident sau cửa sổ không miễn tính lỗi.
- Retry cùng key trả kết quả Result* đã lưu; cùng key khác payload trả 409.
- Chức năng hiện tại chỉ cảnh báo và báo cáo giáo viên, **không tự nộp khi đủ hai vi phạm**. Copy/paste bị chặn ở FE, không ghi vi phạm mới.
- AssignmentAttempt vẫn là phiên làm bài; không tạo ExamSession. SessionStatus là giá trị suy ra, không phải cột persisted của attempt (ResultSessionStatus là bản lưu response của event).

Schema được đưa vào qua migrations `20260911075552_AddAttemptAntiCheatLevel1`, `20260912171928_AddViolationIncidentReporting`, `20260912191222_AddAssignmentBankFolders`. Đây là mô tả source/migration, không xác nhận database triển khai đã apply migration.

---

## 9.13 ExamImportQuestionAiEdits

### Mục đích

Lưu **lịch sử yêu cầu chỉnh sửa câu hỏi bằng AI** trong wizard import (prompt + request/result JSON). Khác `ExamImportQuestionCorrections` (sửa tay của GV): bảng này theo dõi job AI async qua RabbitMQ (`question.edit.*`).

### Fields

| Field | Type | Description |
|---|---|---|
| EditId | uuid PK | Khóa chính |
| JobId | uuid FK | Job import |
| QuestionId | uuid | Id câu trong `result.json` |
| Prompt | text | Prompt GV gửi AI |
| RequestJson | text | Payload gửi worker |
| ResultJson | text null | Kết quả AI (khi completed) |
| Status | varchar(30) | `queued`, `processing`, `completed`, `failed` |
| ErrorMessage | varchar(1000) null | Lỗi khi failed |
| IsDeleted | boolean | Xóa mềm |
| DeletedAt | timestamptz null | Thời điểm xóa mềm |
| DeletedByUserId | uuid null | Người xóa mềm |
| CreatedAt | timestamptz | Thời điểm tạo |
| CreatedByUserId | uuid null | Audit |
| UpdatedAt | timestamptz null | Cập nhật |
| UpdatedByUserId | uuid null | Audit |

### Quan hệ

```text
ExamImportJobs (1) ---- (N) ExamImportQuestionAiEdits
```

### Index

```sql
CREATE INDEX IX_ExamImportQuestionAiEdits_JobId_CreatedAt
ON "ExamImportQuestionAiEdits"("JobId", "CreatedAt");
```

---

# 10. Teacher Question Bank (Ngân hàng đề giáo viên)

> Mỗi giáo viên có ngân hàng đề riêng. Khi tạo bài cho một buổi/lớp, có thể **tick lưu vào ngân hàng** hoặc **chọn từ ngân hàng** để không phải tạo lại cho lớp khác.

## 10.1 QuestionBankItems

### Mục đích

Mẫu đề / bài trong kho của giáo viên (không gắn Class bắt buộc).

### Chức năng

- Lưu theo `TeacherId` (+ optional `SubjectId` để lọc).
- `IsExamTemplate`: mẫu mang tính kiểm tra hay bài tập.
- Tạo `Assignment` từ bank = **copy** nội dung (câu hỏi, file) sang lớp mới; `Assignments.SourceBankItemId` trỏ về gốc.
- Khi tạo/sửa Assignment, nếu chọn “thêm vào ngân hàng” → tạo/cập nhật `QuestionBankItems` (+ questions/attachments).

### Fields

| Field | Type | Description |
|---|---|---|
| BankItemId | uuid PK | Khóa chính |
| TeacherId | uuid FK | Chủ ngân hàng (`TeacherProfiles`) |
| SubjectId | uuid FK null | Môn (lọc / gợi ý) |
| Title | varchar(255) | Tiêu đề mẫu |
| Description | text null | Mô tả |
| IsExamTemplate | boolean | Mẫu kiểm tra hay bài tập |
| AssignmentType | varchar(50) null | Homework, Quiz, Midterm… |
| Rubric | text null | Rubric mẫu |
| DurationMinutes | int null | Thời gian gợi ý |
| TotalScore | decimal(5,2) null | Tổng điểm gợi ý |
| AI_Generated | boolean | Có nguồn AI |
| IsDeleted | boolean | Xóa mềm |
| DeletedAt | timestamptz null | Thời điểm xóa |
| DeletedByUserId | uuid null | Người xóa |
| CreatedAt | timestamptz | Ngày tạo |
| CreatedByUserId | uuid null | Audit |
| UpdatedAt | timestamptz null | Ngày cập nhật |
| UpdatedByUserId | uuid null | Audit |

### Quan hệ

```text
TeacherProfiles (1) ---- (N) QuestionBankItems
Subjects (1) ---- (N) QuestionBankItems

QuestionBankItems (1) ---- (N) QuestionBankAttachments
QuestionBankItems (1) ---- (N) QuestionBankQuestions
QuestionBankItems (1) ---- (N) Assignments   -- qua SourceBankItemId
```

### Index

```sql
CREATE INDEX IX_QuestionBankItems_TeacherId
ON "QuestionBankItems"("TeacherId")
WHERE "IsDeleted" = false;

CREATE INDEX IX_QuestionBankItems_TeacherId_SubjectId
ON "QuestionBankItems"("TeacherId", "SubjectId")
WHERE "IsDeleted" = false;
```

---

## 10.2 QuestionBankAttachments

| Field | Type | Description |
|---|---|---|
| BankAttachmentId | uuid PK | Khóa chính |
| BankItemId | uuid FK | Item ngân hàng |
| FileUrl | varchar(500) | URL file |
| FileName | varchar(255) | Tên file |
| FileType | varchar(50) | Loại |
| IsDeleted | boolean | Xóa mềm |
| DeletedAt | timestamptz null | Thời điểm xóa |
| DeletedByUserId | uuid null | Người xóa |
| CreatedAt | timestamptz | Ngày tạo |
| UpdatedAt | timestamptz null | Ngày cập nhật |

```sql
CREATE INDEX IX_QuestionBankAttachments_BankItemId
ON "QuestionBankAttachments"("BankItemId")
WHERE "IsDeleted" = false;
```

---

## 10.3 QuestionBankQuestions

| Field | Type | Description |
|---|---|---|
| BankQuestionId | uuid PK | Khóa chính |
| BankItemId | uuid FK | Item ngân hàng |
| QuestionType | varchar(30) | MCQ, Essay… |
| Content | text | Nội dung |
| Score | decimal(5,2) | Điểm |
| OrderIndex | int | Thứ tự |
| IsDeleted | boolean | Xóa mềm |
| DeletedAt | timestamptz null | Thời điểm xóa |
| DeletedByUserId | uuid null | Người xóa |
| CreatedAt | timestamptz | Ngày tạo |
| UpdatedAt | timestamptz null | Ngày cập nhật |

```sql
CREATE INDEX IX_QuestionBankQuestions_BankItemId_OrderIndex
ON "QuestionBankQuestions"("BankItemId", "OrderIndex")
WHERE "IsDeleted" = false;
```

---

## 10.4 QuestionBankQuestionOptions

| Field | Type | Description |
|---|---|---|
| BankOptionId | uuid PK | Khóa chính |
| BankQuestionId | uuid FK | Câu trong bank |
| Content | text | Nội dung lựa chọn |
| IsCorrect | boolean | Đáp án đúng |
| OrderIndex | int null | Thứ tự |
| IsDeleted | boolean | Xóa mềm |
| DeletedAt | timestamptz null | Thời điểm xóa |
| DeletedByUserId | uuid null | Người xóa |
| CreatedAt | timestamptz | Ngày tạo |
| UpdatedAt | timestamptz null | Ngày cập nhật |

```sql
CREATE INDEX IX_QuestionBankQuestionOptions_BankQuestionId
ON "QuestionBankQuestionOptions"("BankQuestionId")
WHERE "IsDeleted" = false;
```

### Luồng nghiệp vụ gợi ý

```text
1) GV tạo Assignment cho lớp/buổi
   → optional: SaveToBank = true → copy sang QuestionBankItems (+ questions/files)

2) GV mở ngân hàng → chọn item
   → tạo Assignment mới cho lớp khác (copy), gán SourceBankItemId

3) Sửa item trong bank không tự sửa Assignment đã giao (tránh ảnh hưởng lớp cũ)
```

---

# 11. Adaptive Learning Analytics

## 11.1 Topics

### Mục đích

Chủ đề kiến thức trong môn — phục vụ phân tích điểm yếu/mạnh học sinh.

### Fields

| Field | Type | Description |
|---|---|---|
| TopicId | uuid PK | Khóa chính |
| SubjectId | uuid FK | Môn học |
| TopicName | varchar(255) | Tên chủ đề |
| Description | text null | Mô tả |
| IsDeleted | boolean | Xóa mềm |
| DeletedAt | timestamptz null | Thời điểm xóa mềm |
| DeletedByUserId | uuid null | Người xóa mềm |
| CreatedAt | timestamptz | Thời điểm tạo |
| UpdatedAt | timestamptz null | Cập nhật gần nhất |

### Quan hệ

```text
Subjects (1) ---- (N) Topics
Topics (1) ---- (N) QuestionTopics
Topics (1) ---- (N) StudentTopicPerformances
```

### Index

```sql
CREATE UNIQUE INDEX UX_Topics_SubjectId_TopicName
ON "Topics"("SubjectId", "TopicName") WHERE "IsDeleted" = false;
```

---

## 11.2 QuestionTopics

### Mục đích

Gắn câu hỏi bài (`AssignmentQuestions`) với chủ đề — nguồn dữ liệu analytics.

### Fields

| Field | Type | Description |
|---|---|---|
| QuestionTopicId | uuid PK | Khóa chính |
| QuestionId | uuid FK | Câu hỏi (`AssignmentQuestions`) |
| TopicId | uuid FK | Chủ đề |
| IsDeleted | boolean | Xóa mềm |
| DeletedAt | timestamptz null | Thời điểm xóa mềm |
| DeletedByUserId | uuid null | Người xóa mềm |
| CreatedAt | timestamptz | Thời điểm tạo |
| UpdatedAt | timestamptz null | Cập nhật gần nhất |

### Quan hệ

```text
AssignmentQuestions (1) ---- (N) QuestionTopics
Topics (1) ---- (N) QuestionTopics
```

### Index

```sql
CREATE UNIQUE INDEX UX_QuestionTopics_QuestionId_TopicId
ON "QuestionTopics"("QuestionId", "TopicId") WHERE "IsDeleted" = false;
CREATE INDEX IX_QuestionTopics_TopicId ON "QuestionTopics"("TopicId") WHERE "IsDeleted" = false;
```

---

## 11.3 StudentTopicPerformances

### Mục đích

Tổng hợp năng lực học sinh theo chủ đề — cập nhật từ điểm bài/attempt.

### Fields

| Field | Type | Description |
|---|---|---|
| PerformanceId | uuid PK | Khóa chính |
| StudentId | uuid FK | Học sinh |
| TopicId | uuid FK | Chủ đề |
| AvgScore | decimal(5,2) | Điểm trung bình |
| WeaknessLevel | int | Mức yếu (0–100 hoặc thang nội bộ) |
| MasteryLevel | int | Mức thành thạo |
| UpdatedAt | timestamptz | Lần cập nhật gần nhất |
| IsDeleted | boolean | Xóa mềm |
| DeletedAt | timestamptz null | Thời điểm xóa mềm |
| DeletedByUserId | uuid null | Người xóa mềm |
| CreatedAt | timestamptz | Thời điểm tạo |

### Quan hệ

```text
StudentProfiles (1) ---- (N) StudentTopicPerformances
Topics (1) ---- (N) StudentTopicPerformances
```

### Index

```sql
CREATE UNIQUE INDEX UX_StudentTopicPerformance_StudentId_TopicId
ON "StudentTopicPerformances"("StudentId", "TopicId") WHERE "IsDeleted" = false;
```

---

# 12. Student Risk Warning

## 12.1 StudentRiskAlerts

### Mục đích

Cảnh báo rủi ro học sinh (vắng nhiều, điểm thấp, nộp muộn…) theo lớp.

### Fields

| Field | Type | Description |
|---|---|---|
| AlertId | uuid PK | Khóa chính |
| StudentId | uuid FK | Học sinh |
| ClassId | uuid FK | Lớp |
| AlertType | varchar(50) | Absence, LowScore, LateSubmission, Inactivity… |
| Reason | text | Mô tả / dữ liệu trigger |
| RiskLevel | varchar(20) | Low, Medium, High |
| IsResolved | boolean | Đã xử lý |
| ResolvedAt | timestamptz null | Thời điểm xử lý |
| ResolvedByUserId | uuid null | Người xử lý |
| IsDeleted | boolean | Xóa mềm |
| DeletedAt | timestamptz null | Thời điểm xóa mềm |
| DeletedByUserId | uuid null | Người xóa mềm |
| CreatedAt | timestamptz | Thời điểm tạo |
| UpdatedAt | timestamptz null | Cập nhật gần nhất |

### Quan hệ

```text
StudentProfiles (1) ---- (N) StudentRiskAlerts
Classes (1) ---- (N) StudentRiskAlerts
```

### Index

```sql
CREATE INDEX IX_StudentRiskAlerts_ClassId_IsResolved
ON "StudentRiskAlerts"("ClassId", "IsResolved") WHERE "IsDeleted" = false;
CREATE INDEX IX_StudentRiskAlerts_StudentId ON "StudentRiskAlerts"("StudentId") WHERE "IsDeleted" = false;
```

---

# 13. Communication & Notification

## 13.1 Comments

### Mục đích

Bình luận/thảo luận trên buổi học hoặc bài tập — hỗ trợ reply lồng nhau.

**Bình luận buổi học** (`/api/schedules/sessions/{sessionId}/comments`): gắn qua `LessonId`. `Lesson` của buổi được tạo khi có bình luận đầu tiên hoặc khi giáo viên sửa thông tin buổi.
- Chỉ trả lời **một cấp**: trả lời một bình luận trả lời sẽ gắn vào bình luận gốc (`ParentCommentId` luôn trỏ tới comment gốc).
- Xóa bình luận gốc thì xóa mềm luôn các trả lời của nó.
- `UpdatedAt` khác null nghĩa là bình luận đã được sửa.

### Fields

| Field | Type | Description |
|---|---|---|
| CommentId | uuid PK | Khóa chính |
| UserId | uuid FK | Người comment |
| LessonId | uuid FK null | Buổi học (nullable) |
| AssignmentId | uuid FK null | Bài tập (nullable) |
| ParentCommentId | uuid FK null | Comment cha (reply) |
| Content | text | Nội dung |
| IsDeleted | boolean | Xóa mềm |
| DeletedAt | timestamptz null | Thời điểm xóa mềm |
| DeletedByUserId | uuid null | Người xóa mềm |
| CreatedAt | timestamptz | Thời điểm tạo |
| UpdatedAt | timestamptz null | Cập nhật gần nhất |

### Quan hệ

```text
Users (1) ---- (N) Comments
Lessons (1) ---- (N) Comments
Assignments (1) ---- (N) Comments
Comments (1) ---- (N) Comments   -- ParentCommentId
```

### Index

```sql
CREATE INDEX IX_Comments_LessonId ON "Comments"("LessonId")
WHERE "LessonId" IS NOT NULL AND "IsDeleted" = false;
CREATE INDEX IX_Comments_AssignmentId ON "Comments"("AssignmentId")
WHERE "AssignmentId" IS NOT NULL AND "IsDeleted" = false;
CREATE INDEX IX_Comments_ParentCommentId ON "Comments"("ParentCommentId")
WHERE "ParentCommentId" IS NOT NULL AND "IsDeleted" = false;
```

---

## 13.2 Notifications

### Mục đích

Thông báo in-app cho Teacher/Student. Bảng `Notifications` được module Notifications dùng lại (không tạo inbox thứ hai). Dòng mới có `EventId`; unique `(EventId, UserId)` không lọc xóa mềm (chỉ bỏ EventId null của legacy).

### Fields

| Field | Type | Description |
|---|---|---|
| NotificationId | uuid PK | Khóa chính |
| UserId | uuid FK | Người nhận |
| EventId | uuid null | Sự kiện outbox; bắt buộc với dòng mới |
| Title | varchar(255) | Tiêu đề |
| Summary | varchar(500) | Tóm tắt |
| Content | text | Nội dung ngắn |
| Category | varchar(30) | membership, schedule, assignment, submission, result |
| Type | varchar(50) | Giữ tương thích dữ liệu cũ |
| RelatedName | varchar(255) null | Tên lớp/bài liên quan |
| RelatedEntityType | varchar(50) null | Loại thực thể liên quan |
| RelatedEntityId | uuid null | Id thực thể liên quan |
| ClassId | uuid null | Lớp để kiểm tra quyền xem lại |
| IsRead | boolean | Đã đọc |
| ReadAt | timestamptz null | Thời điểm đọc lần đầu |
| IsDeleted | boolean | Xóa mềm |
| DeletedAt | timestamptz null | Thời điểm xóa mềm |
| DeletedByUserId | uuid null | Người xóa mềm |
| CreatedAt | timestamptz | Thời điểm tạo |
| UpdatedAt | timestamptz null | Cập nhật gần nhất |

### Quan hệ

```text
Users (1) ---- (N) Notifications
```

### Index

```sql
CREATE UNIQUE INDEX UX_Notifications_EventId_UserId
ON "Notifications"("EventId", "UserId") WHERE "EventId" IS NOT NULL;
CREATE INDEX IX_Notifications_UserId_CreatedAt_NotificationId
ON "Notifications"("UserId", "CreatedAt" DESC, "NotificationId" DESC) WHERE "IsDeleted" = false;
CREATE INDEX IX_Notifications_UserId_Unread
ON "Notifications"("UserId") WHERE "IsRead" = false AND "IsDeleted" = false;
CREATE INDEX IX_Notifications_UserId_IsRead
ON "Notifications"("UserId", "IsRead") WHERE "IsDeleted" = false;
```

---

## 13.2b NotificationOutbox

Bảng công việc fan-out inbox, tách khỏi `OutboxMessages` (RabbitMQ import).

| Field | Type | Description |
|---|---|---|
| NotificationOutboxId | uuid PK | Khóa chính |
| EventId | uuid unique | Id sự kiện |
| EventType | varchar(80) | membership.requested, schedule.created, … |
| SchemaVersion | int | Hiện = 1 |
| OperationKey | varchar(200) unique | Chống trùng HTTP retry |
| EntityVersion | varchar(100) null | Version nghiệp vụ nếu có |
| RelatedEntityId | uuid null | Thực thể nguồn |
| ClassId | uuid null | Lớp liên quan |
| RecipientUserIdsJson | text | Snapshot user id |
| PayloadJson | text | Title/summary/content ngắn |
| OccurredAt | timestamptz | UTC |
| Status | varchar(30) | Pending, Processing, Completed, Failed |
| AttemptCount | int | Số lần thử |
| NextAttemptAt | timestamptz null | Lần thử kế |
| ClaimId | uuid null | Worker đang giữ |
| LeaseExpiresAt | timestamptz null | Hết hạn lease |
| ErrorCode | varchar(80) null | Mã lỗi an toàn |
| CreatedAt | timestamptz | Tạo |
| UpdatedAt | timestamptz null | Cập nhật |

```sql
CREATE UNIQUE INDEX UX_NotificationOutbox_EventId ON "NotificationOutbox"("EventId");
CREATE UNIQUE INDEX UX_NotificationOutbox_OperationKey ON "NotificationOutbox"("OperationKey");
CREATE INDEX IX_NotificationOutbox_Claim ON "NotificationOutbox"("Status", "NextAttemptAt", "OccurredAt");
```

---

## 13.3 NotificationTemplates

### Mục đích

Mẫu thông báo/email — tái sử dụng nội dung theo tên.

### Fields

| Field | Type | Description |
|---|---|---|
| TemplateId | uuid PK | Khóa chính |
| Name | varchar(100) | Tên mẫu (unique) |
| Subject | varchar(255) | Tiêu đề mẫu |
| Content | text | Nội dung mẫu (có placeholder) |
| IsDeleted | boolean | Xóa mềm |
| DeletedAt | timestamptz null | Thời điểm xóa mềm |
| DeletedByUserId | uuid null | Người xóa mềm |
| CreatedAt | timestamptz | Thời điểm tạo |
| UpdatedAt | timestamptz null | Cập nhật gần nhất |

### Quan hệ

```text
(Độc lập — service render từ template khi gửi Notifications/email)
```

### Index

```sql
CREATE UNIQUE INDEX UX_NotificationTemplates_Name
ON "NotificationTemplates"("Name") WHERE "IsDeleted" = false;
```

---

## 13.4 Chat (lớp + 1-1, tin chữ và đính kèm)

Phòng chat theo lớp (`Kind=Class`, unique `ClassId`) và 1-1 giáo viên–học sinh (`Kind=Direct`, unique `ClassId + TeacherUserId + StudentUserId`). Sequence tăng trong transaction có khóa conversation. Membership dùng khoảng nửa mở `[StartSequence, EndSequence)`; `HistoryRevokedAt` thu hồi quyền đọc (đuổi khỏi lớp). Tin chữ và đính kèm private S3 (`ChatAttachments`); chưa có reaction/mention/pin. `ChatOutbox` tách khỏi `NotificationOutbox` và `OutboxMessages`.

### ChatConversations

| Field | Type | Description |
|---|---|---|
| ConversationId | uuid PK | Khóa chính |
| ClassId | uuid FK | Lớp chứa phòng |
| Kind | varchar(20) | `Class` hoặc `Direct` |
| TeacherUserId | uuid FK null | Bắt buộc khi Direct (`Users.UserId`) |
| StudentUserId | uuid FK null | Bắt buộc khi Direct (`Users.UserId`) |
| Status | varchar(30) | `Open` / `Closed` |
| LastSequence | bigint | Sequence tin mới nhất |
| audit / soft-delete | | Theo base hiện có |

```sql
CREATE UNIQUE INDEX UX_ChatConversations_Class_ClassId
ON "ChatConversations"("ClassId") WHERE "Kind" = 'Class' AND "IsDeleted" = false;
CREATE UNIQUE INDEX UX_ChatConversations_Direct_Pair
ON "ChatConversations"("ClassId", "TeacherUserId", "StudentUserId")
WHERE "Kind" = 'Direct' AND "IsDeleted" = false;
CREATE INDEX IX_ChatConversations_ClassId_Kind
ON "ChatConversations"("ClassId", "Kind") WHERE "IsDeleted" = false;
```

### ChatMembershipPeriods

| Field | Type | Description |
|---|---|---|
| MembershipPeriodId | uuid PK | Khóa chính |
| ConversationId | uuid FK | Phòng |
| UserId | uuid FK | Thành viên (`Users.UserId`) |
| ClassStudentId | uuid FK null | Enrollment HS; GV không cần |
| StartSequence | bigint | Inclusive |
| EndSequence | bigint null | Exclusive; null = khoảng mở |
| JoinedAt | timestamptz | Vào khoảng |
| ExitedAt | timestamptz null | Đóng khoảng |
| ExitReason | varchar(30) null | `Left` / `Removed` / `Transferred` |
| HistoryRevokedAt | timestamptz null | Thu hồi đọc (đuổi) |

```sql
CREATE UNIQUE INDEX UX_ChatMembershipPeriods_Open
ON "ChatMembershipPeriods"("ConversationId", "UserId")
WHERE "EndSequence" IS NULL AND "IsDeleted" = false;
CREATE INDEX IX_ChatMembershipPeriods_ConversationId_UserId_StartSequence
ON "ChatMembershipPeriods"("ConversationId", "UserId", "StartSequence") WHERE "IsDeleted" = false;
```

### ChatMessages

| Field | Type | Description |
|---|---|---|
| MessageId | uuid PK | Khóa chính |
| ConversationId | uuid FK | Phòng |
| Sequence | bigint | Tăng theo phòng |
| SenderUserId | uuid FK | Người gửi |
| ClientMessageId | uuid | Idempotency key phía client |
| Text | varchar(4000) null | Tin chữ 1–4000 |
| Kind | varchar(20) | `User` / `System` |
| SentAt | timestamptz | Giờ server |

```sql
CREATE UNIQUE INDEX UX_ChatMessages_ConversationId_Sequence
ON "ChatMessages"("ConversationId", "Sequence") WHERE "IsDeleted" = false;
CREATE UNIQUE INDEX UX_ChatMessages_ConversationId_SenderUserId_ClientMessageId
ON "ChatMessages"("ConversationId", "SenderUserId", "ClientMessageId") WHERE "IsDeleted" = false;
```

### ChatMessagePins

Ghim chung của phòng, tối đa 3 tin còn hiệu lực. Slot 1–3 là hạn mức, không phải thứ tự UI. Bỏ ghim dùng soft-delete.

| Field | Type | Description |
|---|---|---|
| MessagePinId | uuid PK | Khóa chính |
| ConversationId | uuid FK | Phòng; Restrict |
| MessageId | uuid FK | Tin được ghim; Restrict; cùng phòng |
| Slot | int | 1–3 |
| PinnedByUserId | uuid FK | Người ghim |
| PinnedAt | timestamptz | Thời điểm ghim |
| UnpinnedAt | timestamptz null | Thời điểm bỏ ghim |
| UnpinnedByUserId | uuid FK null | Người bỏ ghim |
| audit / soft-delete | | Theo base hiện có |

```sql
CREATE UNIQUE INDEX UX_ChatMessagePins_ConversationId_Slot
ON "ChatMessagePins"("ConversationId", "Slot") WHERE "IsDeleted" = false;
CREATE UNIQUE INDEX UX_ChatMessagePins_ConversationId_MessageId
ON "ChatMessagePins"("ConversationId", "MessageId") WHERE "IsDeleted" = false;
CREATE INDEX IX_ChatMessagePins_ConversationId_PinnedAt
ON "ChatMessagePins"("ConversationId", "PinnedAt") WHERE "IsDeleted" = false;
```

### ChatAttachments

File đính kèm private (ảnh JPEG/PNG/WebP, PDF/Office/TXT, ZIP/RAR). Object nằm S3/MinIO; bảng chỉ lưu metadata và tham chiếu bucket/key. `MessageId` null khi đã upload chưa gửi. Status: `Pending` / `Scanning` / `Ready` / `Attached` / `Rejected` / `Expired`. Worker xóa object Pending/Ready hết hạn 24h chưa `Attached`. Không giải nén ZIP/RAR trên server.

| Field | Type | Description |
|---|---|---|
| AttachmentId | uuid PK | Khóa chính |
| ConversationId | uuid FK | Phòng; Restrict |
| UploadedByUserId | uuid FK | Người upload (`Users.UserId`); Restrict |
| MessageId | uuid FK null | Tin đã gắn; Restrict; null khi chưa gửi |
| BucketName | varchar(120) | Bucket S3/MinIO |
| StorageRegion | varchar(40) | Region đã lưu |
| ObjectKey | varchar(400) | `chat/{conversationId}/{attachmentId}/original.ext` |
| Sha256 | varchar(64) | Hex SHA-256 nội dung |
| S3VersionId | varchar(200) null | Version S3 nếu bật versioning |
| OriginalFileName | varchar(255) | Tên file gốc |
| MediaKind | varchar(20) | `Image` / `Document` / `Archive` |
| ContentType | varchar(120) | MIME đã xác thực |
| SizeBytes | bigint | Kích thước |
| Width | int null | Ảnh |
| Height | int null | Ảnh |
| Status | varchar(20) | Pending/Scanning/Ready/Attached/Rejected/Expired |
| ExpiresAt | timestamptz null | Hết hạn upload tạm (null khi Attached) |
| audit / soft-delete | | Theo base hiện có |

```sql
CREATE UNIQUE INDEX UX_ChatAttachments_MessageId_AttachmentId
ON "ChatAttachments"("MessageId", "AttachmentId")
WHERE "MessageId" IS NOT NULL AND "IsDeleted" = false;
CREATE INDEX IX_ChatAttachments_Status_ExpiresAt
ON "ChatAttachments"("Status", "ExpiresAt");
CREATE INDEX IX_ChatAttachments_Conversation_Uploader_Status
ON "ChatAttachments"("ConversationId", "UploadedByUserId", "Status");
```

### ChatReadStates

| Field | Type | Description |
|---|---|---|
| ReadStateId | uuid PK | Khóa chính |
| ConversationId | uuid FK | Phòng |
| UserId | uuid FK | Người đọc |
| LastReadSequence | bigint | Cursor chỉ tăng |

```sql
CREATE UNIQUE INDEX UX_ChatReadStates_ConversationId_UserId
ON "ChatReadStates"("ConversationId", "UserId") WHERE "IsDeleted" = false;
```

### ChatOutbox

Worker lease/retry giống `NotificationOutbox`. Payload tối thiểu (không body tin). FK Restrict tới `ChatConversations`.

| Field | Type | Description |
|---|---|---|
| ChatOutboxId | uuid PK | Khóa chính |
| EventId | uuid unique | Id sự kiện SignalR |
| ConversationId | uuid FK | Phòng |
| EventType | varchar(80) | MessageCreated, ReadStateUpdated, AccessChanged |
| SchemaVersion | int | Hiện = 1 |
| OperationKey | varchar(200) unique | Chống trùng |
| RecipientUserIdsJson | text | User id người nhận |
| PayloadJson | text | `{}` ở MVP |
| OccurredAt | timestamptz | UTC |
| Status | varchar(30) | Pending, Processing, Completed, Failed |
| AttemptCount | int | Số lần thử |
| NextAttemptAt | timestamptz null | Lần thử kế |
| ClaimId | uuid null | Worker đang giữ |
| LeaseExpiresAt | timestamptz null | Hết hạn lease |
| ErrorCode | varchar(80) null | Mã lỗi an toàn |

```sql
CREATE UNIQUE INDEX UX_ChatOutbox_EventId ON "ChatOutbox"("EventId");
CREATE UNIQUE INDEX UX_ChatOutbox_OperationKey ON "ChatOutbox"("OperationKey");
CREATE INDEX IX_ChatOutbox_Claim ON "ChatOutbox"("Status", "NextAttemptAt", "OccurredAt");
```

Quan hệ:

```text
Classes (1) ---- (N) ChatConversations
Users (1) ---- (N) ChatConversations (TeacherUserId / StudentUserId, Direct)
ChatConversations (1) ---- (N) ChatMembershipPeriods / ChatMessages / ChatAttachments / ChatReadStates / ChatOutbox / ChatMessagePins
ChatMessages (1) ---- (N) ChatAttachments / ChatMessagePins
```

---

# 14. AI Management

## 14.1 AIRequests

### Mục đích

Log mọi lần gọi AI — prompt, response, token, chi phí (audit & billing).

### Fields

| Field | Type | Description |
|---|---|---|
| RequestId | uuid PK | Khóa chính |
| UserId | uuid FK | User gọi AI |
| FeatureType | varchar(50) | GenerateAssignment, SummarizeMaterial, ReviewSubmission… |
| Prompt | text | Prompt gửi |
| Response | text null | Phản hồi AI |
| TokenUsed | int | Số token tiêu thụ |
| Cost | decimal(10,4) null | Chi phí ước tính |
| CreatedAt | timestamptz | Thời điểm gọi |
| IsDeleted | boolean | Xóa mềm (optional) |
| DeletedAt | timestamptz null | Thời điểm xóa mềm |
| DeletedByUserId | uuid null | Người xóa mềm |

### Quan hệ

```text
Users (1) ---- (N) AIRequests
```

### Index

```sql
CREATE INDEX IX_AIRequests_UserId_CreatedAt ON "AIRequests"("UserId", "CreatedAt");
```

---

## 14.2 AIUsageLimits

### Mục đích

Quota token AI theo user/tháng — kiểm soát sử dụng.

### Fields

| Field | Type | Description |
|---|---|---|
| LimitId | uuid PK | Khóa chính |
| UserId | uuid FK | User |
| MonthlyTokenLimit | int | Hạn mức token/tháng |
| UsedTokens | int | Đã dùng trong tháng |
| Month | int | Tháng (1–12) |
| Year | int | Năm |
| IsDeleted | boolean | Xóa mềm |
| DeletedAt | timestamptz null | Thời điểm xóa mềm |
| DeletedByUserId | uuid null | Người xóa mềm |
| CreatedAt | timestamptz | Thời điểm tạo |
| UpdatedAt | timestamptz null | Cập nhật gần nhất |

### Quan hệ

```text
Users (1) ---- (N) AIUsageLimits
```

### Index

```sql
CREATE UNIQUE INDEX UX_AIUsageLimits_UserId_Month_Year
ON "AIUsageLimits"("UserId", "Month", "Year") WHERE "IsDeleted" = false;
```

---

## 14.3 KnowledgeChunks

### Mục đích

Lưu trữ các đoạn tri thức chuẩn hóa (Sách giáo khoa, lời giải mẫu, phương pháp giải, rubric chấm thi) phục vụ RAG và AI Essay Grading.

### Fields

| Field | Type | Description |
|---|---|---|
| Id | uuid PK | Khóa chính (gen_random_uuid()) |
| Content | text | Nội dung chunk tri thức |
| ContentHash | varchar(64) | SHA-256 hash của content |
| RawTextHash | varchar(64) | SHA-256 hash của raw text gốc |
| Metadata | jsonb | Metadata mở rộng (chuẩn hóa LaTeX, problem/solution hash) |
| DocType | varchar(50) null | Loại tài liệu (Textbook, Solution, Rubric, ...) |
| Subject | varchar(50) null | Môn học (Toán, Lý, Hóa, ...) |
| Grade | int null | Khối lớp (6–12) |
| IsVerified | boolean | Tri thức đã được kiểm duyệt |
| GovernanceStatus | varchar(50) | Trạng thái kiểm duyệt (approved, pending, ...) |
| CreatedAt | timestamptz | Thời điểm tạo |
| UpdatedAt | timestamptz | Thời điểm cập nhật |

### Quan hệ

```text
KnowledgeChunks (1) ---- (N) KnowledgeChunkEmbeddings
```

### Index

```sql
CREATE INDEX idx_knowledge_chunks_doc_type ON "knowledge_chunks"("DocType");
CREATE INDEX idx_knowledge_chunks_subject_grade ON "knowledge_chunks"("Subject", "Grade");
CREATE INDEX idx_knowledge_chunks_content_hash ON "knowledge_chunks"("ContentHash");
CREATE INDEX idx_knowledge_chunks_raw_text_hash ON "knowledge_chunks"("RawTextHash");
CREATE INDEX idx_knowledge_chunks_metadata_gin ON "knowledge_chunks" USING gin ("Metadata");
```

---

## 14.4 KnowledgeChunkEmbeddings

### Mục đích

Hỗ trợ cơ chế **Dual-Indexing & Zero-Downtime Embedding Migration**. Cho phép 1 chunk có thể liên kết nhiều vector theo từng phiên bản embedding model (`embed-v1`, `embed-v2`, ...) và số chiều vector tương ứng.

### Fields

| Field | Type | Description |
|---|---|---|
| Id | uuid PK | Khóa chính (gen_random_uuid()) |
| KnowledgeChunkId | uuid FK | Liên kết tới `knowledge_chunks` |
| EmbeddingVersion | varchar(50) | Phiên bản vector (embed-v1, embed-v2, ...) |
| ModelName | varchar(100) | Tên mô hình (voyage-4, text-embedding-3-large, ...) |
| Dimensions | int | Số chiều vector (1024, 1536, 3072, ...) |
| Embedding | vector null | Vector embedding lưu trữ trong PostgreSQL pgvector |
| CreatedAt | timestamptz | Thời điểm tạo |
| UpdatedAt | timestamptz | Thời điểm cập nhật |

### Quan hệ

```text
KnowledgeChunks (1) ---- (N) KnowledgeChunkEmbeddings (Cascade Delete)
```

### Index

```sql
CREATE UNIQUE INDEX ux_knowledge_chunk_embeddings_chunk_version 
ON "knowledge_chunk_embeddings" ("KnowledgeChunkId", "EmbeddingVersion");

CREATE INDEX idx_knowledge_chunk_embeddings_version_model 
ON "knowledge_chunk_embeddings" ("EmbeddingVersion", "ModelName");

CREATE INDEX idx_knowledge_chunk_embeddings_hnsw 
ON "knowledge_chunk_embeddings" USING hnsw ("Embedding" vector_cosine_ops)
WITH (m = 16, ef_construction = 64);
```

---

# 15. Audit Log

## 15.1 ActivityLogs

### Mục đích

Nhật ký hành động hệ thống — không xóa mềm, chỉ ghi append.

### Fields

| Field | Type | Description |
|---|---|---|
| LogId | uuid PK | Khóa chính |
| UserId | uuid FK null | User thực hiện (null = system) |
| Action | varchar(100) | Create, Update, Delete, Login… |
| EntityName | varchar(100) | Tên bảng/entity |
| EntityId | uuid null | Id bản ghi |
| Description | text null | Chi tiết bổ sung |
| CreatedAt | timestamptz | Thời điểm ghi log |

### Quan hệ

```text
Users (1) ---- (N) ActivityLogs   -- UserId nullable
```

### Index

```sql
CREATE INDEX IX_ActivityLogs_UserId_CreatedAt ON "ActivityLogs"("UserId", "CreatedAt");
CREATE INDEX IX_ActivityLogs_EntityName_EntityId ON "ActivityLogs"("EntityName", "EntityId");
```

---

# 15.2 OutboxMessages

### Mục đích

Transactional outbox: cùng transaction với `ExamImportJobs` insert message `ExamImportRequested`. Worker publish RabbitMQ rồi đánh dấu Published. Retry / claim lease tránh mất message hoặc double-publish vô hạn.

**Không** chứa file; payload là JSON metadata (jobId, bucket/key).

### Fields

| Field | Type | Description |
|---|---|---|
| Id | uuid PK | Khóa chính |
| EventType | varchar(150) | Ví dụ `ExamImportRequested` |
| AggregateId | varchar(100) | Thường `JobId` |
| Payload | text | JSON command gửi AI |
| Status | varchar(30) | Enum `OutboxMessageStatus`: Pending, Publishing, Failed, Published |
| RetryCount | int | Số lần retry |
| LastError | varchar(2000) null | Lỗi publish (đã sanitize) |
| CreatedAt | timestamptz | Tạo |
| PublishedAt | timestamptz null | Publish thành công |
| NextRetryAt | timestamptz null | Lần retry kế |
| ClaimId | uuid null | Worker đang claim |
| ClaimExpiresAt | timestamptz null | Hết hạn lease |
| ConcurrencyToken | uuid | Optimistic concurrency |

Bảng này **không** soft-delete (không có `IsDeleted`).

### Index

```sql
CREATE INDEX IX_OutboxMessages_Status_NextRetryAt
ON "OutboxMessages"("Status", "NextRetryAt");

CREATE INDEX IX_OutboxMessages_CreatedAt ON "OutboxMessages"("CreatedAt");

CREATE INDEX IX_OutboxMessages_Status_ClaimExpiresAt
ON "OutboxMessages"("Status", "ClaimExpiresAt");
```

---

# 15.3 ProcessedEvents

### Mục đích

Inbox idempotency cho event từ AI (`progress` / `completed` / `failed`). `EventId` là PK: event trùng → bỏ qua, không cập nhật job lần hai.

### Fields

| Field | Type | Description |
|---|---|---|
| EventId | varchar(150) PK | Id event từ AI |
| JobId | uuid | Job liên quan |
| EventType | varchar(100) | PROGRESSED, COMPLETED, FAILED, … |
| ProcessedAt | timestamptz | Thời điểm xử lý |

Không soft-delete.

### Index

```sql
CREATE INDEX IX_ProcessedEvents_JobId ON "ProcessedEvents"("JobId");
CREATE INDEX IX_ProcessedEvents_ProcessedAt ON "ProcessedEvents"("ProcessedAt");
```

---

# 16. Tổng hợp Index / Unique Index

Index bổ sung của Assignment Bank và Anti-Cheat được mô tả tại mục 9.11–9.12: hai unique index tên folder, unique key retry theo attempt, index FK folder/vi phạm đại diện, index listing kho và index lịch sử/incident. Các index này đã có trong migration, không phải đề xuất tạo mới.

## 16.1 Unique Index

| Index Name | Table | Columns | Purpose |
|---|---|---|---|
| UX_Roles_RoleName | Roles | RoleName | Không trùng tên role |
| UX_Users_Email | Users | Email | Không trùng email đang hoạt động |
| UX_RefreshTokens_TokenHash | RefreshTokens | TokenHash | Không trùng hash refresh token |
| UX_UserTokens_TokenHash | UserTokens | TokenHash | Không trùng hash email/password token |
| UX_TeacherProfiles_UserId | TeacherProfiles | UserId | 1 user ↔ 1 teacher profile |
| UX_StudentProfiles_UserId | StudentProfiles | UserId | 1 user ↔ 1 student profile |
| UX_Subjects_NormalizedName | Subjects | NormalizedName | Không trùng môn đã chuẩn hóa |
| UX_TeacherSubjects_TeacherId_SubjectId | TeacherSubjects | TeacherId, SubjectId | Không gán trùng môn |
| UX_SubjectRequests_Teacher_NormalizedName_Pending | SubjectRequests | RequestedByTeacherId, NormalizedName | Không trùng request pending |
| UX_Classes_TeacherId_ClassName | Classes | TeacherId, ClassName | GV không có 2 lớp trùng tên |
| UX_ClassStudents_ClassId_StudentId | ClassStudents | ClassId, StudentId | Không thêm HS trùng lớp |
| UX_ClassInvitations_InviteCode | ClassInvitations | InviteCode | Mã mời unique |
| UX_ClassInvitations_InviteToken | ClassInvitations | InviteToken | Token mời unique |
| UX_Lessons_SessionId | Lessons | SessionId | 1 lesson / session (soft-delete filter) |
| UX_Attendance_LessonId_StudentId | Attendance | LessonId, StudentId | 1 điểm danh / HS / buổi |
| UX_TuitionInvoices_ClassId_StudentId_PeriodStart | TuitionInvoices | ClassId, StudentId, PeriodStart | 1 khoản thu / học sinh / mốc bắt đầu kỳ, lọc IsDeleted = false |
| UX_AssignmentSubmissions_AssignmentId_StudentId | AssignmentSubmissions | AssignmentId, StudentId | 1 bài nộp / HS / bài |
| UX_Grades_SubmissionId | Grades | SubmissionId | 1 điểm / bài nộp |
| UX_StudentAnswers_AttemptId_QuestionId | StudentAnswers | AttemptId, QuestionId | 1 đáp án / câu / attempt |
| UX_AssignmentAttempts_Active_AssignmentId_StudentId | AssignmentAttempts | AssignmentId, StudentId | 1 attempt InProgress / HS / bài |
| UX_ExamImportJobs_AssignmentId | ExamImportJobs | AssignmentId | 1 job publish tối đa 1 Assignment |
| IX_ExamImportQuestionCorrections_JobId_QuestionId | ExamImportQuestionCorrections | JobId, QuestionId | 1 correction / câu / job |
| UX_Topics_SubjectId_TopicName | Topics | SubjectId, TopicName | Không trùng topic trong môn |
| UX_QuestionTopics_QuestionId_TopicId | QuestionTopics | QuestionId, TopicId | Không map trùng topic |
| UX_StudentTopicPerformance_StudentId_TopicId | StudentTopicPerformances | StudentId, TopicId | 1 phân tích / HS / topic |
| UX_NotificationTemplates_Name | NotificationTemplates | Name | Không trùng tên mẫu |
| UX_AIUsageLimits_UserId_Month_Year | AIUsageLimits | UserId, Month, Year | 1 quota / user / tháng |

## 16.2 Normal Index

| Index Name | Table | Columns | Purpose |
|---|---|---|---|
| IX_Users_RoleId | Users | RoleId | Lọc user theo role |
| IX_RefreshTokens_UserId_ExpiresAt | RefreshTokens | UserId, ExpiresAt | Token theo user |
| IX_UserTokens_UserId_TokenType | UserTokens | UserId, TokenType | Token xác minh/reset theo user |
| IX_UserTokens_TokenType_ExpiresAt | UserTokens | TokenType, ExpiresAt | Dọn token hết hạn theo loại |
| IX_TeacherSubjects_SubjectId | TeacherSubjects | SubjectId | Lọc GV theo môn |
| IX_SubjectRequests_Status | SubjectRequests | Status | Lọc request |
| IX_Classes_TeacherId | Classes | TeacherId | Lớp của GV |
| IX_Classes_GradeLevel | Classes | GradeLevel | Lọc lớp theo cấp |
| IX_Classes_SubjectId | Classes | SubjectId | Lớp theo môn |
| IX_ClassStudents_StudentId | ClassStudents | StudentId | Lớp của HS |
| IX_SchedulePatterns_ClassId | SchedulePatterns | ClassId | Lịch lặp |
| IX_ClassSessions_ClassId_StartDateTime | ClassSessions | ClassId, StartDateTime | Buổi theo lớp |
| IX_ClassSessions_PatternId | ClassSessions | PatternId | Buổi theo pattern |
| IX_Attendance_StudentId | Attendance | StudentId | Lịch sử điểm danh |
| IX_TuitionPayments_InvoiceId | TuitionPayments | InvoiceId | Unique có điều kiện: IsDeleted = false và Status IN ('Pending', 'Confirmed') |
| IX_LearningMaterials_ClassId | LearningMaterials | ClassId | Tài liệu theo lớp |
| IX_LearningMaterials_LessonId | LearningMaterials | LessonId | Tài liệu theo buổi |
| IX_Assignments_ClassId_Deadline | Assignments | ClassId, Deadline | Bài theo lớp/hạn |
| IX_Assignments_ClassId_IsExam | Assignments | ClassId, IsExam | Lọc bài tập / kiểm tra |
| IX_Assignments_SourceBankItemId | Assignments | SourceBankItemId | Bài tạo từ bank |
| IX_AssignmentAttachments_AssignmentId | AssignmentAttachments | AssignmentId | File đính kèm |
| IX_AssignmentQuestions_AssignmentId_OrderIndex | AssignmentQuestions | AssignmentId, OrderIndex | Câu hỏi theo bài |
| IX_AssignmentQuestionOptions_QuestionId | AssignmentQuestionOptions | QuestionId | Options theo câu |
| IX_AssignmentAttempts_AssignmentId_StudentId | AssignmentAttempts | AssignmentId, StudentId | Attempt theo bài+HS |
| IX_AssignmentAttempts_StudentId | AssignmentAttempts | StudentId | Attempt theo HS |
| IX_ExamImportJobs_TeacherId | ExamImportJobs | TeacherId | Job theo GV |
| IX_ExamImportJobs_Status | ExamImportJobs | Status | Lọc trạng thái import |
| IX_ExamImportJobs_CreatedAt | ExamImportJobs | CreatedAt | Job theo thời gian |
| IX_ExamImportJobs_TeacherId_CreatedAt | ExamImportJobs | TeacherId, CreatedAt | Job của GV theo thời gian |
| IX_OutboxMessages_Status_NextRetryAt | OutboxMessages | Status, NextRetryAt | Worker lấy pending |
| IX_OutboxMessages_CreatedAt | OutboxMessages | CreatedAt | Audit outbox |
| IX_OutboxMessages_Status_ClaimExpiresAt | OutboxMessages | Status, ClaimExpiresAt | Reclaim lease hết hạn |
| IX_ProcessedEvents_JobId | ProcessedEvents | JobId | Event theo job |
| IX_ProcessedEvents_ProcessedAt | ProcessedEvents | ProcessedAt | Dọn inbox cũ |
| IX_QuestionBankItems_TeacherId | QuestionBankItems | TeacherId | Ngân hàng theo GV |
| IX_QuestionBankItems_TeacherId_SubjectId | QuestionBankItems | TeacherId, SubjectId | Lọc bank theo môn |
| IX_QuestionBankAttachments_BankItemId | QuestionBankAttachments | BankItemId | File trong bank |
| IX_QuestionBankQuestions_BankItemId_OrderIndex | QuestionBankQuestions | BankItemId, OrderIndex | Câu trong bank |
| IX_QuestionBankQuestionOptions_BankQuestionId | QuestionBankQuestionOptions | BankQuestionId | Options trong bank |
| IX_QuestionTopics_TopicId | QuestionTopics | TopicId | Câu theo topic |
| IX_StudentRiskAlerts_ClassId_IsResolved | StudentRiskAlerts | ClassId, IsResolved | Cảnh báo lớp |
| IX_StudentRiskAlerts_StudentId | StudentRiskAlerts | StudentId | Cảnh báo HS |
| IX_Comments_LessonId | Comments | LessonId | Comment buổi |
| IX_Comments_AssignmentId | Comments | AssignmentId | Comment bài |
| IX_Comments_ParentCommentId | Comments | ParentCommentId | Reply |
| UX_ChatConversations_Class_ClassId | ChatConversations | ClassId | Một phòng chung / lớp |
| UX_ChatConversations_Direct_Pair | ChatConversations | ClassId, TeacherUserId, StudentUserId | Một Direct / cặp |
| UX_ChatMembershipPeriods_Open | ChatMembershipPeriods | ConversationId, UserId | Một khoảng mở / user |
| IX_ChatMembershipPeriods_ConversationId_UserId_StartSequence | ChatMembershipPeriods | ConversationId, UserId, StartSequence | Lịch sử khoảng |
| UX_ChatMessages_ConversationId_Sequence | ChatMessages | ConversationId, Sequence | Sequence trong phòng |
| UX_ChatMessages_ConversationId_SenderUserId_ClientMessageId | ChatMessages | ConversationId, SenderUserId, ClientMessageId | Idempotent gửi |
| UX_ChatMessagePins_ConversationId_Slot | ChatMessagePins | ConversationId, Slot | Tối đa 3 ghim / phòng |
| UX_ChatMessagePins_ConversationId_MessageId | ChatMessagePins | ConversationId, MessageId | Một tin một slot |
| IX_ChatMessagePins_ConversationId_PinnedAt | ChatMessagePins | ConversationId, PinnedAt | Sắp xếp ghim |
| UX_ChatAttachments_MessageId_AttachmentId | ChatAttachments | MessageId, AttachmentId | File gắn một tin |
| IX_ChatAttachments_Status_ExpiresAt | ChatAttachments | Status, ExpiresAt | Cleanup upload tạm |
| UX_ChatReadStates_ConversationId_UserId | ChatReadStates | ConversationId, UserId | Cursor đọc |
| UX_ChatOutbox_EventId | ChatOutbox | EventId | Dedupe event |
| IX_ChatOutbox_Claim | ChatOutbox | Status, NextAttemptAt, OccurredAt | Worker claim |
| IX_Notifications_UserId_IsRead | Notifications | UserId, IsRead | Thông báo |
| IX_AIRequests_UserId_CreatedAt | AIRequests | UserId, CreatedAt | Lịch sử AI |
| IX_ActivityLogs_UserId_CreatedAt | ActivityLogs | UserId, CreatedAt | Log theo user |
| IX_ActivityLogs_EntityName_EntityId | ActivityLogs | EntityName, EntityId | Log theo entity |

---

# 17. Script Index đề xuất (PostgreSQL)

Đối với Assignment Bank và Anti-Cheat, lấy DDL từ các migration đã liệt kê ở mục 9.12; không chạy script tạo index lặp lại trên database đã migrate. Mục 9.11–9.12 ghi các cột và filter tương ứng.

```sql
-- Roles
CREATE UNIQUE INDEX UX_Roles_RoleName ON "Roles"("RoleName") WHERE "IsDeleted" = false;

-- Users
CREATE UNIQUE INDEX UX_Users_Email ON "Users"("Email") WHERE "IsDeleted" = false;
CREATE INDEX IX_Users_RoleId ON "Users"("RoleId") WHERE "IsDeleted" = false;

-- RefreshTokens
CREATE UNIQUE INDEX UX_RefreshTokens_TokenHash ON "RefreshTokens"("TokenHash") WHERE "IsDeleted" = false;
CREATE INDEX IX_RefreshTokens_UserId_ExpiresAt ON "RefreshTokens"("UserId", "ExpiresAt")
WHERE "IsDeleted" = false AND "RevokedAt" IS NULL;

-- UserTokens
CREATE UNIQUE INDEX UX_UserTokens_TokenHash ON "UserTokens"("TokenHash") WHERE "IsDeleted" = false;
CREATE INDEX IX_UserTokens_UserId_TokenType ON "UserTokens"("UserId", "TokenType") WHERE "IsDeleted" = false;
CREATE INDEX IX_UserTokens_TokenType_ExpiresAt ON "UserTokens"("TokenType", "ExpiresAt") WHERE "IsDeleted" = false;

-- Profiles
CREATE UNIQUE INDEX UX_TeacherProfiles_UserId ON "TeacherProfiles"("UserId") WHERE "IsDeleted" = false;
CREATE UNIQUE INDEX UX_StudentProfiles_UserId ON "StudentProfiles"("UserId") WHERE "IsDeleted" = false;

-- Subjects
CREATE UNIQUE INDEX UX_Subjects_NormalizedName ON "Subjects"("NormalizedName") WHERE "IsDeleted" = false;
CREATE UNIQUE INDEX UX_TeacherSubjects_TeacherId_SubjectId ON "TeacherSubjects"("TeacherId", "SubjectId") WHERE "IsDeleted" = false;
CREATE INDEX IX_TeacherSubjects_SubjectId ON "TeacherSubjects"("SubjectId") WHERE "IsDeleted" = false;
CREATE INDEX IX_SubjectRequests_Status ON "SubjectRequests"("Status") WHERE "IsDeleted" = false;
CREATE UNIQUE INDEX UX_SubjectRequests_Teacher_NormalizedName_Pending
ON "SubjectRequests"("RequestedByTeacherId", "NormalizedName")
WHERE "Status" = 'Pending' AND "IsDeleted" = false;

-- Classes
CREATE UNIQUE INDEX UX_Classes_TeacherId_ClassName ON "Classes"("TeacherId", "ClassName") WHERE "IsDeleted" = false;
CREATE INDEX IX_Classes_TeacherId ON "Classes"("TeacherId") WHERE "IsDeleted" = false;
CREATE INDEX IX_Classes_SubjectId ON "Classes"("SubjectId") WHERE "IsDeleted" = false;
CREATE INDEX IX_Classes_GradeLevel ON "Classes"("GradeLevel") WHERE "IsDeleted" = false;
CREATE UNIQUE INDEX UX_ClassStudents_ClassId_StudentId ON "ClassStudents"("ClassId", "StudentId") WHERE "IsDeleted" = false;
CREATE INDEX IX_ClassStudents_StudentId ON "ClassStudents"("StudentId") WHERE "IsDeleted" = false;
CREATE UNIQUE INDEX UX_ClassInvitations_InviteCode ON "ClassInvitations"("InviteCode") WHERE "IsDeleted" = false;
CREATE UNIQUE INDEX UX_ClassInvitations_InviteToken ON "ClassInvitations"("InviteToken") WHERE "IsDeleted" = false;

-- Schedule / Lessons
CREATE INDEX IX_SchedulePatterns_ClassId ON "SchedulePatterns"("ClassId") WHERE "IsDeleted" = false;
CREATE INDEX IX_ClassSessions_ClassId_StartDateTime ON "ClassSessions"("ClassId", "StartDateTime") WHERE "IsDeleted" = false;
CREATE INDEX IX_ClassSessions_PatternId ON "ClassSessions"("PatternId") WHERE "PatternId" IS NOT NULL AND "IsDeleted" = false;
CREATE UNIQUE INDEX UX_Lessons_SessionId ON "Lessons"("SessionId") WHERE "IsDeleted" = false;
CREATE UNIQUE INDEX UX_Attendance_LessonId_StudentId ON "Attendance"("LessonId", "StudentId") WHERE "IsDeleted" = false;
CREATE INDEX IX_Attendance_StudentId ON "Attendance"("StudentId") WHERE "IsDeleted" = false;

-- Tuition / Materials
CREATE UNIQUE INDEX UX_TuitionInvoices_ClassId_StudentId_PeriodStart
ON "TuitionInvoices"("ClassId", "StudentId", "PeriodStart") WHERE "IsDeleted" = false;
CREATE UNIQUE INDEX "IX_TuitionPayments_InvoiceId" ON "TuitionPayments"("InvoiceId")
WHERE "IsDeleted" = false AND "Status" IN ('Pending', 'Confirmed');
CREATE INDEX IX_LearningMaterials_ClassId ON "LearningMaterials"("ClassId") WHERE "IsDeleted" = false;
CREATE INDEX IX_LearningMaterials_LessonId ON "LearningMaterials"("LessonId") WHERE "LessonId" IS NOT NULL AND "IsDeleted" = false;

-- Assignments (unified exam/homework)
CREATE INDEX IX_Assignments_ClassId_Deadline ON "Assignments"("ClassId", "Deadline") WHERE "IsDeleted" = false;
CREATE INDEX IX_Assignments_ClassId_IsExam ON "Assignments"("ClassId", "IsExam") WHERE "IsDeleted" = false;
CREATE INDEX IX_Assignments_SourceBankItemId ON "Assignments"("SourceBankItemId")
WHERE "SourceBankItemId" IS NOT NULL AND "IsDeleted" = false;
CREATE INDEX IX_AssignmentAttachments_AssignmentId ON "AssignmentAttachments"("AssignmentId") WHERE "IsDeleted" = false;
CREATE INDEX IX_AssignmentQuestions_AssignmentId_OrderIndex ON "AssignmentQuestions"("AssignmentId", "OrderIndex") WHERE "IsDeleted" = false;
CREATE INDEX IX_AssignmentQuestionOptions_QuestionId ON "AssignmentQuestionOptions"("QuestionId") WHERE "IsDeleted" = false;
CREATE UNIQUE INDEX UX_AssignmentSubmissions_AssignmentId_StudentId ON "AssignmentSubmissions"("AssignmentId", "StudentId") WHERE "IsDeleted" = false;
CREATE UNIQUE INDEX UX_Grades_SubmissionId ON "Grades"("SubmissionId") WHERE "IsDeleted" = false;
CREATE INDEX IX_AssignmentAttempts_AssignmentId_StudentId ON "AssignmentAttempts"("AssignmentId", "StudentId") WHERE "IsDeleted" = false;
CREATE INDEX IX_AssignmentAttempts_StudentId ON "AssignmentAttempts"("StudentId") WHERE "IsDeleted" = false;
CREATE UNIQUE INDEX UX_AssignmentAttempts_Active_AssignmentId_StudentId
ON "AssignmentAttempts"("AssignmentId", "StudentId")
WHERE "IsDeleted" = false AND "Status" = 'InProgress';
CREATE UNIQUE INDEX UX_StudentAnswers_AttemptId_QuestionId ON "StudentAnswers"("AttemptId", "QuestionId") WHERE "IsDeleted" = false;

-- Exam import + messaging
CREATE INDEX IX_ExamImportJobs_TeacherId ON "ExamImportJobs"("TeacherId") WHERE "IsDeleted" = false;
CREATE INDEX IX_ExamImportJobs_Status ON "ExamImportJobs"("Status") WHERE "IsDeleted" = false;
CREATE INDEX IX_ExamImportJobs_CreatedAt ON "ExamImportJobs"("CreatedAt") WHERE "IsDeleted" = false;
CREATE INDEX IX_ExamImportJobs_TeacherId_CreatedAt ON "ExamImportJobs"("TeacherId", "CreatedAt") WHERE "IsDeleted" = false;
CREATE UNIQUE INDEX UX_ExamImportJobs_AssignmentId ON "ExamImportJobs"("AssignmentId")
WHERE "AssignmentId" IS NOT NULL AND "IsDeleted" = false;
CREATE UNIQUE INDEX IX_ExamImportQuestionCorrections_JobId_QuestionId
ON "ExamImportQuestionCorrections"("JobId", "QuestionId");
CREATE INDEX IX_OutboxMessages_Status_NextRetryAt ON "OutboxMessages"("Status", "NextRetryAt");
CREATE INDEX IX_OutboxMessages_CreatedAt ON "OutboxMessages"("CreatedAt");
CREATE INDEX IX_OutboxMessages_Status_ClaimExpiresAt ON "OutboxMessages"("Status", "ClaimExpiresAt");
CREATE INDEX IX_ProcessedEvents_JobId ON "ProcessedEvents"("JobId");
CREATE INDEX IX_ProcessedEvents_ProcessedAt ON "ProcessedEvents"("ProcessedAt");

-- Question bank
CREATE INDEX IX_QuestionBankItems_TeacherId ON "QuestionBankItems"("TeacherId") WHERE "IsDeleted" = false;
CREATE INDEX IX_QuestionBankItems_TeacherId_SubjectId ON "QuestionBankItems"("TeacherId", "SubjectId") WHERE "IsDeleted" = false;
CREATE INDEX IX_QuestionBankAttachments_BankItemId ON "QuestionBankAttachments"("BankItemId") WHERE "IsDeleted" = false;
CREATE INDEX IX_QuestionBankQuestions_BankItemId_OrderIndex ON "QuestionBankQuestions"("BankItemId", "OrderIndex") WHERE "IsDeleted" = false;
CREATE INDEX IX_QuestionBankQuestionOptions_BankQuestionId ON "QuestionBankQuestionOptions"("BankQuestionId") WHERE "IsDeleted" = false;

-- Analytics / Risk / Comms / AI / Logs
CREATE UNIQUE INDEX UX_Topics_SubjectId_TopicName ON "Topics"("SubjectId", "TopicName") WHERE "IsDeleted" = false;
CREATE UNIQUE INDEX UX_QuestionTopics_QuestionId_TopicId ON "QuestionTopics"("QuestionId", "TopicId") WHERE "IsDeleted" = false;
CREATE INDEX IX_QuestionTopics_TopicId ON "QuestionTopics"("TopicId") WHERE "IsDeleted" = false;
CREATE UNIQUE INDEX UX_StudentTopicPerformance_StudentId_TopicId ON "StudentTopicPerformances"("StudentId", "TopicId");
CREATE INDEX IX_StudentRiskAlerts_ClassId_IsResolved ON "StudentRiskAlerts"("ClassId", "IsResolved") WHERE "IsDeleted" = false;
CREATE INDEX IX_StudentRiskAlerts_StudentId ON "StudentRiskAlerts"("StudentId") WHERE "IsDeleted" = false;
CREATE INDEX IX_Comments_LessonId ON "Comments"("LessonId") WHERE "LessonId" IS NOT NULL AND "IsDeleted" = false;
CREATE INDEX IX_Comments_AssignmentId ON "Comments"("AssignmentId") WHERE "AssignmentId" IS NOT NULL AND "IsDeleted" = false;
CREATE INDEX IX_Comments_ParentCommentId ON "Comments"("ParentCommentId") WHERE "ParentCommentId" IS NOT NULL AND "IsDeleted" = false;
CREATE UNIQUE INDEX UX_ChatConversations_Class_ClassId ON "ChatConversations"("ClassId") WHERE "Kind" = 'Class' AND "IsDeleted" = false;
CREATE UNIQUE INDEX UX_ChatConversations_Direct_Pair ON "ChatConversations"("ClassId", "TeacherUserId", "StudentUserId") WHERE "Kind" = 'Direct' AND "IsDeleted" = false;
CREATE INDEX IX_ChatConversations_ClassId_Kind ON "ChatConversations"("ClassId", "Kind") WHERE "IsDeleted" = false;
CREATE UNIQUE INDEX UX_ChatMembershipPeriods_Open ON "ChatMembershipPeriods"("ConversationId", "UserId") WHERE "EndSequence" IS NULL AND "IsDeleted" = false;
CREATE INDEX IX_ChatMembershipPeriods_ConversationId_UserId_StartSequence ON "ChatMembershipPeriods"("ConversationId", "UserId", "StartSequence") WHERE "IsDeleted" = false;
CREATE UNIQUE INDEX UX_ChatMessages_ConversationId_Sequence ON "ChatMessages"("ConversationId", "Sequence") WHERE "IsDeleted" = false;
CREATE UNIQUE INDEX UX_ChatMessages_ConversationId_SenderUserId_ClientMessageId ON "ChatMessages"("ConversationId", "SenderUserId", "ClientMessageId") WHERE "IsDeleted" = false;
CREATE UNIQUE INDEX UX_ChatMessagePins_ConversationId_Slot ON "ChatMessagePins"("ConversationId", "Slot") WHERE "IsDeleted" = false;
CREATE UNIQUE INDEX UX_ChatMessagePins_ConversationId_MessageId ON "ChatMessagePins"("ConversationId", "MessageId") WHERE "IsDeleted" = false;
CREATE INDEX IX_ChatMessagePins_ConversationId_PinnedAt ON "ChatMessagePins"("ConversationId", "PinnedAt") WHERE "IsDeleted" = false;
CREATE UNIQUE INDEX UX_ChatAttachments_MessageId_AttachmentId ON "ChatAttachments"("MessageId", "AttachmentId") WHERE "MessageId" IS NOT NULL AND "IsDeleted" = false;
CREATE INDEX IX_ChatAttachments_Status_ExpiresAt ON "ChatAttachments"("Status", "ExpiresAt");
CREATE UNIQUE INDEX UX_ChatReadStates_ConversationId_UserId ON "ChatReadStates"("ConversationId", "UserId") WHERE "IsDeleted" = false;
CREATE UNIQUE INDEX UX_ChatOutbox_EventId ON "ChatOutbox"("EventId");
CREATE UNIQUE INDEX UX_ChatOutbox_OperationKey ON "ChatOutbox"("OperationKey");
CREATE INDEX IX_ChatOutbox_Claim ON "ChatOutbox"("Status", "NextAttemptAt", "OccurredAt");
CREATE INDEX IX_Notifications_UserId_IsRead ON "Notifications"("UserId", "IsRead") WHERE "IsDeleted" = false;
CREATE UNIQUE INDEX UX_NotificationTemplates_Name ON "NotificationTemplates"("Name") WHERE "IsDeleted" = false;
CREATE INDEX IX_AIRequests_UserId_CreatedAt ON "AIRequests"("UserId", "CreatedAt");
CREATE UNIQUE INDEX UX_AIUsageLimits_UserId_Month_Year ON "AIUsageLimits"("UserId", "Month", "Year") WHERE "IsDeleted" = false;
CREATE INDEX IX_ActivityLogs_UserId_CreatedAt ON "ActivityLogs"("UserId", "CreatedAt");
CREATE INDEX IX_ActivityLogs_EntityName_EntityId ON "ActivityLogs"("EntityName", "EntityId");
```

---

# 18. Cấu trúc quan hệ tổng quan

Quan hệ bổ sung cho hai chức năng:

```text
TeacherProfiles → AssignmentFolders → AssignmentFolders (ParentFolderId)
AssignmentFolders → Assignments (FolderId nullable)
AssignmentAttempts → ExamViolations
ExamViolations → ExamViolations (CountedViolationId nullable)
```

```text
Roles
└── Users
    ├── RefreshTokens
    ├── UserTokens
    ├── TeacherProfiles
    │   ├── QuestionBankItems
    │   │   ├── QuestionBankAttachments
    │   │   └── QuestionBankQuestions
    │   │       └── QuestionBankQuestionOptions
    │   ├── Classes
    │   │   ├── ClassStudents
    │   │   ├── ClassInvitations
    │   │   ├── SchedulePatterns
    │   │   ├── ClassSessions
    │   │   │   └── Lessons
    │   │   │       ├── Attendance
    │   │   │       ├── LearningMaterials
    │   │   │       └── Assignments   -- IsExam phân biệt kiểm tra / bài tập
    │   │   │           ├── AssignmentAttachments
    │   │   │           ├── AssignmentQuestions
    │   │   │           │   ├── AssignmentQuestionOptions
    │   │   │           │   └── QuestionTopics
    │   │   │           ├── AssignmentSubmissions
    │   │   │           │   └── Grades
    │   │   │           └── AssignmentAttempts
    │   │   │               └── StudentAnswers
    │   │   ├── ExamImportJobs        -- SessionId; publish → AssignmentId
    │   │   │   └── ExamImportQuestionCorrections
    │   │   ├── StudentRiskAlerts
    │   │   └── TuitionInvoices
    │   │       └── TuitionPayments
    │   ├── TeacherSubjects
    │   └── SubjectRequests
    │
    ├── StudentProfiles
    │   ├── ClassStudents
    │   ├── Attendance
    │   ├── AssignmentSubmissions
    │   ├── AssignmentAttempts
    │   ├── StudentTopicPerformances
    │   ├── StudentRiskAlerts
    │   └── TuitionInvoices
    │
    ├── Notifications
    ├── AIRequests
    ├── AIUsageLimits
    └── ActivityLogs

OutboxMessages          -- không gắn User; worker publish
ProcessedEvents         -- inbox idempotency theo EventId

Subjects
├── Classes
├── Topics
│   ├── QuestionTopics
│   └── StudentTopicPerformances
├── TeacherSubjects
└── QuestionBankItems
```

---

# 19. Ghi chú triển khai

## 19.1 Không dùng ON DELETE CASCADE cho dữ liệu nghiệp vụ

Vì soft delete, không cascade delete trên Classes, SchedulePatterns, ClassSessions, Lessons, Attendance, Assignments, QuestionBankItems, TuitionInvoices, ExamImportJobs… — xử lý ở service layer.

Các ngoại lệ Cascade cho dữ liệu phụ thuộc: `ClassSettings.ClassId`, `ClassNotes.ClassId`, `ClassTodos.ClassId`; `ExamImportQuestionCorrections.JobId`, `ExamImportQuestionAiEdits.JobId`; `KnowledgeChunkEmbeddings.KnowledgeChunkId`. Xóa mềm entity cha không kích hoạt database cascade. `StudentAnswerAttachments.AnswerId` dùng Restrict để bảo vệ tệp và annotation liên quan.

## 19.2 Business Logic quan trọng

### Trùng lịch

Không unique `ClassSessions(ClassId, StartDateTime)`. Kiểm tra giao khoảng thời gian của giáo viên trong service.

### Thời gian buổi học

`ClassSession.StartDateTime` / `EndDateTime` là nguồn sự thật. Lưu UTC (`timestamptz`); API/FE gửi ISO 8601 UTC, FE hiển thị giờ Việt Nam. Lesson không có `LessonDate` / `ClassId`.

Create/Edit Session so sánh **giờ Việt Nam (UTC+7)** với Teacher Time Window và so sánh `End − Start` với `ClassSettings.SessionDurationMinutes` **chỉ áp dụng khi Create** (nếu BE enforce). **Edit Session (PATCH / PUT pattern):** chỉ yêu cầu `EndDateTime > StartDateTime`; `SessionDurationMinutes` trên lớp và `sessionDurationMinutes` trong GET detail là **gợi ý default cho FE** khi đổi giờ bắt đầu — giáo viên có thể đặt duration tùy ý khi sửa.

### Class Session Duration (PRE-T04)

`ClassSettings.SessionDurationMinutes` — mặc định **90**, phạm vi 15–240. GET/PUT `/api/classes/{classId}/settings`. Calendar đọc qua `GET /api/schedules/calendar-config?classId=`. **Edit Session:** duration thực tế **không bắt** bằng giá trị lớp — field này + `sessionDurationMinutes` trong session detail là default gợi ý cho FE.

### Teacher Time Window (PRE-T05)

`TeacherProfiles.TeachingWindowStart` / `TeachingWindowEnd` — mặc định **07:00–21:00** (time, giờ Việt Nam). Áp dụng cho mọi lớp của giáo viên. Đọc trên `GET /api/users/me`; cập nhật `PUT /api/users/me/teaching-window`. Calendar trả cùng window trong `calendar-config`. Ví dụ `20:00–21:30` không hợp lệ nếu window kết thúc lúc 21:00.

### Tạo lịch (Create Schedule)

Hai mode trên `POST /api/schedules/patterns`:

- **Không lặp:** body có `sessions[]` (`date` + `startTime` + `endTime` từng ô calendar). Tạo `ClassSession` + `Lesson`; `PatternId` = null. Không dùng `daysOfWeek` — chỉ biết thứ thì không phân 21/08 với 28/08.
- **Có lặp:** body có `daysOfWeek` + `startTime`/`endTime` + `repeat`. Tạo `SchedulePattern` rồi generate session.
  - `AfterOccurrences`: BE tính đủ N buổi, ghi `Occurrences` và `EndDate` = ngày buổi cuối.
  - `UntilDate`: lặp đến `EndDate`.
- Location/MeetingLink chỉ trên `ClassSession`. Lúc create, BE ghi xuống từng session được sinh.
- Không unique `(ClassId, StartDateTime)`. Trùng giờ GV/lớp → 409 ở service.
- Không generate quá xa: đến `EndDate` hoặc tối đa N tuần nếu `EndDate` null.

### Sửa một buổi (Only this session)

`PATCH ClassSession.StartDateTime` / `EndDateTime` / Location / MeetingLink. Session `Completed` không sửa được; session đã soft-delete không được query thấy. Chỉ yêu cầu `EndDateTime > StartDateTime` — **không** bắt duration lớp hay Teacher Time Window. Target phải có `StartDateTime > IDateTime.UtcNow`; target bằng hoặc trước hiện tại trả `409 Schedule.Session.PastCannotBeScheduled`, kể cả request giữ nguyên giờ cũ và chỉ sửa Location/MeetingLink.

Khi đổi ngày làm session vượt qua các session active khác của cùng lớp, backend giữ thứ tự nội dung bằng cách sắp session theo thời gian cũ, sắp lại tập slot đích rồi ghép theo index. Chỉ thời gian được phân phối lại; `SessionId`, `PatternId`, `LessonId` và dữ liệu học tập không đổi. Session `Cancelled` được bỏ khỏi chuỗi phân phối lại, giữ nguyên identity, thời gian, pattern và lý do nghỉ, nhưng vẫn giữ slot khi kiểm tra overlap. Session `Completed` hoặc có `StartDateTime <= UtcNow` bị khóa; nếu khoảng di chuyển chứa một session như vậy, toàn bộ request bị từ chối với `Schedule.Session.SequenceLocked`. Kiểm tra thời gian, sequence, overlap và cập nhật chạy trong cùng transaction `Serializable`.

### Sửa rule — cùng thứ, đổi giờ / phòng / link

`PUT` pattern tại chỗ. `StartTime`/`EndTime` thuộc pattern. `Location`/`MeetingLink` **không** nằm trên pattern — reconcile xuống các `ClassSession` `Scheduled` tương lai:

- Chỉ session `Scheduled` có `StartDateTime > UtcNow` mới được reconcile; cập nhật giờ trên pattern và ghi Location/MeetingLink mới lên các session này, kể cả đã có lesson, điểm danh, bài tập hoặc tài liệu.
- Session mới thuộc rule → tạo (+ Lesson).
- Session tương lai dư do người dùng chủ động rút ngắn rule → soft-delete bằng `IsDeleted`; giữ nguyên Lesson và dữ liệu liên kết để audit.
- Session đã bắt đầu dù DB còn `Scheduled`, cùng với `Completed` và `Cancelled`, giữ nguyên identity, thời gian, pattern và dữ liệu học tập; không tham gia phân phối lại.
- Mọi occurrence dùng cho Update/Create phải có `StartDateTime > UtcNow`. Nếu rule sinh occurrence bằng hoặc trước hiện tại thì từ chối toàn request với `Schedule.Session.PastCannotBeScheduled`; không skip hoặc đẩy sang tuần sau.
- Generation, reconcile, reserved-slot/overlap check và cập nhật pattern/session chạy atomically trong cùng transaction `Serializable`.

### Sửa rule — đổi thứ (2-4-6 → 3-5-7) hoặc đổi `StartDate`

Không `UPDATE DaysOfWeek` tại chỗ (mất ngữ cảnh session cũ).

1. `effectiveFrom` là cutoff chọn session nguồn được phép di chuyển; khi đổi weekday, slot đích bắt đầu từ tuần Việt Nam (Thứ Hai–Chủ nhật) chứa session movable đầu tiên và không được vượt ngược qua session được giữ gần nhất.
2. Đóng pattern cũ tại ngày trước occurrence đích đầu tiên và tạo pattern mới từ ngày occurrence đó. Nếu occurrence đích sớm hơn `StartDate` pattern cũ thì đóng pattern cũ tại chính `StartDate` để bảo đảm `EndDate >= StartDate`.
3. Session trước `effectiveFrom`, đã bắt đầu, `Completed` hoặc `Cancelled`: không đổi ngày. Session đã bắt đầu, `Completed` hoặc `Cancelled` giữ **`PatternId` cũ** (lịch sử). Session `Scheduled` tương lai nằm trước `effectiveFrom` cũng không đổi ngày nhưng **chuyển sang pattern mới**, để mọi buổi tương lai luôn thuộc một pattern duy nhất; sửa "Buổi này và các buổi sau" từ bất kỳ buổi nào vẫn áp dụng cho cả chuỗi còn lại.
4. Mọi session `Scheduled` có `StartDateTime > UtcNow` từ `effectiveFrom` được ghép tuyến tính với occurrence mới và chuyển `PatternId` tại chỗ, không phụ thuộc việc đã có dữ liệu học tập.
5. Khi đổi thứ mà giữ nguyên điều kiện kết thúc: mỗi session movable được dời 1-1 (thứ giữ nguyên → cùng ngày; thứ bị bỏ → thứ thay thế trong cùng tuần). Chỉ tạo buổi mới cho thứ được **thêm thật sự** (không thay cho thứ nào) và trong khoảng tuần của các session đang có; thứ bị bỏ không có thứ thay thế → soft-delete. Không suy số buổi bằng "số tuần × số thứ" (đếm dư khi tuần đầu/cuối chỉ có một phần). Đổi 1 thứ lấy 1 thứ thì `CreatedCount = 0`, `DeletedCount = 0`.
6. Với rule một buổi/tuần, đổi sang bất kỳ weekday nào rồi đổi lại phải giữ session trong cùng tuần tương ứng; không được đẩy cả chuỗi sang tuần kế tiếp.
7. `POST /api/schedules/patterns/{patternId}/preview` nhận cùng body với `PUT` và chạy đúng logic trên nhưng không ghi DB. Trả về vị trí mới của từng buổi (`slots`, `sessionId = null` là buổi tạo mới), `affectedSessionIds` (buổi bị dời/xóa), số lượng theo loại và `conflictMessage` nếu trùng lịch giáo viên. FE dùng kết quả này để vẽ preview và đếm "Dự kiến ảnh hưởng", không tự tính.

### Trạng thái và soft delete của ClassSession

- `Status` có `Scheduled`, `Completed` và `Cancelled`; `Cancelled` là buổi nghỉ nhưng vẫn tồn tại và giữ slot trên lịch.
- Input đổi trạng thái chấp nhận tên enum không phân biệt hoa thường và bỏ khoảng trắng ở hai đầu; backend luôn lưu và trả về dạng chuẩn `Scheduled`, `Completed`, `Cancelled`. Chuỗi số không được chấp nhận.
- `CancellationReason` là tùy chọn, tối đa 500 ký tự; khi khôi phục về `Scheduled` phải xóa reason.
- Chỉ soft-delete khi người dùng xóa buổi. Global query filter loại session soft-deleted khỏi calendar, overlap và API thông thường.
- Dữ liệu legacy từng được migration thành `Status = Scheduled`, `IsDeleted = true` không được tự động khôi phục.
- Pattern reconcile giữ nguyên session `Cancelled` (identity, thời gian và `PatternId`) và tính nó vào `KeptCount`/reserved-slot check.

### Tên bài Assignment

Không unique `(ClassId, Title, Deadline)`.

### IsExam

- `IsExam = false`: bài tập thường (nộp file/text là chính).
- `IsExam = true`: bài kiểm tra (ưu tiên `DurationMinutes`, câu hỏi, `AssignmentAttempts`).

### Exam import → Published exam

- AI chỉ tạo draft (`result.json` trên object storage). Giáo viên sửa qua `ExamImportQuestionCorrections`.
- `POST verify` chỉ khi `ReviewRequired`. `POST publish` chỉ khi `Verified`; tạo `Assignment` Published + copy câu hỏi; gán `ExamImportJobs.AssignmentId`.
- Student API (`GET /api/student/exams`, start/save/submit) chỉ đọc `Assignments` `IsExam = true` và `Status = Published`. Response attempt **không** chứa `IsCorrect` / answer key.

### Attempt exam

- `ExpiresAt` chốt lúc start: `min(now + DurationMinutes, Deadline)`.
- Unique một attempt `InProgress` / (AssignmentId, StudentId). Submit idempotent; double-submit không tạo hai kết quả.

### Ngân hàng đề

- Bank thuộc `TeacherId`, không thuộc Class.
- Giao bài từ bank = **copy** sang `Assignments` + gán `SourceBankItemId`.
- Sửa bank không tự sửa các Assignment đã giao.

### Môn học trùng

Dùng `NormalizedName` + admin duyệt `SubjectRequests`.

### Identity + Refresh Token

- Login Local / Google OAuth → access JWT + lưu `RefreshTokens.TokenHash`.
- Refresh / logout → rotate hoặc revoke.
- Email verification → tạo `UserTokens.TokenHash`, gửi token dài qua email link, verify bằng hash.
- Password reset → tạo OTP 6 số, lưu hash vào `UserTokens.TokenHash`, gửi OTP qua email, verify bằng hash.
- Token/OTP hợp lệ sau khi dùng phải set `UsedAt` hoặc `RevokedAt`.

---

# 20. MVP Tables

Các bảng đã bổ sung cho kho bài tập và chống gian lận: `AssignmentFolders`, `ExamViolations` (chi tiết mục 9.11–9.12).

- Roles
- Users
- RefreshTokens
- UserTokens
- TeacherProfiles
- StudentProfiles
- Subjects
- TeacherSubjects
- SubjectRequests
- Classes
- ClassStudents
- ClassInvitations
- SchedulePatterns
- ClassSessions
- Lessons
- Attendance
- TuitionInvoices
- TuitionPayments
- ServicePlans
- SubscriptionOrders
- SubscriptionPayments
- TeacherSubscriptions
- LearningMaterials
- Assignments
- AssignmentAttachments
- AssignmentQuestions
- AssignmentQuestionOptions
- AssignmentSubmissions
- AssignmentAttempts
- StudentAnswers
- Grades
- ExamImportJobs
- ExamImportQuestionCorrections
- OutboxMessages
- ProcessedEvents
- QuestionBankItems
- QuestionBankAttachments
- QuestionBankQuestions
- QuestionBankQuestionOptions
- Topics
- QuestionTopics
- StudentTopicPerformances
- StudentRiskAlerts
- Comments
- ChatConversations
- ChatMembershipPeriods
- ChatMessages
- ChatMessagePins
- ChatAttachments
- ChatReadStates
- ChatOutbox
- Notifications
- NotificationTemplates
- AIRequests
- AIUsageLimits
- KnowledgeChunks
- KnowledgeChunkEmbeddings
- ActivityLogs

---

# 21. Phase 2 Tables

- PracticeQuizzes / PracticeQuestions / StudentPracticeHistory (quiz tự luyện của học sinh — khác ngân hàng đề GV)
- GradeHistories
- SubmissionAttempts (nộp bài tập thường nhiều lần, nếu cần tách khỏi model hiện tại)
# 22. Teacher Subscriptions — Gói dịch vụ giáo viên

Nguồn schema: migration `20260918043751_AddTeacherSubscriptions`, entity và EF configuration trong module `Subscriptions`. Migration này **chỉ thêm** bốn bảng và một sequence, không thêm/sửa cột của bảng cũ. Tài liệu mô tả schema trong code, không khẳng định migration đã áp dụng vào database đang chạy.

## 22.1 ServicePlans

Danh mục Free/Tháng/Năm/Điểm AI mua thêm. Kế thừa `AuditableEntity`.

| Field | Type | Description |
|---|---|---|
| ServicePlanId | uuid PK | Mã gói |
| Code | varchar(16) | Free, Monthly, Yearly, CreditPack; enum lưu dạng chuỗi |
| Name | varchar(100) | Tên hiển thị |
| PriceVnd | integer | Giá VND nguyên |
| DurationMonths | integer | Free = 0, Monthly = 1, Yearly = 12, CreditPack = 0 |
| AllowsAi | boolean | Free và CreditPack = false; Monthly, Yearly = true |
| IsAvailable | boolean | Trạng thái mở bán |

`CK_ServicePlans_Values`: PriceVnd >= 0; mã/thời hạn/quyền AI phải đúng tổ hợp trên; gói trả phí mở bán phải có PriceVnd > 0; Free luôn có giá 0. CreditPack được thêm vào CHECK bởi migration `20261218054013_AddCreditPackPlan`. Bản ghi seed và GUID xem mục 6.13 của [DATABASE_SEEDING.md](DATABASE_SEEDING.md).

## 22.2 SubscriptionOrders

Đơn mua/gia hạn của giáo viên. Kế thừa `SoftDeletableEntity`.

| Field | Type | Description |
|---|---|---|
| SubscriptionOrderId | uuid PK | Mã đơn nội bộ |
| TeacherId | uuid FK | TeacherProfiles.TeacherId |
| ServicePlanId | uuid FK | ServicePlans.ServicePlanId |
| RequestId | uuid | Khóa retry do client tạo; duy nhất theo giáo viên |
| OrderCode | bigint | Mã đơn gửi PayOS, lấy từ sequence |
| PlanCode | varchar(16) | Bản chụp mã gói lúc mua |
| AmountVnd | integer | Bản chụp giá lúc mua |
| DurationMonths | integer | Bản chụp thời hạn lúc mua |
| AllowsAi | boolean | Bản chụp quyền AI lúc mua |
| Status | varchar(24) | Trạng thái đơn, xem bên dưới |
| PaymentLinkId | varchar(100) null | Mã link PayOS |
| CheckoutUrl | varchar(2048) null | URL thanh toán |
| ExpiresAt | timestamptz | Hạn thanh toán |
| PaidAt | timestamptz null | Thời điểm thanh toán được chấp nhận |
| LastCheckedAt | timestamptz null | Lần đối soát gần nhất |
| ReviewReason | varchar(100) null | Lý do cần đối soát |

`CK_SubscriptionOrders_Values`: AmountVnd > 0; đơn CreditPack có DurationMonths = 0, đơn khác có DurationMonths IN (1, 12). Việc không cho mua Free và kiểm tra gói đang mở bán nằm ở Application.

| Status | Ý nghĩa |
|---|---|
| Creating | Đơn đã lưu, đang tạo hoặc khôi phục link PayOS |
| Pending | Đang chờ thanh toán |
| Paid | Đã xác nhận thanh toán và cấp kỳ sử dụng |
| Cancelled | Link đã hủy |
| Expired | Đơn/link hết hạn |
| NeedsReview | Có tiền nhưng cần đối soát, chưa tự cấp quyền |

Enum nằm ở `Domain/Enums/SubscriptionOrderStatus.cs`; cột lưu chuỗi, chưa có CHECK riêng cho enum. ReviewReason hiện có: LATE_PAYMENT, PAYMENT_AMOUNT_MISMATCH, PARTIAL_OR_UNSETTLED_PAYMENT, NO_ACTIVE_PLAN (đã trả tiền mua điểm nhưng không còn kỳ đang chạy để cộng). Giao dịch hợp lệ có thể được xác nhận sau trạng thái Cancelled/Expired; không xem hai trạng thái này là bằng chứng chưa nhận tiền.

## 22.3 SubscriptionPayments

Các giao dịch ngân hàng của đơn PayOS. Kế thừa `SoftDeletableEntity`; không dùng bảng TuitionPayments.

| Field | Type | Description |
|---|---|---|
| SubscriptionPaymentId | uuid PK | Mã bản ghi giao dịch |
| SubscriptionOrderId | uuid FK | SubscriptionOrders.SubscriptionOrderId |
| Reference | varchar(150) | Mã tham chiếu giao dịch, duy nhất toàn lịch sử |
| AmountVnd | bigint | Số tiền thực nhận của giao dịch |
| Currency | varchar(10) | Tiền tệ; nghiệp vụ hiện chấp nhận VND |
| PaidAt | timestamptz | Thời điểm giao dịch ngân hàng |

Một đơn có thể có nhiều giao dịch. Bảng giữ số tiền thực nhận để đối soát; kiểm tra tổng tiền, tiền tệ và hạn thanh toán thuộc Application, không phải CHECK constraint của bảng này.

## 22.4 TeacherSubscriptions

Các kỳ sử dụng được cấp từ đơn đã thanh toán. Kế thừa `SoftDeletableEntity`.

| Field | Type | Description |
|---|---|---|
| TeacherSubscriptionId | uuid PK | Mã kỳ sử dụng |
| TeacherId | uuid FK | TeacherProfiles.TeacherId |
| SubscriptionOrderId | uuid FK, unique | Đơn nguồn; tối đa một kỳ cho mỗi đơn |
| PlanCode | varchar(16) | Mã gói đã cấp |
| AllowsAi | boolean | Quyền AI đã cấp |
| StartsAt | timestamptz | Bắt đầu, tính cả thời điểm này |
| EndsAt | timestamptz | Kết thúc, không tính thời điểm này |

`CK_TeacherSubscriptions_Period`: EndsAt > StartsAt. Không có cột Status: kỳ hiện tại/tương lai/hết hạn được suy ra từ thời gian. Bắt đầu kỳ mới = max(now UTC, EndsAt cuối cùng còn hiệu lực/đã xếp lịch); kết thúc tính bằng AddMonths(DurationMonths). Không có kỳ đang hiệu lực thì giáo viên dùng Free, không cần bản ghi subscription Free.

## 22.5 Audit và quan hệ

Cả bốn bảng có IsDeleted (boolean), DeletedAt (timestamptz null), DeletedByUserId (uuid null), CreatedAt (timestamptz), UpdatedAt (timestamptz null). **Chỉ ServicePlans** có thêm CreatedByUserId và UpdatedByUserId (uuid null). Các cột user audit không được migration này khai báo FK. Không có API xóa dữ liệu thanh toán.

```text
TeacherProfiles (1) ── (N) SubscriptionOrders
ServicePlans (1) ── (N) SubscriptionOrders
SubscriptionOrders (1) ── (N) SubscriptionPayments
SubscriptionOrders (1) ── (0..1) TeacherSubscriptions
TeacherProfiles (1) ── (N) TeacherSubscriptions
```

Tất cả FK trên dùng DeleteBehavior.Restrict. TeacherSubscriptions không có FK trực tiếp tới ServicePlans; mã gói được chụp từ đơn nguồn. Thời gian lưu UTC, giá dùng số nguyên VND.

## 22.6 Index và sequence

Tên index dưới đây khớp migration:

| Index | Cột | Ràng buộc/filter |
|---|---|---|
| IX_ServicePlans_Code | Code | Unique toàn lịch sử |
| IX_SubscriptionOrders_OrderCode | OrderCode | Unique toàn lịch sử |
| IX_SubscriptionOrders_PaymentLinkId | PaymentLinkId | Unique khi khác NULL; cho phép nhiều NULL |
| IX_SubscriptionOrders_TeacherId_RequestId | TeacherId, RequestId | Unique toàn lịch sử |
| IX_SubscriptionOrders_ServicePlanId | ServicePlanId | Index FK |
| IX_SubscriptionOrders_Status_LastCheckedAt | Status, LastCheckedAt | Đối soát |
| IX_SubscriptionPayments_Reference | Reference | Unique toàn lịch sử |
| IX_SubscriptionPayments_SubscriptionOrderId | SubscriptionOrderId | Index FK |
| IX_TeacherSubscriptions_SubscriptionOrderId | SubscriptionOrderId | Unique toàn lịch sử |
| IX_TeacherSubscriptions_TeacherId_EndsAt | TeacherId, EndsAt | WHERE IsDeleted = false |

Unique thanh toán **không lọc IsDeleted**, để xóa mềm không cho tái dùng mã giao dịch hoặc cấp lại cùng đơn. Đây là ngoại lệ có chủ đích của quy ước partial unique index tại mục 2.3.

Sequence PostgreSQL `SubscriptionOrderCodes`: bigint, bắt đầu 1000000000, tăng 1, tối đa 9007199254740991, không cycle. Repository lấy nextval khi tạo đơn; OrderCode không có default nextval trên cột.

## 22.7 Ảnh hưởng tới dữ liệu và nghiệp vụ hiện có

- TeacherProfiles.IsVip giữ nguyên schema; quyền AI dùng TeacherSubscriptions còn hiệu lực, không dùng cờ này.
- TuitionInvoices/TuitionPayments giữ luồng học phí VietQR, xác nhận thủ công giữa học sinh và giáo viên.
- AIRequests/AIUsageLimits giữ nguyên schema; chưa triển khai đếm lượt hoặc hạn mức lưu trữ.
- Migration chỉ tạo schema; ServicePlanSeeder bổ sung catalog. Không tạo đơn, giao dịch hoặc kỳ trả phí giả cho giáo viên hiện có.
- Transaction Read Committed + khóa TeacherProfiles FOR UPDATE tuần tự hóa việc ghi đơn/cấp kỳ theo giáo viên. Giao dịch và kỳ sử dụng được commit cùng nhau; unique index bảo vệ việc cấp trùng.

Chi tiết API và vận hành: [SUBSCRIPTIONS.md](SUBSCRIPTIONS.md).

## Essay grading schema reconciliation (2026-10-04)

Rubrics are stored on `AssignmentQuestions.Rubric`, not `Assignments.Rubric` (MoveRubricToAssignmentQuestion/RemoveRubricFromAssignmentsTable migrations). Import review stores them on `ExamImportQuestionCorrections.Rubric`. Dispatch normalizes scope from the containing entities; it does not repair historical JSON.

`AssignmentAttempts.GradesPublishedAt` is introduced by `20261002173131_AddAttemptGradesPublishedAt`; deploy must apply this migration. `20261123134416_BackfillGradesPublishedAtForReleasedAttempts` is data-only (no schema change): it stamps `GradesPublishedAt` on Graded attempts of assignments past their deadline, because `GradesPublishedAt` is now the only student-visibility gate. AI fields on StudentAnswers have earlier migrations. The text/OCR correction adds no columns, tables or seed data and requires no seed-version bump.

Existing `AnswerText` preserves authored content; non-deleted StudentAnswerAttachments preserve source images. Grading combines real text with image OCR and ignores the legacy missing-answer placeholder. `AiFeedbackJson` stores the latest suggestion, not all prior batch/HTTP payloads. AI suggestions, teacher confirmation and grade publication are separate. See [essay grading contract](ESSAY_GRADING_RUBRIC_FRONTEND_BACKEND_CONTRACT.md).

## Model/snapshot reconciliation (2026-10-04)

`20261004160159_AddTeacherReferenceToAssignmentQuestion` is generated with `dotnet ef migrations add` after reconciling the baseline snapshot with previously committed rubric, AI grading and vector migrations. It adds `AssignmentQuestions.TeacherReferenceJson` and creates `IX_AttemptAnswerAnnotations_AttachmentId`; it must not recreate existing columns/tables or drop rubric data. The index supports the Restrict FK from annotations to attachments. Domain embeddings use float arrays mapped to the unchanged vector(1024) PostgreSQL column. Required dependents AIRequests, ClassNotes, ClassTodos, ClassSettings and ChatOutbox inherit visibility from their soft-deleted parent via matching query filters; IgnoreQueryFilters remains available for maintenance. Seed data and seed version do not change.

## Tuition per-session pricing and review cycles — 2026-10-11

This section supersedes the monthly-price billing rules in §7 for classes that explicitly enable `ClassSettings.TuitionPerSessionPricing`. Existing classes remain on their legacy pricing until the teacher saves the new configuration. `TuitionEffectiveFrom` records the start of the Vietnam-local activation day; earlier sessions and existing invoices are not rebilled. No seed data or seed version changes.

- `Classes.FeeAmount` is the price of one session after activation. `FeeType=PerSession` collects after N sessions per student; `Monthly` collects completed sessions at the end of each calendar month; `Free` has no unpublished bills.
- `ClassStudents.TuitionStartDate`/`TuitionEndDate` are optional date-only billing boundaries. Fallback start is JoinedAt's Vietnam date; fallback end for Left/Removed is UpdatedAt's Vietnam date. Include both boundary dates. Absence remains billable; cancelled or unfinished sessions are excluded.
- `TuitionInvoices.Status`: Draft (estimate), Review (48-hour teacher check), Unpaid (issued), Pending (transfer awaiting confirmation), Paid (settled). ReviewDeadline is set when the system observes the complete N-session cycle. Editing the price does not extend it; changing session composition/N restarts it. Monthly and final partial cycles issue at closure. DueDate is seven days after publication.
- The next unpublished cycle accumulates while the preceding cycle is under review or unpaid. Only unpublished invoices are recalculated. Published session snapshots prevent double billing when N changes.
- `TuitionInvoiceSessions`: PK (InvoiceId, SessionId), StartDateTime and UnitAmount. It is a dependent snapshot; cascade from its owning invoice is an explicit exception to §19.1. No FK to ClassSessions preserves history when schedules change.
- Published `Amount` remains the original amount. Optional `AdjustedAmount` is the amount payable after an allowed late-enrollment correction. Paid and Pending invoices cannot be corrected; students enrolled from the first class day cannot adjust published invoices. A correction resulting in zero payable is settled without a payment.
- `TuitionDateChanges` stores actor, time, reason, old/new start/end dates and JSON with invoice amounts and session IDs before/after. This immutable audit history has independent UUID references. Saving requires the fingerprint returned by preview; stale previews return 409.
- No credit balance, refunds or carry-forward are implemented. Former students retain access to settle their own existing debt. Students cannot approve payments or collect cash.
- `TuitionBillingWorker` calls Application reconciliation once per minute. Class row locks and transactions serialize configuration, billing/date correction and payment mutations. Multiple workers may safely retry conflicts.

Migration `20261011134811_AddPerStudentTuitionReviewCycles` was generated with EF CLI. It adds nullable invoice metadata/date fields, the explicit pricing flag and the two tables above; it does not rewrite old monetary data. Down removes the new history/detail tables, so rollback after real use loses this new metadata. Apply as a normal schema upgrade, not by resetting an existing database.

## STEM Visual review schema (2026-10-14)

Applied migrations: `20261013141444_AddStemVisualReviewIntegration`,
`20261013142014_AddStemVisualOptionalRemoval`, `20261013153911_CompleteStemVisualFrontendContract`.

| Table | Key and relationships | Stored fields |
|---|---|---|
| ReviewQuestionIdentity | PK QuestionId; FK AssignmentJobId ? ExamImportJobs.JobId, Restrict; unique (AssignmentJobId, SourceSequence) | SourceSequence, GenerationHash varchar(64), CurrentVersion, NextVisualVersion, VisualId, nullable ApprovedOperationId, ConcurrencyToken UUID |
| ReviewQuestionRevision | PK (QuestionId, QuestionVersion); FK QuestionId ? ReviewQuestionIdentity.QuestionId, Restrict | RawQuestionJson, SnapshotJson, SnapshotHash varchar(64), HashProfile varchar(100), SnapshotRefJson, VerificationStatus, nullable EditedByUserId, CreatedAt timestamptz |
| VisualOperation | PK OperationId; FK (QuestionId, QuestionVersion) ? ReviewQuestionRevision, Restrict | VisualJobId, AssignmentJobId, SourceSequence, SnapshotHash, HashProfile, VisualId, VisualVersion, IdempotencyKey varchar(200), RequestHash, Policy, ConfigurationJson, nullable CancelledAt, Status, nullable Necessity, DeadlineAt, nullable TerminalHash/TerminalJson, ConcurrencyToken UUID |
| VisualCandidate | PK/FK OperationId ? VisualOperation.OperationId, Restrict | ManifestJson, ManifestRefJson, OutputRefJson, Status, nullable ApprovedByUserId/ApprovedAt, RemovedByUserId/RemovedAt, RejectedByUserId/RejectedAt |

VisualOperation has unique indexes on VisualJobId, IdempotencyKey and (VisualId, VisualVersion),
and an index on (QuestionId, QuestionVersion). JSON payload fields are stored as text.
Identity and operation concurrency tokens protect concurrent edits and transitions.
These records retain immutable review history and do not inherit soft-delete/audit bases.
Review identity exists before an AssignmentQuestion is created at publication.
ApprovedOperationId is an application-managed selection pointer, not a database FK.

AssignmentQuestions adds nullable PublishedQuestionVersion (integer), PublishedSnapshotHash (text),
and PublishedVisualOperationId (UUID). Publication validates their exact revision/artifact binding;
PublishedVisualOperationId is an application-managed pointer, not a database FK.

Persisted/wire visual statuses are centralized in Domain/Enums/StemVisualStatus.cs:
PENDING, PROCESSING, REVIEW_REQUIRED, FAILED, NOT_REQUIRED, DISABLED, UNSUPPORTED,
BLOCKED_BY_QUESTION, STALE, APPROVED, REMOVED and REJECTED. Existing wire values remain unchanged.
No catalog or demo seed data is added or changed; existing seeders and SeedConstants.CurrentVersion remain unchanged.

## Thẻ kiến thức câu hỏi (2026-11-01)

Migration `20261029064808_AddQuestionCurriculumTags` thêm các cột thẻ ở mục 9.3, 9.9 và 9.10, cộng `ExamImportJobs.TextbookSeriesId`, `QuestionPlanJson`, `TaggingWarning`. Khóa ngoại Restrict, không cascade. Migration `20261030175812_AddCurriculumRequirementLevel` thêm `CurriculumNodes.RequirementLevel` varchar(20) null.

`RequirementLevel` mô tả mức của yêu cầu cần đạt trên nút kiến thức: `Recognize`, `Understand`, `Apply`, `ApplyHigh`. Nó không thay thế `AssignmentQuestions.CognitiveLevel`. `ApplyHigh` chỉ có trên nút chương trình.

`CurriculumSeeder` đọc JSON trong `Seeders/Curriculum/data` và cập nhật `Requirement` cùng `RequirementLevel` của nút đã có. Giá trị mức không thuộc bốn chuỗi trên được lưu null.
