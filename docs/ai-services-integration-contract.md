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

---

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
    questionType: str = "MCQ"
    content: str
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

## 7. Checklist kiểm tra tích hợp (Integration Checklist)

Trước khi bàn giao module AI, team AI-Services cần đảm bảo:

- [ ] Lắng nghe đúng Command Exchange `tuteclass.ai.commands` và Routing Key `exam.import.requested.v1`.
- [ ] Parse đúng cấu trúc `ExamImportAiCommand` và tải tệp từ S3 theo `source.key`.
- [ ] Bắn `ExamImportProgressEvent` với đúng các tên `stage` trong danh sách cho phép.
- [ ] Upload file xem trước định dạng PDF (`preview.pdf`) lên S3.
- [ ] Upload file kết quả bóc tách `result.json` với trường `documentId` trùng khớp chính xác với `documentId` trong command gốc.
- [ ] Đảm bảo mỗi câu hỏi trắc nghiệm (`MCQ`) có ít nhất 2 choices và đúng 1 choice có `isCorrect: True` (hoặc có `answer` trùng khớp với `label`).
- [ ] Bắn `ExamImportCompletedEvent` với `status: "reviewRequired"` và 2 reference `preview`, `result` hợp lệ.
- [ ] Bắn `ExamImportFailedEvent` khi gặp lỗi không thể xử lý để Backend giải phóng trạng thái chờ của giáo viên.
