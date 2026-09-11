# Hướng dẫn FE tích hợp Backend Anti-Cheat Level 1

Tài liệu đối chiếu implementation BE ngày 11/09/2026. Đây là hướng dẫn phát triển FE; browser listeners/UI chưa được triển khai trong task BE. Chi tiết kiến trúc: [ANTI_CHEAT_LEVEL_1.md](ANTI_CHEAT_LEVEL_1.md).

## 1. Phân công FE và BE

- FE phát hiện event, nhóm các event cùng hành động, gửi request và hiển thị trạng thái server trả về.
- BE kiểm tra Student/ownership/deadline, dedup, quyết định count, tự nộp và chấm hoặc chờ chấm.
- FE không tự cộng count, reset count, đặt reason hay tuyên bố đã auto-submit khi chưa có xác nhận.
- AttemptId là ID phiên làm bài hiện có. Không cần tạo ExamSession mới.
- Anti-Cheat áp dụng cho attempt active, không có cờ cho Student tắt.

## 2. Hai UUID có vai trò khác nhau

| Giá trị | Định danh cái gì? | Khi nào tạo mới? | Khi nào giữ nguyên? |
|---|---|---|---|
| incidentId | Một hành động sinh ra một hoặc nhiều browser event | Hành động độc lập mới | Các event cùng một hành động |
| Idempotency-Key | Một HTTP request logic | Mỗi event/request mới | Retry đúng request đó |

Ví dụ một lần Alt + Tab có ba event:

| Event | incidentId | Idempotency-Key |
|---|---|---|
| WINDOW_BLUR | A | R1 |
| TAB_SWITCH | A | R2 |
| FULLSCREEN_EXIT | A | R3 |
| Retry TAB_SWITCH vì mất response | A | R2 |

A/R1/R2/R3 là ký hiệu minh họa; khi gọi API phải là UUID hợp lệ và khác UUID toàn số 0.

Không dùng cùng key cho ba event: payload khác nhau sẽ bị 409. Không tạo key mới cho retry: BE sẽ xem là request mới.

## 3. Incident dedup hoạt động chính xác thế nào?

BE tìm event **đã được tính** có cùng AttemptId và IncidentId trong 2 giây gần nhất theo thời gian xử lý server. ClientOccurredAt không quyết định cửa sổ này.

Giả sử ban đầu count = 0:

| Thời gian server | Event | Incident / Key | Kết quả |
|---|---|---|---|
| 10:00:00.000 | WINDOW_BLUR | A / R1 | Count = 1, WARNING; mở cửa sổ của A |
| 10:00:00.200 | TAB_SWITCH | A / R2 | Count vẫn 1 |
| 10:00:01.900 | FULLSCREEN_EXIT | A / R3 | Count vẫn 1; cửa sổ không kéo dài |
| 10:00:02.100 | TAB_SWITCH | A / R4 | Ngoài cửa sổ; count = 2, AUTO_SUBMITTED |

Duplicate ở 01.900 không đẩy hạn thành 03.900. Chỉ event được tính mới làm mốc. Tại đúng mốc 2 giây, cửa sổ cũ không còn hiệu lực.

**Incident khác vẫn tính riêng:** COPY_ATTEMPT incident A lúc 00.000, rồi TAB_SWITCH incident B lúc 00.100 sẽ khiến count tăng từ 0 lên 2. Không có cooldown chung gộp tất cả hành động.

FE nên có một coordinator nhóm các tín hiệu mất focus/ẩn trang/thoát fullscreen mà FE xác định thuộc cùng một hành động. Không để từng listener tự tạo incident riêng cho cùng Alt + Tab. Đồng thời không dùng một incident toàn cục cho mọi copy/paste/cut hoặc mọi sự kiện trong 2 giây.

BE không suy luận nguyên nhân thực từ browser: gán incident sai vẫn có thể khiến đếm sai. Event đến trễ vượt cửa sổ có thể thành business violation mới. Gửi event sớm, không chờ hết 2 giây mới gửi cả nhóm.

## 4. Idempotency: retry không chạy lại nghiệp vụ

BE lưu receipt theo `(AttemptId, IdempotencyKey)` với unique index, bao gồm logical response của lần xử lý đầu tiên.

Ví dụ:

1. Request R1 được xử lý thành công: count = 1, WARNING.
2. Response bị mất trên mạng.
3. FE retry R1 sau 5 giây với **nguyên body cũ**.
4. BE trả lại WARNING/count = 1 của R1; không tăng count, không tạo thêm event.

Quy tắc này không bị giới hạn bởi cửa sổ incident 2 giây. Key scoped theo attempt nghĩa là cùng key ở attempt khác là một request độc lập; FE vẫn nên tạo UUID mới.

Giữ nguyên `type`, `incidentId`, `clientOccurredAt` khi retry. Không gọi lại `new Date().toISOString()` cho body của retry. BE so sánh client timestamp theo thời điểm UTC với độ chính xác microsecond của PostgreSQL.

Cùng key nhưng khác body trả:

```json
{
  "status": 409,
  "title": "Idempotency-Key was used with a different request.",
  "code": "IDEMPOTENCY_KEY_REUSED",
  "errors": null,
  "traceId": "..."
}
```

Không tự đổi key rồi gửi lại khi gặp lỗi này. Kiểm tra việc tái sử dụng key/body của FE trước.

### Response replay có thể là lịch sử

R1 từng trả WARNING, sau đó R2 đã auto-submit bài. Retry R1 vẫn trả WARNING như cũ. Đây là bảo đảm idempotency, không có nghĩa bài đã được mở lại.

- UI đã biết terminal thì không chuyển ngược thành ACTIVE vì response cũ.
- Không giảm count đang hiển thị vì response đến trễ. Có thể giữ giá trị server lớn nhất đã nhận cho cùng attempt; không tự cộng.
- Khi có response lệch thứ tự, reconnect hoặc trạng thái không chắc chắn, GET attempt để đồng bộ trạng thái hiện tại.
- WARNING trùng không được mở nhiều modal cho cùng incident. Có thể đánh dấu incident đã hiện warning trong state FE, nhưng số lần vi phạm vẫn lấy từ BE.

## 5. API report violation

```http
POST /api/student/attempts/{attemptId}/violations
Authorization: Bearer <student-access-token>
Idempotency-Key: 6e88ba47-1e59-4d0d-9e20-8e562c711184
Content-Type: application/json
```

```json
{
  "type": "TAB_SWITCH",
  "incidentId": "cf05f919-95db-4e11-933d-e3154107d576",
  "clientOccurredAt": "2026-09-11T10:20:30+07:00"
}
```

| Field | Bắt buộc | Quy tắc |
|---|---|---|
| type | Có | Một trong 8 giá trị bên dưới, đúng chữ hoa |
| incidentId | Có | UUID khác 0 |
| clientOccurredAt | Không | ISO timestamp có timezone; có thể bỏ hoặc null |
| Idempotency-Key header | Có | UUID khác 0, giữ nguyên khi retry |

Tám type: `TAB_SWITCH`, `WINDOW_BLUR`, `FULLSCREEN_EXIT`, `COPY_ATTEMPT`, `PASTE_ATTEMPT`, `CUT_ATTEMPT`, `SCREENSHOT_ATTEMPT`, `SCREEN_RECORD_ATTEMPT`.

Không gửi `studentId`, `violationCount`, `autoSubmit`, `status`, `sessionStatus`, `submitReason`, `metadata` hay field khác. Strict JSON contract sẽ từ chối. Việc BE hỗ trợ tên screenshot/recording event không có nghĩa BE tự phát hiện những hành vi này; FE chỉ report tín hiệu thực sự có được.

### Responses HTTP 200

Lần đầu hoặc event cùng incident đã dedup:

```json
{"violationCount":1,"limit":2,"action":"WARNING","sessionStatus":"ACTIVE","submitReason":null}
```

Lần hai:

```json
{"violationCount":2,"limit":2,"action":"AUTO_SUBMITTED","sessionStatus":"AUTO_SUBMITTED","submitReason":"ANTI_CHEAT_VIOLATION"}
```

Request mới đến sau manual submit: `action = SUBMITTED`, `sessionStatus = SUBMITTED`, giữ count hiện tại và reason đã lưu. Request mới đến khi hết giờ: không cộng count, `action = AUTO_SUBMITTED`, reason `TIME_EXPIRED`. Reason của dữ liệu lịch sử có thể null.

Response không có `deduplicated`, `isCounted`, `incidentId` hoặc `attemptId`; FE giữ association với request gốc.

## 6. TypeScript và API adapter đề xuất

FE hiện có:

- `FrontEnd/src/features/submissions/api/studentAttempts.api.ts`
- `FrontEnd/src/features/submissions/types/studentAttemptApi.types.ts`
- `FrontEnd/src/features/submissions/hooks/student/useAttemptFlow.ts`

Mở rộng các module hiện có, không cần một hệ thống attempt thứ hai. Ví dụ adapter sau dùng cùng `apiClient` đang có (đoạn mẫu, chưa được thêm vào FE):

```ts
import { apiClient } from '@/services/api/apiClient'

export type ViolationType =
  | 'TAB_SWITCH' | 'WINDOW_BLUR' | 'FULLSCREEN_EXIT'
  | 'COPY_ATTEMPT' | 'PASTE_ATTEMPT' | 'CUT_ATTEMPT'
  | 'SCREENSHOT_ATTEMPT' | 'SCREEN_RECORD_ATTEMPT'

export type SessionStatus = 'ACTIVE' | 'SUBMITTED' | 'AUTO_SUBMITTED'
export type SubmitReason =
  | 'STUDENT_SUBMIT' | 'TIME_EXPIRED' | 'ANTI_CHEAT_VIOLATION'

export interface ViolationResponse {
  violationCount: number
  limit: number
  action: 'WARNING' | 'SUBMITTED' | 'AUTO_SUBMITTED'
  sessionStatus: SessionStatus
  submitReason: SubmitReason | null
}

export interface PendingViolation {
  attemptId: string
  idempotencyKey: string
  body: {
    type: ViolationType
    incidentId: string
    clientOccurredAt?: string | null
  }
}

// Gọi một lần cho mỗi event mới. Coordinator cung cấp incidentId của hành động.
export function createViolation(
  attemptId: string, type: ViolationType, incidentId: string,
): PendingViolation {
  return {
    attemptId,
    idempotencyKey: crypto.randomUUID(),
    body: { type, incidentId, clientOccurredAt: new Date().toISOString() },
  }
}

// Retry truyền lại chính PendingViolation cũ; không tạo body/key mới ở đây.
export async function reportViolation(event: PendingViolation) {
  return (await apiClient.post<ViolationResponse>(
    `/api/student/attempts/${event.attemptId}/violations`,
    event.body,
    { headers: { 'Idempotency-Key': event.idempotencyKey } },
  )).data
}
```

Pending request cần tồn tại qua khoảng retry. Nếu hỗ trợ retry sau reload, lưu đúng envelope gồm attemptId/key/body và scope theo user; xóa khi logout. Không lưu token hoặc answer trong envelope này. Chưa có queue/offline implementation trong BE task.

## 7. Auto-submit: FE cần làm gì?

Khi nhận WARNING: cập nhật count theo server, hiển thị cảnh báo một lần cho incident và cho tiếp tục làm bài.

Khi nhận SUBMITTED hoặc AUTO_SUBMITTED:

1. Khóa thao tác sửa/nộp tiếp trong UI.
2. Ngừng lên lịch autosave mới và ngừng tạo violation từ các thay đổi UI sau khi kết thúc.
3. Không gọi thêm submit API để thực hiện auto-submit; BE đã hoàn tất.
4. Đồng bộ GET attempt/result và chuyển màn hình phù hợp.
5. Nếu có essay và status = Submitted, hiển thị chờ chấm; không coi score null là 0.

BE dùng shared FinalizeAttempt cho manual, timeout, anti-cheat. Violation lần hai, count, grading, reason và thời điểm nộp được commit cùng transaction. Nếu ghi thất bại, DB không để lại count = 2 mà bài vẫn dở dang. Nếu mất response, FE phải retry cùng key để xác định kết quả.

## 8. Status và SessionStatus

| Trường hợp | status hiện có | sessionStatus | submitReason |
|---|---|---|---|
| Đang làm | InProgress | ACTIVE | null |
| Manual, cần chấm tự luận | Submitted | SUBMITTED | STUDENT_SUBMIT |
| Manual, đã tự chấm | Graded | SUBMITTED | STUDENT_SUBMIT |
| Anti-cheat, cần chấm tự luận | Submitted | AUTO_SUBMITTED | ANTI_CHEAT_VIOLATION |
| Anti-cheat, đã tự chấm | Graded | AUTO_SUBMITTED | ANTI_CHEAT_VIOLATION |
| Hết giờ | Submitted hoặc Expired | AUTO_SUBMITTED | TIME_EXPIRED |

Giữ type status hiện có của FE; thêm sessionStatus riêng. Không thêm AUTO_SUBMITTED vào enum AttemptStatus. Dữ liệu cũ chưa có reason được trả null; không suy đoán reason.

## 9. Manual submit và Auto-submit đồng thời

BE khóa row attempt bằng PostgreSQL FOR UPDATE trong transaction trước khi đọc trạng thái/answers để chấm. Request còn lại chờ đến khi transaction đầu kết thúc.

- Anti-cheat thắng: manual submit sau trả kết quả đã nộp do ANTI_CHEAT_VIOLATION.
- Manual thắng: report sau không tăng count, không đổi reason từ STUDENT_SUBMIT thành ANTI_CHEAT_VIOLATION.

“Thắng” là thắng khóa DB, không nhất thiết request FE gửi trước. FE không suy ra reason từ nút vừa bấm. Luôn dùng response/GET mới nhất. Các bài kiểm tra tranh chấp này đã pass trên PostgreSQL thật và xác nhận chỉ gọi chấm một lần.

## 10. Autosave và Auto-submit đồng thời

Autosave dùng cùng khóa attempt:

- Autosave commit trước: answer đó có trong kết quả cuối.
- Finalize commit trước: autosave sau bị từ chối; không thay đổi bài đã nộp.

BE chỉ có thể sử dụng answers đã lưu thành công. Chữ đang gõ chỉ ở bộ nhớ FE hoặc request chưa commit không được bảo đảm nằm trong bài auto-submit. FE cần autosave thường xuyên, hiển thị trạng thái đang lưu/lỗi lưu; không trì hoãn report violation để chờ người dùng hoàn thiện câu trả lời.

Manual submit có thể chờ autosave đang chạy hoàn tất theo luồng UI hiện tại. Khi một autosave bị lỗi terminal, GET attempt để đồng bộ; không retry vô hạn hoặc báo “đã lưu” khi thực tế bị từ chối.

## 11. Start, reload và timer

| API hiện có | Công dụng |
|---|---|
| POST /api/student/exams/{examId}/attempts | Tạo hoặc resume; chống concurrent start |
| GET /api/student/attempts/{attemptId} | Trạng thái hiện tại, questions, savedAnswers |
| PUT /api/student/attempts/{attemptId}/answers/{questionId} | Autosave |
| POST /api/student/attempts/{attemptId}/submit | Manual submit, body không có reason/status |
| GET /api/student/attempts/{attemptId}/result | Kết quả hoặc chờ chấm |

Thêm vào các type start/read/result hiện có:

```ts
violationCount: number
sessionStatus: SessionStatus
submitReason: SubmitReason | null
```

Lưu ý contract BE cho `durationMinutes` là `number | null`; type FE hiện đang khai báo number nên cần đối chiếu khi tích hợp.

Start response có attemptId, examId, examName, startedAt, expiresAt, durationMinutes, status và ba field Anti-Cheat; **không có answers**. Sau start/resume, GET attempt để lấy `savedAnswers` và questions.

Khi reload:

1. Nếu biết attemptId, GET attempt; nếu đi qua start thì dùng attemptId BE trả về.
2. Restore count, savedAnswers, startedAt và expiresAt từ BE.
3. Chỉ bật chế độ làm bài/listeners khi phiên ACTIVE; terminal thì hiển thị đã nộp/chờ chấm/kết quả.
4. Timer hiển thị tính từ expiresAt; không lấy thời điểm reload cộng durationMinutes.
5. Đồng hồ client chỉ phục vụ hiển thị. Deadline quyết định bởi BE; contract hiện chưa có serverNow.

Reload không tạo lượt mới hay reset count. Start sau completed trả 409 ATTEMPT_ALREADY_COMPLETED theo business rule hiện tại; GET attempt/result thay vì lặp start. Anti-cheat không thêm heartbeat hay background scheduler: timeout được xử lý trên các request liên quan khi BE nhận chúng.

## 12. Lỗi và retry

| HTTP / code | Ý nghĩa | FE xử lý |
|---|---|---|
| 400 INVALID_VIOLATION_ID | Thiếu/UUID toàn 0 | Sửa tạo incident/key; không retry nguyên lỗi |
| 400 INVALID_VIOLATION_TYPE | Type không thuộc danh sách | Sửa mapping |
| 400 INVALID_EXAM | Assignment không hợp lệ để report | Đọc lại trạng thái, dừng luồng lỗi |
| 400 binding/validation | JSON, UUID/date sai hoặc field thừa | Sửa payload |
| 401 | Chưa/không còn authenticated | Dùng auth refresh hiện có; retry giữ key/body nếu phù hợp |
| 403 | Không phải Student hoặc attempt người khác | Dừng thao tác; không đổi studentId để thử lại |
| 404 | Attempt không có/đã xóa | Dừng luồng attempt, điều hướng phù hợp |
| 409 IDEMPOTENCY_KEY_REUSED | Key trùng, body khác | Sửa lỗi quản lý request; không tự đổi key |
| 409 ConcurrentUpdate | Xung đột cập nhật | Đồng bộ/retry có giới hạn, cùng key/body |
| Timeout/network/5xx | Chưa biết thao tác đã commit hay chưa | Giữ envelope, retry có backoff/giới hạn; GET để đồng bộ |
| Autosave 400 ATTEMPT_SUBMITTED / ATTEMPT_EXPIRED | Không được lưu tiếp | Khóa sửa, GET attempt/result |

Application errors có `{status,title,code,errors,traceId}`. Lỗi JSON/model binding có thể là ASP.NET validation problem với `status/title/errors/traceId` mà không có `code`. Authorization middleware cũng không bảo đảm body giống Application errors. FE phải phân loại theo HTTP status trước, đọc code nếu có.

Không coi network error là “không có violation”. Không cho UI terminal trở lại làm bài chỉ vì request khác trả WARNING cũ. Hủy request phía FE cũng không bảo đảm BE đã hủy transaction.

## 13. Kết quả test và hai lỗi kết nối đã sửa

Cập nhật ngày 11/09/2026: đã chạy lại trên PostgreSQL hiện có của dự án tại localhost:5434.

- Toàn suite: **742/742 pass, 0 fail, 0 skip**.
- Anti-Cheat: **39/39 pass**, gồm **20 PostgreSQL integration tests**.
- Build thành công. Migration Anti-Cheat đã chạy trên database anticheat_test trong cùng instance 5434.

Hai lỗi trước thuộc E2EClassVerificationTests và E2EClassSettingsVerificationTests: credentials hard-code không khớp, gây PostgreSQL 28P01. Đã sửa tests để đọc connection của dự án qua LocalIntegrationSettings; cả hai test hiện pass. Không đổi mật khẩu PostgreSQL.

Không cần thêm container hay port test. Anti-Cheat dùng host/port/credentials hiện có nhưng database anticheat_test riêng, tránh trộn dữ liệu thử nghiệm vào TuteClassDb. Classes E2E dùng connection ứng dụng và API hiện có. Các biến môi trường ANTICHEAT_TEST_CONNECTION, CLASSES_E2E_CONNECTION và CLASSES_E2E_API_URL chỉ là override khi cần.

Chạy lại từ Backend:

```powershell
dotnet test TuteClass.sln --filter 'FullyQualifiedName~AntiCheat'
dotnet test TuteClass.sln
```

## 14. Checklist nghiệm thu FE

- Một Alt + Tab, nhiều event cùng incident nhưng key khác -> count chỉ tăng một lần trong cửa sổ.
- Copy rồi chuyển tab là hai hành động độc lập -> incident khác, count có thể lên 2 ngay.
- Mất response rồi retry -> giữ key và nguyên body, không cộng thêm violation.
- WARNING trùng/đến trễ không mở nhiều modal và không mở lại phiên terminal.
- Lần hai BE trả AUTO_SUBMITTED -> UI khóa sửa, không gọi submit thêm.
- Essay auto-submit -> chờ chấm, không hiển thị null score thành 0.
- Manual/auto tranh chấp -> hiển thị reason BE quyết định.
- Autosave bị từ chối sau submit -> không hiện “đã lưu”.
- Reload giữ answers/count/deadline; không bật listener trên màn hình đã nộp.
- Nhận 400/401/403/409 hoặc offline -> xử lý đúng bảng lỗi; không reset count.
- Cùng key nhưng sửa timestamp/type/incident -> xử lý 409 là lỗi contract.
- Hai tab hoặc response đảo thứ tự -> đồng bộ GET, không hạ terminal xuống ACTIVE.

BE chưa có push/realtime thông báo attempt đã kết thúc sang các tab khác; FE đồng bộ qua các request hiện có khi cần. Backend vẫn từ chối ghi sau khi terminal dù một tab còn hiển thị giao diện cũ.
