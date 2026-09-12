# Anti-Cheat — Ghi nhận, cảnh báo và báo cáo Teacher

Ngày cập nhật: 2026-09-13. Chính sách này thay thế rule tự nộp sau hai lỗi.

## Hành vi

- Student tiếp tục làm bài sau lỗi thứ 1, 2, 3 và các lỗi tiếp theo.
- Một hành động sinh nhiều event cùng incident chỉ tính một lỗi.
- Hai lần chuyển tab độc lập tính hai lỗi, dù cùng loại.
- Student thấy tổng lỗi và cảnh báo cho mỗi lỗi mới được BE xác nhận.
- Teacher thấy tổng, thống kê theo loại đại diện và lịch sử event.
- Không tự trừ điểm, khóa bài hoặc nộp bài vì vi phạm. Manual submit/timeout vẫn giữ workflow chấm bài.

## Files Changed

Trong module Assignments hiện có:

- Application: AssignmentService.AntiCheat.cs, AssignmentService.AntiCheatReport.cs, IAssignmentService.cs.
- Models: AntiCheatDtos.cs, TeacherAntiCheatDtos.cs.
- Repository: IAssignmentRepository.cs, AssignmentRepository.cs.
- API: AssignmentsController.cs; endpoint Student tiếp tục dùng StudentExamsController hiện có.
- Domain: ExamViolation.cs.
- Infrastructure: ExamViolationConfiguration.cs, migration và model snapshot.
- Tests: AntiCheatPostgresTests.cs.

Không tạo ExamSession, controller/service/repository độc lập cho Anti-Cheat.

## Database Changes / Migration

Migration: 20260912171928_AddViolationIncidentReporting.

ExamViolations bổ sung:

| Field | Ý nghĩa |
| --- | --- |
| CountedViolationId, nullable UUID | FK về bản ghi gốc của lỗi được tính; bản ghi gốc tự tham chiếu |
| RepresentativeType, nullable varchar(30) | Loại thống kê của bản ghi gốc |

Có index CountedViolationId phục vụ đọc event thành phần. Giữ unique (AttemptId, IdempotencyKey) và index cửa sổ incident hiện có.

Backfill: những bản ghi IsCounted=true cũ tự tham chiếu và lấy Type làm RepresentativeType. Không suy đoán liên kết của các raw event cũ; chúng vẫn còn trong DB. Không sửa count, điểm, thời gian hoặc mở lại attempt đã kết thúc theo rule cũ.

Migration đã chạy trên database ứng dụng được cấu hình ở port 5434 và database anticheat_test cùng instance. Không tạo port hoặc container PostgreSQL mới; chỉ khởi động lại tuteclass-postgres có sẵn.

## AssignmentAttempt Changes

Không thêm field mới trong đợt này. Reuse ViolationCount, LastViolationAt, SubmitReason và trạng thái hiện có.

Bỏ Math.Min(count + 1, 2), bỏ nhánh FinalizeAttempt do AntiCheatViolation. Count tăng bằng server, không có ngưỡng xử phạt. Integer overflow được kiểm tra, không cho wrap số.

## ExamViolation / Incident Deduplication

1. Lấy server time sau khi giành row lock attempt.
2. Tìm bản ghi được tính cùng AttemptId/IncidentId trong 2 giây vừa qua.
3. Event cùng nhóm mất focus được gộp; event cùng loại cùng incident cũng được gộp. Các loại độc lập khác không tự gộp với nhau.
4. Event mới trong nhóm liên kết về root; không tăng count và không kéo dài cửa sổ.
5. Incident mới hoặc ID reuse ngoài cửa sổ: root mới, tăng count, cập nhật LastViolationAt.

Loại đại diện nhóm focus ưu tiên TAB_SWITCH > FULLSCREEN_EXIT > WINDOW_BLUR. Event raw Type không đổi. Ví dụ blur đến trước rồi tab đến sau: root đổi RepresentativeType thành TAB_SWITCH, tổng vẫn một. Việc cập nhật loại đại diện và lưu raw event cùng transaction.

FE reset nhóm khi quay lại trang/focus hoặc vào lại fullscreen. Vì vậy lần rời đi tiếp theo dùng incident mới.

## API Added — Teacher

Các endpoint đặt trong AssignmentsController, yêu cầu Teacher và ownership lớp:

GET /api/assignments/{assignmentId}/anti-cheat-report?page=1&pageSize=20

GET /api/assignments/{assignmentId}/attempts/{attemptId}/violations?page=1&pageSize=20

Page >= 1, pageSize từ 1 đến 100; mặc định 20.

Envelope: { items, totalCount, page, pageSize }.

Report item: attemptId, studentId, studentName, violationCount, status, startedAt, submittedAt, lastViolationAt, countsByType: [{ type, count }]. Bao gồm attempt count=0; không tạo dòng giả cho Student chưa start.

History item: id, number, type (đại diện), occurredAt (server), events: [{ id, type, occurredAt, clientOccurredAt }]. Lịch sử xếp mới nhất trước. Raw event không được dùng làm tổng lỗi. Metadata, key request và answers không được công khai trong report.

## API Contract — Student

POST /api/student/attempts/{attemptId}/violations

Header bắt buộc: Idempotency-Key là UUID khác rỗng.

Body chỉ nhận type, incidentId (UUID khác rỗng), clientOccurredAt (tùy chọn). Từ chối field ngoài contract; client không được đặt studentId/count/status/reason.

Ví dụ response lỗi mới:

    {
      "violationCount": 3,
      "limit": null,
      "action": "WARNING",
      "sessionStatus": "ACTIVE",
      "submitReason": null,
      "counted": true,
      "countedViolationId": "<uuid bản ghi gốc>"
    }

Event được gộp: counted=false, cùng countedViolationId. Khi không có lỗi được tính vì bài đã kết thúc: counted=false, countedViolationId=null, action/sessionStatus theo trạng thái terminal thật.

## Idempotency Handling

Key scoped theo attempt, có unique index. Cùng key/payload trả logical response đã lưu; khác payload trả 409 IDEMPOTENCY_KEY_REUSED. Client timestamp chuẩn hóa microsecond khi so sánh, không quyết định deadline hoặc dedup.

counted=true trong replay nghĩa là request gốc đã được tính, không có nghĩa retry tăng thêm. FE chống lặp warning bằng countedViolationId. Response cũ có thể có count nhỏ hơn count hiện tại; FE không giảm count hoặc mở lại attempt vì response cũ.

## Auto Submit Flow

Không còn Auto Submit do Anti-Cheat. TIME_EXPIRED vẫn finalize qua logic chung. Trước xử lý violation, attempt hết giờ được finalize theo TimeExpired và không tăng count.

Giữ hỗ trợ đọc reason ANTI_CHEAT_VIOLATION và SessionStatus AUTO_SUBMITTED của dữ liệu cũ; không chuyển những attempt cũ về ACTIVE.

## Manual Submit / Violation Concurrency

Các operation giữ transaction và FOR UPDATE cùng attempt. Violation thắng trước: lưu lỗi, manual submit sau đó chấm một lần. Manual submit thắng trước: violation muộn không tăng count, không ghi đè reason. Đã test cả hai thứ tự bằng hai DbContext và xác nhận request cạnh tranh thực sự chờ khóa PostgreSQL.

## Autosave / Violation Concurrency

Vi phạm không kết thúc bài nên autosave vẫn được chấp nhận trong cả hai thứ tự, nếu chưa hết giờ/nộp. Autosave và manual/timeout vẫn giữ khóa chung, không sửa answer sau terminal. FE không coi flush thành công khi vẫn còn request lưu chưa hoàn tất.

## Authorization

Student được xác định từ authenticated user; sai ownership trả 403. Teacher report kiểm tra profile/role và Class.TeacherId. Attempt chi tiết phải thuộc assignment URL; sai parent trả 404 sau kiểm tra quyền assignment. Không có API Student/Teacher sửa hoặc xóa violation trong task này.

## Reload / Resume

Reuse start/read. Count và deadline/answers không reset. FE remount container khi đổi attempt để tránh giữ draft của attempt trước; hydrate bảo vệ draft đang dirty. Pending report lưu bằng storage hiện có, retry giữ key/payload. Counter là số đã xác nhận từ BE, không cộng pending.

## Test Results

| Kiểm tra | Kết quả |
| --- | --- |
| dotnet build --no-restore | Thành công |
| dotnet test --no-restore | 746 passed, 0 failed |
| PostgreSQL AntiCheatPostgresTests | 24 passed; chạy thật trên port 5434 |
| FE npm run build | Thành công |
| FE npm test -- --maxWorkers=2 --reporter=dot | 254 passed / 49 files |
| FE npm run lint | Exit 0; một warning useCallback chưa dùng tại ScheduleGrid.tsx ngoài scope |

Có warning nullable CS8602 sẵn có tại ExamImportServiceTests.cs:1128; migration có các warning global query filter hiện có và EF tool 8.0.8 cũ hơn runtime 8.0.11. Test FE có log MathJax/jsdom hiện có nhưng không làm test fail.

Log: .tmp/be-final-tests.log, .tmp/fe-final-tests.log và .tmp/be-reporting/reporting-final.trx tại workspace. Test PostgreSQL sử dụng anticheat_test trên port 5434; không dùng EF InMemory để chứng minh row lock.

## Remaining Risks

- Nhóm incident dựa trên tín hiệu FE và cửa sổ server 2 giây; không thể chứng minh tuyệt đối hai browser event thuộc cùng thao tác. Chậm mạng ngoài cửa sổ có thể tạo lỗi riêng.
- Browser event chỉ là tín hiệu cần Teacher xem xét. Không chứng minh Student gian lận; không đảm bảo phát hiện screenshot/screen recording từ OS. Không bổ sung detector mới trong task này.
- Loại đại diện có thể được cập nhật trong 2 giây; Teacher dùng Tải lại để xem snapshot mới, chưa có realtime.
- Receipt/log tiếp tục tăng theo lượng event; không thêm retention job hoặc hệ thống chống spam trong scope này.
- Raw event lịch sử trước migration không chắc chắn nhóm được nên không tự backfill nhóm suy đoán.
- Queue pending dùng sessionStorage, không bảo đảm giữ các event chưa gửi sau khi đóng tab/trình duyệt. Chỉ dữ liệu đã commit ở BE là bền vững.
- Chưa kiểm tra tương tác trên trình duyệt thật bằng tài khoản Student/Teacher. Component/hook/API contract và database integration tests không thay thế browser E2E.
- Hai test E2E Classes cũ tự return nếu API 8080 không chạy; số pass toàn bộ suite không chứng minh hai luồng HTTP đó đã chạy.
