# TuteClass AI-Services Integration Contract

> **Mục đích tài liệu:** Cung cấp đặc tả giao tiếp, hợp đồng thông điệp (Message Contracts), cấu trúc lưu trữ Object Storage (S3) và schema JSON artifact chi tiết giữa **Backend (.NET Core)** và **AI-Services (Python / Worker)**. Team AI-Services có thể sử dụng tài liệu này để lập trình consumer/publisher và output schema tương thích 100% với Backend.

---

## 1. Kiến trúc tổng quan (Architecture Overview)

Hệ thống tích hợp giữa Backend (.NET) và AI-Services (Python) hoạt động theo mô hình **Asynchronous Event-Driven Architecture** kết hợp **Transactional Outbox Pattern**:

```mermaid
sequenceDiagram
    autonumber
    actor Teacher as Giáo viên (Frontend)
    participant BE as Backend (.NET)
    participant S3 as Object Storage (S3 / MinIO)
    participant RMQ as RabbitMQ Broker
    participant AI as AI-Services (Python Worker)

    Teacher->>BE: POST /api/exam-imports (Tải tệp PDF/DOCX)
    BE->>S3: Upload tệp gốc (imports/{jobId}/original/source.ext)
    BE->>BE: Persist Job (UPLOADING -> QUEUED) & Save OutboxMessage
    BE->>RMQ: Publish Command (exam.import.requested.v1)
    RMQ->>AI: Consume ExamImportAiCommand
    
    loop Xử lý qua từng Stage
        AI->>RMQ: Publish Event (exam.import.progressed.v1)
        RMQ->>BE: Update Job Progress & Stage in DB
    end

    alt Xử lý thành công
        AI->>S3: Upload preview.pdf (imports/{jobId}/preview.pdf)
        AI->>S3: Upload result.json (imports/{jobId}/result.json)
        AI->>RMQ: Publish Event (exam.import.completed.v1)
        RMQ->>BE: Update Job (Status = REVIEW_REQUIRED)
    else Xử lý thất bại
        AI->>RMQ: Publish Event (exam.import.failed.v1)
        RMQ->>BE: Update Job (Status = FAILED, ErrorCode, ErrorMessage)
    end
```

---

## 2. Cấu hình RabbitMQ Topology

### Planned Contract: Persisted Draft and Canonical Question Identity

**Trạng thái: đã triển khai một phần (review code ngày 2026-10-02).** Backend đã có `PUT /api/exam-imports/{jobId}/draft`, lưu assignment/questions thật và trả mapping ID. Luồng giữ nguyên ID từ Save đến Publish chưa hoàn chỉnh. Đánh giá này dựa trên code, chưa xác minh bằng runtime/persistence tests. Không tự thêm các field version vào worker contract đang chạy trước khi hai service thống nhất phiên bản và triển khai hỗ trợ.

Giới hạn triển khai hiện tại:

- Save yêu cầu Teacher JWT và quyền sở hữu job, lưu trong transaction, không gửi thông báo phát hành. ID câu hỏi assignment hiện được lấy từ ID import nên `sourceQuestionId` và `questionId` thường bằng nhau.
- Cập nhật 2026-10-03: Publish load draft có tracking và giữ ID câu hỏi/options hiện có. Nếu review khác snapshot đã Save, trả `409 DRAFT_REQUIRES_SAVE`. Legacy direct Publish chưa Save vẫn được hỗ trợ; nhánh này ingest trước khi commit assignment, chưa bảo đảm persist-before-ingest.
- Save/Publish bảo toàn rubric assignment không rỗng; rubric import chỉ khởi tạo khi rubric assignment rỗng. Options được match theo ID và soft-delete khi xóa/chuyển sang ESSAY; persistence relational vẫn cần kiểm chứng.
- `contentVersion` có trong response Save nhưng luôn là `1`; chưa được lưu/tăng theo nội dung và chưa có trong command/completion rubric. Backend chưa kiểm tra freshness trước khi ghi rubric AI.
- Completion theo `jobId` cập nhật corrections và khởi tạo rubric assignment liên kết nếu đang rỗng. Completion theo assignment vẫn ghi theo ID mà chưa kiểm tra version; cả hai scope chưa có freshness guard đầy đủ.
- Publish hiện ingest mọi rubric không rỗng với `isOfficial=true`. Cần thống nhất Publish có xác nhận toàn bộ rubric hay chỉ ingest rubric đã official; không coi hành vi này là bằng chứng giáo viên đã xác nhận từng rubric.

Các bảng và quy tắc tiếp theo là **contract mục tiêu**. Với tích hợp hiện tại, giữ scope và ID của command nhận được, echo theo schema đang có; không coi response `contentVersion=1` là bảo đảm chống kết quả cũ.

Bằng chứng và tiêu chí sửa được ghi tại [Verified Evidence and Fix Acceptance Criteria](ESSAY_GRADING_RUBRIC_FRONTEND_BACKEND_CONTRACT.md#verified-evidence-and-fix-acceptance-criteria). Ngày 2026-10-03 build thành công và 61 service tests liên quan pass, gồm regression Save/Publish giữ ID và rubric giáo viên. Đây không phải bằng chứng relational persistence/concurrency đã nghiệm thu. Version vẫn bằng 1; freshness/invalidation và chính sách official còn cần hoàn thiện.

Điều kiện nghiệm thu tích hợp BE/AI trước khi sử dụng luồng mục tiêu:

- Capture request ingest sau Save/Publish và đối chiếu từng canonical question ID với câu hỏi đã persist; ID phải giữ nguyên qua publish.
- Thống nhất schema/version rollout trước khi thêm `contentVersion` vào command/completion. Queue với version cũ, sửa câu hỏi, rồi trả completion cũ: backend không ghi đè bản mới.
- Kiểm tra completion theo import đến sau Save: backend resolve mapping từ dữ liệu lưu, không suy đoán từ order/text. Kết quả chỉ được chuyển sang draft nếu chứng minh còn fresh.
- Kiểm tra retry/duplicate events và ingest failure: không áp dụng trùng, không commit publication notification khi publish thất bại. AI ingestion và database không cùng transaction; chính sách retry/upsert hoặc xử lý artifact đã ingest khi DB commit thất bại cần được đặc tả riêng.
- Chốt chính sách official rubric trước khi sửa ingestion: Publish xác nhận toàn bộ qua hành động rõ ràng của giáo viên, hoặc chỉ ingest rubric đã xác nhận. Không tự mặc định một chính sách chưa thống nhất.

Luồng mục tiêu: `Upload -> Processing -> Review -> Save draft -> Generate/edit rubric -> Publish`. Save tạo/cập nhật `Assignment` có status `Draft` và các câu hỏi thật trong CSDL. Publish đổi sang `Published`, giữ nguyên ID. Không bổ sung status `Saved`; frontend tự quản lý trạng thái thao tác lưu.

| Identifier | Ý nghĩa và quy tắc |
| :--- | :--- |
| `jobId` | Import job; tiếp tục dùng cho OCR, parsing và artifact trên S3. |
| `sourceQuestionId` | ID câu hỏi trong result/review; backend lưu mapping sang câu hỏi assignment, không map theo vị trí. |
| `assignmentId` | ID assignment đã lưu; dùng cho tác vụ rubric/chấm bài theo assignment. |
| `questionId` | Trong tác vụ assignment: ID `AssignmentQuestion` đã lưu, giữ nguyên khi publish. Trong tác vụ import hiện có: ID nguồn của import; phải phân biệt bằng scope của request. |
| `batchJobId` / request ID | Nhận diện một lần chạy AI; không thay thế ID assignment hoặc câu hỏi. |
| `contentVersion` | Response Save hiện trả cố định `1`; field chưa có trong schema command/completion AI. Mục tiêu là version được lưu/tăng theo từng câu hỏi và echo trong completion. |

Quy tắc phối hợp cần triển khai:

1. Backend commit draft, câu hỏi và mapping trước khi phát lệnh AI theo assignment; dùng transactional outbox cho luồng bất đồng bộ.
2. AI echo nguyên ID và version từ command; không sinh lại canonical question ID khi generate rubric, retry hoặc publish.
3. Với generation trước Save, giữ contract `jobId` hiện có. Khi chuyển sang assignment, backend chịu trách nhiệm map source ID và chuẩn hóa reference trong rubric; AI không tự suy đoán mapping.
4. Backend tăng `contentVersion` khi nội dung, điểm tối đa, gợi ý lời giải hoặc context AI thay đổi. Completion chỉ được áp dụng nếu câu hỏi còn tồn tại và version khớp. Kết quả cũ không ghi đè rubric mới; ID ổn định không tự giải quyết vấn đề này.
5. Backend xử lý completion trùng theo event/request identity. Khi retry cùng request, worker giữ nguyên identity và input version theo contract đã thống nhất.
6. Draft đã lưu không đồng nghĩa rubric official. Save không tự ingest knowledge base; chỉ ingest theo luồng xác nhận official/phát hành hiện hành.
7. Nếu ingest official thất bại lúc publish, assignment vẫn là draft đã lưu. Cần retry ingestion idempotent theo canonical question ID và version; thao tác CSDL và AI ingestion không phải một transaction chung.
8. Trong giai đoạn chuyển đổi, completion theo import phải được map và kiểm tra freshness trước khi áp dụng vào assignment. Không chạy đồng thời hai scope cho cùng câu hỏi nếu backend chưa có cơ chế này.

Không thay đổi schema `ExamImportAiCommand`, routing key hay S3 key của import chỉ để thêm thao tác Save. Versioning của rubric command/completion và cơ chế freshness cho job import phải được thống nhất riêng trước rollout.

API Save hiện có, response mapping và các yêu cầu còn thiếu được mô tả tại [frontend/backend draft contract](ESSAY_GRADING_RUBRIC_FRONTEND_BACKEND_CONTRACT.md#planned-contract-persist-exam-draft-before-publish).

### 2.1. Exchanges

| Tên Exchange | Type | Mục đích |
| :--- | :---: | :--- |
| `tuteclass.ai.commands` | `direct` / `topic` | Backend gửi lệnh xử lý sang AI-Services. |
| `tuteclass.ai.events` | `topic` | AI-Services bắn các sự kiện (Progress, Completed, Failed) về Backend. |
| `tuteclass.ai.retry` | `topic` | Xử lý retry khi có lỗi tạm thời. |
| `tuteclass.ai.dead-letter` | `topic` | Lưu trữ message lỗi vĩnh viễn (poison messages). |

### 2.2. Routing Keys & Queues

| Hướng dữ liệu | Routing Key | Tên Queue mặc định | Payload Contract |
| :--- | :--- | :--- | :--- |
| **BE $\rightarrow$ AI** | `exam.import.requested.v1` | `ai.exam-import.commands.v1` (hoặc do AI worker bind) | `ExamImportAiCommand` |
| **AI $\rightarrow$ BE** | `exam.import.progressed.v1` | `backend.exam-import.events.v1` | `ExamImportProgressEvent` |
| **AI $\rightarrow$ BE** | `exam.import.completed.v1` | `backend.exam-import.events.v1` | `ExamImportCompletedEvent` |
| **AI $\rightarrow$ BE** | `exam.import.failed.v1` | `backend.exam-import.events.v1` | `ExamImportFailedEvent` |

> **Lưu ý:** Backend consumer bind queue `backend.exam-import.events.v1` tới exchange `tuteclass.ai.events` với routing key pattern: **`exam.import.*.v1`**.

### 2.3. Retry & Dead-Letter Queue Hints

Backend consumer hiện khai báo retry/dead-letter topology cho event queue:

- Retry exchange: `tuteclass.ai.retry`
- Dead-letter exchange: `tuteclass.ai.dead-letter`
- Retry queue mặc định: `backend.exam-import.events.retry.v1`
- Dead-letter queue mặc định: `backend.exam-import.dead-letter.v1`

Gợi ý cấu hình queue:

| Queue | Gợi ý arguments | Mục đích |
| :--- | :--- | :--- |
| Main event queue | Bind `tuteclass.ai.events` với `exam.import.*.v1` | Backend nhận event từ AI. |
| Retry queue | `x-message-ttl = RABBITMQ_RETRY_DELAY_MS`, `x-dead-letter-exchange = tuteclass.ai.events` | Delay rồi route message về event exchange để xử lý lại. |
| Dead-letter queue | Bind `tuteclass.ai.dead-letter` với `exam.import.*.v1` | Giữ poison message sau khi hết retry hoặc lỗi không retry được. |

Backend thêm header `x-retry-count` khi publish sang retry exchange và `x-dead-letter-reason` khi chuyển sang dead-letter.

---

## Teacher reference extraction và lời giải đã duyệt (2026-10-04)

Backend đã tích hợp HTTP nội bộ `POST /api/v1/essay-grading/extract-teacher-reference`.
Luồng public, request/response, phiên bản và quy tắc retry được mô tả tại
[contract essay grading](ESSAY_GRADING_RUBRIC_FRONTEND_BACKEND_CONTRACT.md#backend-teacher-reference-integration-2026-10-04).
Frontend gọi Backend bằng Teacher JWT; Backend kiểm tra quyền assignment/câu hỏi
và chỉ gửi object key do server quản lý. `ObjectStorage:BucketName` phải trùng bucket
AI đọc. OCR dùng timeout HTTP AI hiện có, mặc định 300 giây.

`ready` chưa phải lời giải đã duyệt; `reviewRequired` có `rawSolution = null` và giữ
kết quả từng tệp cho giáo viên sửa. Backend lưu `approvedSolution` riêng với rubric,
tăng version và vô hiệu hóa OCR/lời giải khi thay nguồn, dùng compare-and-swap để
chặn response cũ. Tạo/tạo lại đơn lẻ đọc lời giải đã duyệt từ DB; payload
`rubric.generate.batch` gửi `rawSolution` và `currentRubric` trên từng question,
với `existingSolutionKey`/`teacherFeedback` null khi public batch không có đầu vào đó.
`existingSolutionKey` là text fallback, không phải S3 key.

Import cần Save draft trước để có canonical assignment/question cho OCR; batch
scope import vẫn dùng `jobId` và đọc reference từ assignment được liên kết.
Migration cần triển khai: `20261004160159_AddTeacherReferenceToAssignmentQuestion`.

Xem lại tệp sau reload: `GET /api/v1/teacher-reference/attachments/{attachmentId}/preview`
qua Backend với Teacher JWT. Backend kiểm tra quyền và attachment hiện hành,
trả `url`, `expiresAt`, `fileName`, `contentType`, `attachmentId`; URL ký có hiệu lực
15 phút, response `no-store`. Frontend giữ URL trong bộ nhớ, làm mới mỗi 14 phút;
không lưu URL vào `finalAnswer`. Endpoint này không cần migration mới.


## 3. Quy ước Object Storage (S3 / MinIO)

Mọi đường dẫn tệp (Object Keys) đều dùng tiền tố chuẩn: `imports/{jobId}/...`

```text
tuteclass-storage/ (Bucket Name)
│
└── imports/
    └── {jobId}/
        ├── original/
        │   └── source.pdf        (hoặc source.docx - Tệp gốc do Backend upload)
        ├── preview.pdf           (Tệp PDF xem trước do AI sinh ra & upload)
        └── result.json           (Tệp kết quả bóc tách câu hỏi do AI upload)
```

### Chi tiết Artifacts:
1. **Source File (Input):**
   - Key: `imports/{jobId}/original/source.pdf` (hoặc `source.docx`).
   - Content-Type: `application/pdf` hoặc `application/vnd.openxmlformats-officedocument.wordprocessingml.document`.
2. **Preview File (Output):**
   - Key: `imports/{jobId}/preview.pdf` (hoặc reference được truyền trong completed event).
   - Content-Type: `application/pdf`.
3. **Result JSON (Output):**
   - Key: `imports/{jobId}/result.json` (hoặc reference được truyền trong completed event).
   - Content-Type: `application/json`.

### Quyền truy cập Object Storage

Contract hiện tại truyền `bucket` + `key`, không truyền pre-signed URL. AI Worker mặc định cần có quyền đọc/ghi Object Storage bằng S3-compatible SDK credential được cấu hình ở môi trường triển khai.

- Download input: AI đọc `source.bucket` + `source.key` từ command.
- Upload output: AI ghi `preview.pdf` và `result.json` vào bucket/key rồi gửi reference về Backend trong `ExamImportCompletedEvent`.
- Nếu AI Worker chạy ở hạ tầng khác không thể dùng S3 credential chung, cần mở rộng contract sau bằng trường `presignedUrl`/`uploadUrl`; hiện Backend chưa phát các URL này trong command.

---

## 4. Message Contracts (JSON Schemas)

### 4.1. Lệnh xử lý: `ExamImportAiCommand` (BE $\rightarrow$ AI)

Được gửi khi giáo viên upload đề thi thành công.

```json
{
  "schemaVersion": 1,
  "messageId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "jobId": "9b1deb4d-3b7d-4bad-9bdd-2b0d7b3dcb6d",
  "jobType": "ai.exam.import",
  "correlationId": "00-4bf92f3577b34da6a3ce929d0e0e4736-00f067aa0ba902b7-01",
  "requestedAt": "2026-08-27T08:30:00Z",
  "documentId": "c3d4e5f6-a7b8-9c0d-1e2f-3a4b5c6d7e8f",
  "tenantId": "00000000-0000-0000-0000-000000000000",
  "source": {
    "bucket": "tuteclass-storage",
    "key": "imports/9b1deb4d-3b7d-4bad-9bdd-2b0d7b3dcb6d/original/source.pdf",
    "etag": null,
    "contentType": "application/pdf"
  },
  "sourceType": "application/pdf",
  "originalFileName": "Toan10_GiuaKy1.pdf"
}
```

#### Bảng trường dữ liệu (Fields)

| Field | Type | Bắt buộc | Mô tả |
| :--- | :--- | :---: | :--- |
| `schemaVersion` | `integer` | **Có** | Phiên bản schema hợp đồng (Hiện tại: `1`). |
| `messageId` | `string` (UUID) | **Có** | ID định danh duy nhất của message command. |
| `jobId` | `string` (UUID) | **Có** | ID của Import Job trong hệ thống Backend. |
| `jobType` | `string` | **Có** | Luôn là `"ai.exam.import"`. |
| `correlationId` | `string` | Không | Mã trace distributed tracing để theo dõi log xuyên suốt BE và AI. |
| `requestedAt` | `string` (ISO 8601) | **Có** | Thời gian yêu cầu (UTC). |
| `documentId` | `string` (UUID) | **Có** | ID tài liệu để chống nhầm lẫn artifact giữa các job. |
| `tenantId` | `string` (UUID) | **Có** | ID tenant (mặc định Guid rỗng nếu single-tenant). |
| `source.bucket` | `string` | Không | Tên bucket chứa file gốc trong S3. |
| `source.key` | `string` | **Có** | Object key của file gốc cần tải về xử lý. |
| `source.contentType` | `string` | Không | MIME type của file (`application/pdf` hoặc `application/vnd.openxmlformats-officedocument.wordprocessingml.document`). |
| `sourceType` | `string` | **Có** | Định dạng nguồn (vd: `application/pdf`, `docx`, `pdf`). |
| `originalFileName` | `string` | **Có** | Tên tệp người dùng tải lên ban đầu. |

#### Tracing rule

Nếu `correlationId` có trong command, AI Worker **phải truyền lại nguyên vẹn** trong mọi event trả về (`Progress`, `Completed`, `Failed`). Không tự sinh giá trị mới cho cùng một job. Quy tắc này giúp trace log xuyên suốt Backend -> RabbitMQ -> Python Worker -> Backend.

---

### 4.2. Tiến trình xử lý: `ExamImportProgressEvent` (AI $\rightarrow$ BE)

Bắn định kỳ khi AI Worker hoàn thành từng giai đoạn xử lý.

- **Exchange:** `tuteclass.ai.events`
- **Routing Key:** `exam.import.progressed.v1`

```json
{
  "schemaVersion": 1,
  "eventId": "a1b2c3d4-e5f6-7a8b-9c0d-1e2f3a4b5c6d",
  "jobId": "9b1deb4d-3b7d-4bad-9bdd-2b0d7b3dcb6d",
  "documentId": "c3d4e5f6-a7b8-9c0d-1e2f-3a4b5c6d7e8f",
  "correlationId": "00-4bf92f3577b34da6a3ce929d0e0e4736-00f067aa0ba902b7-01",
  "occurredAt": "2026-08-27T08:30:15Z",
  "stage": "extracting",
  "progressPercent": 45
}
```

#### Danh sách Stages hợp lệ (`stage` enum)

Backend quy định thứ tự các stage hợp lệ như sau:

| STT | `stage` Name | Ý nghĩa hiển thị | Gợi ý % tiến độ |
| :---: | :--- | :--- | :---: |
| 1 | `downloading` | Tải tệp từ Object Storage | 5 - 10% |
| 2 | `generatingPreview` | Sinh bản xem trước PDF chuẩn | 10 - 25% |
| 3 | `extracting` | OCR & Bóc tách khối văn bản | 25 - 50% |
| 4 | `processingFormulas` | Nhận diện công thức LaTeX | 50 - 65% |
| 5 | `normalizing` | Chuẩn hóa định dạng văn bản | 65 - 75% |
| 6 | `evaluatingRisk` | Đánh giá rủi ro & chất lượng nhận diện | 75 - 80% |
| 7 | `resolvingStructure` | Gom nhóm câu hỏi, lựa chọn & đáp án | 80 - 90% |
| 8 | `validating` | Kiểm tra tính hợp lệ của đề thi | 90 - 95% |
| 9 | `savingArtifacts` | Lưu `preview.pdf` và `result.json` lên S3 | 95 - 99% |

---

### 4.3. Hoàn tất xử lý: `ExamImportCompletedEvent` (AI $\rightarrow$ BE)

Bắn khi AI đã tải đầy đủ 2 tệp `preview.pdf` và `result.json` lên S3.

- **Exchange:** `tuteclass.ai.events`
- **Routing Key:** `exam.import.completed.v1`

```json
{
  "schemaVersion": 1,
  "eventId": "b2c3d4e5-f6a7-8b9c-0d1e-2f3a4b5c6d7e",
  "jobId": "9b1deb4d-3b7d-4bad-9bdd-2b0d7b3dcb6d",
  "documentId": "c3d4e5f6-a7b8-9c0d-1e2f-3a4b5c6d7e8f",
  "correlationId": "00-4bf92f3577b34da6a3ce929d0e0e4736-00f067aa0ba902b7-01",
  "occurredAt": "2026-08-27T08:30:45Z",
  "status": "reviewRequired",
  "preview": {
    "bucket": "tuteclass-storage",
    "key": "imports/9b1deb4d-3b7d-4bad-9bdd-2b0d7b3dcb6d/preview.pdf",
    "contentType": "application/pdf"
  },
  "result": {
    "bucket": "tuteclass-storage",
    "key": "imports/9b1deb4d-3b7d-4bad-9bdd-2b0d7b3dcb6d/result.json",
    "contentType": "application/json"
  },
  "issueSummary": {
    "low": 1,
    "medium": 0,
    "high": 0,
    "critical": 0
  }
}
```

> **Yêu cầu nghiêm ngặt từ Backend:**
> - `status`: Phải là chuỗi `"reviewRequired"`.
> - `preview.key`: Phải kết thúc bằng `.pdf` và có `contentType: "application/pdf"`.
> - `result.key`: Phải kết thúc bằng `.json` và có `contentType: "application/json"`.

---

### 4.4. Xử lý thất bại: `ExamImportFailedEvent` (AI $\rightarrow$ BE)

Bắn khi file lỗi không thể đọc, hỏng cấu trúc hoặc AI gặp sự cố không thể khắc phục.

- **Exchange:** `tuteclass.ai.events`
- **Routing Key:** `exam.import.failed.v1`

```json
{
  "schemaVersion": 1,
  "eventId": "c3d4e5f6-a7b8-9c0d-1e2f-3a4b5c6d7e8f",
  "jobId": "9b1deb4d-3b7d-4bad-9bdd-2b0d7b3dcb6d",
  "documentId": "c3d4e5f6-a7b8-9c0d-1e2f-3a4b5c6d7e8f",
  "correlationId": "00-4bf92f3577b34da6a3ce929d0e0e4736-00f067aa0ba902b7-01",
  "occurredAt": "2026-08-27T08:30:20Z",
  "status": "failed",
  "errorCode": "OCR_EXTRACTION_FAILED",
  "errorMessage": "Không thể nhận diện nội dung từ tệp đề thi do chất lượng hình ảnh quá thấp.",
  "retryable": false
}
```

#### Danh sách `errorCode` tiêu chuẩn

| Error Code | Mô tả |
| :--- | :--- |
| `CORRUPTED_FILE` | Tệp tải về bị hỏng hoặc không thể mở bằng thư viện PDF/DOCX. |
| `UNSUPPORTED_FORMAT` | Định dạng nội dung không được AI hỗ trợ. |
| `EMPTY_DOCUMENT` | Tài liệu rỗng, không chứa câu hỏi nào. |
| `OCR_EXTRACTION_FAILED` | Không thể OCR văn bản từ các trang quét (scan). |
| `PARSING_STRUCTURE_FAILED` | Không thể tách câu hỏi hoặc phương án lựa chọn từ văn bản. |
| `AI_SERVICE_UNAVAILABLE` | Lỗi timeout hoặc mô hình AI nội bộ gặp sự cố (`retryable: true`). |

---

## 5. Cấu trúc file `result.json` (Artifact Schema)

Đây là schema file JSON mà AI upload lên S3 (`imports/{jobId}/result.json`). Backend sẽ đọc trực tiếp file này và parse bằng [`ExamImportResultLoader.cs`](file:///d:/%C4%90%E1%BB%93%20%C3%81n%20T%E1%BB%91t%20Nghi%E1%BB%87p/BackEnd/src/TuteClass.Application/Services/ExamImports/ExamImportResultLoader.cs).

### 5.1. Ví dụ JSON hoàn chỉnh

```json
{
  "documentId": "c3d4e5f6-a7b8-9c0d-1e2f-3a4b5c6d7e8f",
  "processingVersion": "1.0.0",
  "examName": "Đề kiểm tra giữa kỳ 1 Toán 10",
  "subject": "Toán học",
  "grade": "Grade10",
  "durationMinutes": 45,
  "totalScore": 10.0,
  "blocks": [
    {
      "blockId": "b1b1b1b1-1111-1111-1111-111111111111",
      "pageNumber": 1,
      "blockType": "question_stem",
      "text": "Câu 1: Tập hợp nào sau đây là tập rỗng?"
    }
  ],
  "questions": [
    {
      "questionId": "11111111-2222-3333-4444-555555555555",
      "orderIndex": 1,
      "questionType": "MCQ",
      "content": "Tập hợp nào sau đây là tập rỗng?",
      "score": 0.5,
      "explanation": "Phương trình $x^2 + 1 = 0$ vô nghiệm trên tập số thực $\\mathbb{R}$.",
      "answer": "A",
      "choices": [
        {
          "optionId": "aaaaaaaa-bbbb-cccc-dddd-eeeeeeeeeeee",
          "content": "$A = \\{x \\in \\mathbb{R} \\mid x^2 + 1 = 0\\}$",
          "isCorrect": true,
          "orderIndex": 1,
          "label": "A"
        },
        {
          "optionId": "bbbbbbbb-cccc-dddd-eeee-ffffffffffff",
          "content": "$B = \\{x \\in \\mathbb{R} \\mid x^2 - 2 = 0\\}$",
          "isCorrect": false,
          "orderIndex": 2,
          "label": "B"
        },
        {
          "optionId": "cccccccc-dddd-eeee-ffff-aaaaaaaaaaaa",
          "content": "$C = \\{x \\in \\mathbb{Q} \\mid x^2 - 4 = 0\\}$",
          "isCorrect": false,
          "orderIndex": 3,
          "label": "C"
        },
        {
          "optionId": "dddddddd-eeee-ffff-aaaa-bbbbbbbbbbbb",
          "content": "$D = \\{x \\in \\mathbb{N} \\mid x < 1\\}$",
          "isCorrect": false,
          "orderIndex": 4,
          "label": "D"
        }
      ],
      "reviewIssues": [
        {
          "code": "LOW_CONFIDENCE_OCR",
          "message": "Nội dung công thức có thể bị mờ trên trang gốc.",
          "severity": "warning",
          "field": "page:1"
        }
      ]
    }
  ],
  "reviewIssues": []
}
```

### 5.2. Quy tắc quan trọng khi sinh dữ liệu:

1. **`documentId`**: **BẮT BUỘC** phải khớp với `documentId` nhận được từ `ExamImportAiCommand`. Nếu sai lệch, Backend sẽ reject artifact (`IMPORT_RESULT_DOCUMENT_MISMATCH`).
2. **`questions` / `choices` ID:**
   - Khuyến khích sinh UUID cố định cho `questionId` và `optionId`.
   - Nếu AI không sinh ID (`null`), Backend sẽ tự băm deterministically dựa theo SHA256 (`jobId:question:{index}`).
3. **Xác định đáp án đúng (`isCorrect`):**
   - AI có thể set trực tiếp `isCorrect: true` trong từng choice.
   - Hoặc set `answer: "A"` ở cấp question và `label: "A"` ở cấp choice; Backend có logic tự động map `answer` với `label` tương ứng.
4. **Công thức Toán / Khoa học:**
   - Khuyến nghị biểu diễn công thức LaTeX dạng inline: `$formula$` hoặc block: `$$formula$$`.
5. **Làm tròn điểm số:**
   - AI nên làm tròn `score`, `totalScore`, và các điểm thành phần tối đa 2 chữ số thập phân trước khi ghi vào `result.json`.
   - Ví dụ: dùng `round(score, 2)` trong Python để tránh artifact như `0.30000000000000004`.

### 5.3. `questionType` hợp lệ

Backend hiện hỗ trợ chính thức:

| `questionType` | Trạng thái | Quy tắc dữ liệu |
| :--- | :--- | :--- |
| `MCQ` | Supported | Cần `choices.length >= 2`, mỗi choice có `content`, và có ít nhất 1 đáp án đúng qua `isCorrect=true` hoặc matching `answer`/`label`. |
| `ESSAY` | Supported | Không gửi `choices`; học sinh trả lời bằng text/file và chấm bằng teacher/AI essay grading. |

Các loại sau chỉ là định hướng mở rộng, **không gửi trong production hiện tại nếu chưa có migration/service support tương ứng**:

| `questionType` dự kiến | Ý nghĩa |
| :--- | :--- |
| `MSQ` hoặc `MULTI_SELECT` | Trắc nghiệm nhiều đáp án đúng. |
| `TRUE_FALSE` | Đúng/sai. |
| `FILL_IN` | Điền vào chỗ trống. |

Nếu AI không chắc loại câu hỏi, nên đặt:

- Có choices hợp lệ: `MCQ`
- Không có choices và cần chấm tự luận: `ESSAY`

### 5.4. Backend Execution Criteria cho `result.json`

| Tiêu chí | Điều kiện đạt | Khi không đạt |
| :--- | :--- | :--- |
| `documentId` match | `result.documentId == command.documentId` | Reject artifact với `IMPORT_RESULT_DOCUMENT_MISMATCH`. |
| Có câu hỏi | `questions.length > 0` | Job/review không thể tiếp tục; AI nên bắn `ExamImportFailedEvent` với `EMPTY_DOCUMENT` thay vì upload result rỗng. |
| Loại câu hỏi | Chỉ `MCQ` hoặc `ESSAY` trong production hiện tại | Câu hỏi có thể bị normalize sai hoặc bị reject trong bước review/correction. |
| MCQ choices | `choices.length >= 2`, content không rỗng | Backend/teacher review sẽ báo lỗi dữ liệu câu hỏi. |
| MCQ đáp án đúng | Ít nhất 1 choice đúng hoặc `answer` khớp `label` | Không thể chấm tự động MCQ chính xác. |
| ESSAY choices | Không có choices | Backend reject khi publish/review nếu ESSAY còn choices. |
| Điểm số | `score > 0`, tổng điểm được normalize về 10 trong review/publish flow | Backend có thể yêu cầu giáo viên normalize lại điểm trước khi publish. |

---

## 6. Python Pydantic Models (Ready-to-Use)

Team AI-Services có thể copy trực tiếp khối mã Python Pydantic dưới đây vào file `app/schemas/exam_imports.py`:

```python
from datetime import datetime
from typing import List, Optional, Dict, Any
from pydantic import BaseModel, Field
from uuid import UUID


# =================================================================
# RABBITMQ COMMAND & EVENT CONTRACTS
# =================================================================

class ObjectStorageReference(BaseModel):
    key: str
    bucket: Optional[str] = None
    etag: Optional[str] = None
    contentType: Optional[str] = None


class IssueSummary(BaseModel):
    low: int = 0
    medium: int = 0
    high: int = 0
    critical: int = 0


class ExamImportAiCommand(BaseModel):
    schemaVersion: int = 1
    messageId: UUID
    jobId: UUID
    jobType: str = "ai.exam.import"
    correlationId: Optional[str] = None
    requestedAt: datetime
    documentId: UUID
    tenantId: UUID
    source: ObjectStorageReference
    sourceType: str
    originalFileName: str


class ExamImportProgressEvent(BaseModel):
    schemaVersion: int = 1
    eventId: UUID
    jobId: UUID
    documentId: UUID
    correlationId: Optional[str] = None
    occurredAt: datetime
    stage: str
    progressPercent: Optional[int] = Field(None, ge=0, le=100)


class ExamImportCompletedEvent(BaseModel):
    schemaVersion: int = 1
    eventId: UUID
    jobId: UUID
    documentId: UUID
    correlationId: Optional[str] = None
    occurredAt: datetime
    status: str = "reviewRequired"
    preview: ObjectStorageReference
    result: ObjectStorageReference
    issueSummary: IssueSummary


class ExamImportFailedEvent(BaseModel):
    schemaVersion: int = 1
    eventId: UUID
    jobId: UUID
    documentId: UUID
    correlationId: Optional[str] = None
    occurredAt: datetime
    status: str = "failed"
    errorCode: str
    errorMessage: str
    retryable: bool = False


# =================================================================
# RESULT.JSON ARTIFACT SCHEMAS
# =================================================================

class ReviewIssue(BaseModel):
    code: Optional[str] = "unknownIssue"
    message: Optional[str] = None
    severity: str = "warning"  # "info" | "warning" | "error" | "critical"
    field: Optional[str] = None  # e.g., "page:1" or "block:<guid>"
    issueId: Optional[UUID] = None
    pageNumber: Optional[int] = None
    blockId: Optional[UUID] = None


class ParsedChoice(BaseModel):
    optionId: Optional[UUID] = None
    content: str
    isCorrect: bool = False
    orderIndex: int
    label: Optional[str] = None  # e.g., "A", "B", "C", "D"
    sourceBlockIds: Optional[List[UUID]] = None


class ParsedBlock(BaseModel):
    blockId: UUID
    pageNumber: int
    blockType: Optional[str] = None
    text: Optional[str] = None


class ParsedQuestion(BaseModel):
    questionId: Optional[UUID] = None
    orderIndex: int
    # Production-supported values: "MCQ" | "ESSAY".
    # Reserved for future expansion only: "MSQ", "MULTI_SELECT", "TRUE_FALSE", "FILL_IN".
    questionType: str = "MCQ"
    content: str
    # Round to at most 2 decimal places before writing result.json.
    score: Optional[float] = 1.0
    explanation: Optional[str] = None
    answer: Optional[str] = None  # e.g., "A"
    choices: List[ParsedChoice] = Field(default_factory=list)
    reviewIssues: Optional[List[ReviewIssue]] = Field(default_factory=list)
    sourceBlockIds: Optional[List[UUID]] = None
    metadata: Optional[Dict[str, Any]] = None


class ExamImportParsedResult(BaseModel):
    documentId: UUID
    processingVersion: str = "1.0.0"
    examName: Optional[str] = None
    subject: Optional[str] = None
    grade: Optional[str] = None
    durationMinutes: Optional[int] = 45
    totalScore: Optional[float] = 10.0
    blocks: Optional[List[ParsedBlock]] = Field(default_factory=list)
    questions: List[ParsedQuestion] = Field(default_factory=list)
    reviewIssues: Optional[List[ReviewIssue]] = Field(default_factory=list)
```

---

## Gắn thẻ câu hỏi sau khi bóc đề (HTTP, 2026-11-01)

Backend không đưa bước này vào RabbitMQ. Sau `ExamImportCompletedEvent`, nếu job có `textbookSeriesId`, backend đọc `result.json`, lấy cây chương trình của môn, khối và bộ sách đó, rồi gọi AI Services bằng HTTP cùng `AiService:BaseUrl`.

```http
POST /api/v1/question-tagging/tag
Content-Type: application/json
```

```json
{
  "catalog": [
    {
      "knowledgeNodeId": "11111111-1111-1111-1111-111111111111",
      "chapterName": "Chương 4: Vectơ",
      "lessonName": "Bài 9: Tích của một vectơ với một số",
      "knowledgeName": "Tích của một vectơ với một số",
      "requirement": "Tính được tích của vectơ với một số"
    }
  ],
  "questions": [
    {
      "questionId": "c3d4e5f6-a7b8-9c0d-1e2f-3a4b5c6d7e8f",
      "stem": "Nội dung câu, tối đa 1500 ký tự do backend cắt trước khi gửi"
    }
  ]
}
```

```json
{
  "tags": [
    {
      "questionId": "c3d4e5f6-a7b8-9c0d-1e2f-3a4b5c6d7e8f",
      "knowledgeNodeId": "11111111-1111-1111-1111-111111111111",
      "cognitiveLevel": "Apply",
      "confidence": 0.82
    }
  ]
}
```

`cognitiveLevel` nhận `Recognize`, `Understand`, `Apply`, hoặc các alias `easy` / `medium` / `hard`. `knowledgeNodeId` phải nằm trong catalog. Backend làm tròn confidence về 3 chữ số và tự xác nhận khi confidence ≥ 0,7. Dưới ngưỡng vẫn lưu gợi ý và đánh dấu câu cần giáo viên xác nhận. HTTP lỗi, timeout hoặc JSON hỏng không làm fail job import: backend ghi cảnh báo và giáo viên chọn thẻ tay. Đề sinh từ ma trận không gọi endpoint này; thẻ lấy từ ma trận đã lưu trên job.

---

## Nhận xét đánh giá học sinh (HTTP, 2026-11-04)

Backend đã tính xong bảng số (thành thạo, nhịp, xu hướng, `nenOn`). AI chỉ viết câu chữ. Không gửi đề hay bài làm. Client: `StudentAssessmentCommentAiClient` → cùng `AiService:BaseUrl`.

```http
POST /api/v1/student-assessment/comment
Content-Type: application/json
```

```json
{
  "input": {
    "mon": "Toán",
    "soBaiDaCham": 8,
    "giaiDoan": "3 bài gần so với 3 bài trước",
    "tuDuy": {},
    "nhipBaBaiGan": [],
    "chuong": [],
    "kienThucCanChuY": [],
    "kieuSai": {},
    "xuHuong": {},
    "nenOn": []
  }
}
```

Response (camelCase) gồm `mon`, `diemManh`, `canCaiThien`, `nhipLamBai`, `kieuSai`, `xuHuong` (mảng `{key, nhan, chenhLech, nhanXet}` — không dùng object map vì OpenAI strict schema), `goiYOnTap`, `nhanXetChung`. Backend hash JSON input; hash không đổi thì không gọi lại endpoint này.

---

## 7. Checklist kiểm tra tích hợp (Integration Checklist)

Trước khi bàn giao module AI, team AI-Services cần đảm bảo:

- [ ] Lắng nghe đúng Command Exchange `tuteclass.ai.commands` và Routing Key `exam.import.requested.v1`.
- [ ] Parse đúng cấu trúc `ExamImportAiCommand` và tải tệp từ S3 theo `source.key`.
- [ ] Nếu command có `correlationId`, truyền lại nguyên vẹn trong mọi Progress/Completed/Failed event.
- [ ] AI Worker có S3-compatible credential để đọc `source.bucket/source.key` và upload `preview/result`; contract hiện chưa dùng pre-signed URL.
- [ ] Bắn `ExamImportProgressEvent` với đúng các tên `stage` trong danh sách cho phép.
- [ ] Upload file xem trước định dạng PDF (`preview.pdf`) lên S3.
- [ ] Upload file kết quả bóc tách `result.json` với trường `documentId` trùng khớp chính xác với `documentId` trong command gốc.
- [ ] Chỉ gửi `questionType` production-supported: `MCQ` hoặc `ESSAY`; các type khác cần thống nhất backend trước.
- [ ] Làm tròn `score` / `totalScore` tối đa 2 chữ số thập phân trước khi ghi artifact.
- [ ] Đảm bảo mỗi câu hỏi trắc nghiệm (`MCQ`) có ít nhất 2 choices và đúng 1 choice có `isCorrect: True` (hoặc có `answer` trùng khớp với `label`).
- [ ] Bắn `ExamImportCompletedEvent` với `status: "reviewRequired"` và 2 reference `preview`, `result` hợp lệ.
- [ ] Bắn `ExamImportFailedEvent` khi gặp lỗi không thể xử lý để Backend giải phóng trạng thái chờ của giáo viên.
# Xác nhận câu hỏi đã sửa cho STEM Visual

Sau khi giáo viên sửa câu hỏi, backend tạo revision mới có `verificationStatus: needs_review` và không cho tạo hình. Giáo viên xem nội dung và đáp án rồi gọi `POST /api/exam-imports/{jobId}/questions/{questionId}/visuals/confirm-question` với `questionVersion` và `snapshotHash` lấy từ GET visuals. Backend kiểm quyền và version/hash, tạo revision kế tiếp với `teacherVerification` gồm `verifiedByUserId` và `verifiedAt` nằm trong snapshot/hash. `verificationStatus` vẫn phản ánh kết quả AI; xác nhận giáo viên là điều kiện đủ riêng cho visual. Mỗi lần sửa tiếp lại cần xác nhận revision mới.
