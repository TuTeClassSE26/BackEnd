# TuteClass API Contract & Frontend Integration Guide

> **Mục đích tài liệu:** Cung cấp đặc tả API, Data Transfer Objects (DTO), TypeScript interfaces, quy trình tích hợp (flow) và các quy tắc xử lý lỗi chi tiết dựa **100% trên mã nguồn Backend thực tế** (Source of Truth). Team Frontend có thể lập trình trực tiếp các màn hình Teacher Exam Import và Student Exam Taking mà không cần đọc source code Backend C#.

---

## 1. Overview & Architecture

### 1.1. Phạm vi nghiệp vụ
Tài liệu tập trung vào 2 luồng cốt lõi của hệ thống:
1. **Teacher Flow (Exam Import & Review):** Tải lên đề thi (PDF/DOCX) $\rightarrow$ AI Xử lý bất đồng bộ $\rightarrow$ Giáo viên duyệt & sửa câu hỏi $\rightarrow$ Xác nhận (Verify) $\rightarrow$ Phát hành (Publish).
2. **Student Flow (Exam Taking & Grading):** Danh sách bài thi $\rightarrow$ Chi tiết $\rightarrow$ Bắt đầu làm bài (Start Attempt) $\rightarrow$ Tải câu hỏi $\rightarrow$ Tự động lưu đáp án (Autosave) $\rightarrow$ Nộp bài (Submit) $\rightarrow$ Xem kết quả tức thì (Result).

### 1.2. Protocol & Serialization Convention
- **Base URL:** `http://localhost:5000` (hoặc cấu hình môi trường API Gateway / Reverse Proxy).
- **JSON Naming Convention:** `camelCase` cho tất cả Request/Response body.
- **Date/Time format:** ISO 8601 UTC string (ví dụ: `2026-08-27T08:30:00Z`).
- **UUID format:** Chuỗi Guid chuẩn RFC 4122 dạng chữ thường có dấu gạch ngang (ví dụ: `3fa85f64-5717-4562-b3fc-2c963f66afa6`).
- **Number format:** Điểm số (`score`, `totalScore`) là số thực (`decimal` trong C# / `number` trong TypeScript).

---

## 2. Authentication & Authorization

### 2.1. Cơ chế xác thực
- Hệ thống sử dụng **JWT Bearer Authentication**.
- Frontend phải đính kèm Header trong mọi request yêu cầu quyền:
  ```http
  Authorization: Bearer <accessToken>
  ```

### 2.2. Phân quyền (RBAC)
- **Teacher Endpoints (`/api/exam-imports/*`):** Yêu cầu Role `Teacher`. Token phải chứa Claim Role tương ứng và tài khoản giáo viên phải tồn tại hồ sơ `TeacherProfile`.
- **Student Endpoints (`/api/student/*`):** Yêu cầu Role `Student`. Token phải chứa Claim Role tương ứng và tài khoản học sinh phải tồn tại hồ sơ `StudentProfile`.

### 2.3. Lấy Token đăng nhập
Endpoint: `POST /api/auth/login`
- **Request Body:**
  ```json
  {
    "email": "teacher@example.com",
    "password": "Password123!"
  }
  ```
- **Response Body (200 OK):**
  ```json
  {
    "accessToken": "eyJhbGciOi...",
    "refreshToken": "4a7b...",
    "accessTokenExpiresAt": "2026-08-27T09:30:00Z",
    "refreshTokenExpiresAt": "2026-09-03T08:30:00Z",
    "user": {
      "userId": "d290f1ee-6c54-4b01-90e6-d701748f0851",
      "fullName": "Nguyen Van A",
      "email": "teacher@example.com",
      "roleName": "Teacher",
      "isFirstLogin": false
    }
  }
  ```

---

## 3. Teacher APIs (Exam Import & Publishing)

Tất cả các API dưới đây đều yêu cầu:
```http
Authorization: Bearer <Teacher_JWT_Token>
```

---

### 3.1. Upload Exam Import
Tải lên tệp đề thi (PDF hoặc DOCX) để bắt đầu tiến trình phân tích bởi AI.

```http
POST /api/exam-imports
Content-Type: multipart/form-data
```

#### Request FormData Fields

| Field Name | Type | Required | Mô tả |
| :--- | :--- | :---: | :--- |
| `file` | `File` (Binary) | **Có** | Tệp định dạng `.pdf` hoặc `.docx`. Dung lượng tối đa: **50 MB**. File phải có chữ ký magic bytes hợp lệ. |
| `examName` | `string` | **Có** | Tên đề thi (tối đa 255 ký tự). |
| `subjectId` | `string` (UUID) | **Có** | ID của môn học (phải khớp với môn học của lớp/buổi học đã chọn). |
| `gradeId` | `string` | **Có** | Mã khối lớp (ví dụ: `"Grade10"`, `"Grade11"`, `"Grade12"`, `"University"`). |
| `sessionId` | `string` (UUID) | **Có** | ID của buổi học (`SessionId`) thuộc lớp do chính giáo viên này phụ trách. |
| `textbookSeriesId` | `string` (UUID) | **Có** | Bộ sách dùng để gắn chương, bài và yêu cầu cần đạt. Phải thuộc môn và khối đã chọn. Thiếu hoặc không khớp trả `400 INVALID_TEXTBOOK_SERIES`. |

#### Response `200 OK`
```json
{
  "jobId": "9b1deb4d-3b7d-4bad-9bdd-2b0d7b3dcb6d",
  "examName": "Đề kiểm tra giữa kỳ 1 Toán 10",
  "subjectId": "a1b2c3d4-e5f6-7a8b-9c0d-1e2f3a4b5c6d",
  "gradeId": "Grade10",
  "sessionId": "b2c3d4e5-f6a7-8b9c-0d1e-2f3a4b5c6d7e",
  "fileName": "Toan10_GiuaKy1.pdf",
  "fileSizeBytes": 2048576,
  "contentType": "application/pdf",
  "status": "QUEUED",
  "progress": 0,
  "originalBucket": "tuteclass-storage",
  "originalKey": "exam-imports/9b1deb4d-3b7d-4bad-9bdd-2b0d7b3dcb6d/original/Toan10_GiuaKy1.pdf",
  "message": "Tệp đề thi đã được tải lên lưu trữ và tạo tiến trình xử lý thành công."
}
```

#### Possible Errors
- `400 Bad Request`: `EMPTY_EXAM_FILE`, `INVALID_EXAM_NAME`, `INVALID_SUBJECT`, `INVALID_GRADE`, `INVALID_SESSION`, `EXAM_FILE_TOO_LARGE`, `UNSUPPORTED_EXAM_FILE_TYPE`, `INVALID_EXAM_FILE`.
- `401 Unauthorized`: Chưa truyền JWT token.
- `403 Forbidden`: Người dùng không phải giáo viên hoặc buổi học không thuộc lớp của giáo viên này.

---

### 3.2. Get Job Status (Polling)
Lấy trạng thái xử lý hiện tại của tiến trình import đề thi. FE dùng API này để poll định kỳ (ví dụ mỗi 2 - 3 giây) sau khi upload.

```http
GET /api/exam-imports/{jobId}
```

#### Path Parameters
- `jobId` (`string`, UUID): Mã tiến trình import nhận được từ API Upload.

#### Response `200 OK`
```json
{
  "jobId": "9b1deb4d-3b7d-4bad-9bdd-2b0d7b3dcb6d",
  "status": "PROCESSING",
  "progress": 45,
  "currentStage": "Extracting questions and OCR",
  "previewAvailable": false,
  "completedAt": null,
  "error": null
}
```

Nếu tiến trình thất bại (`status === "FAILED"`):
```json
{
  "jobId": "9b1deb4d-3b7d-4bad-9bdd-2b0d7b3dcb6d",
  "status": "FAILED",
  "progress": 0,
  "currentStage": "Failed",
  "previewAvailable": false,
  "completedAt": "2026-08-27T08:35:10Z",
  "error": {
    "code": "OCR_EXTRACTION_FAILED",
    "message": "Không thể nhận diện nội dung từ tệp đề thi."
  }
}
```

#### Trạng thái Backend Status Lifecycle

| Status Enum | Ý nghĩa | Hành động của Frontend (FE Action) |
| :--- | :--- | :--- |
| `UPLOADING` | Tệp đang được lưu trữ vào Object Storage. | Hiển thị loader "Đang lưu trữ tệp..." (Tiếp tục poll). |
| `QUEUED` | Đã xếp hàng chờ worker AI nhận việc. | Hiển thị "Đã xếp hàng xử lý..." (Tiếp tục poll). |
| `PROCESSING` | AI đang bóc tách câu hỏi, phương án, đáp án và OCR. | Hiển thị ProgressBar theo `progress` (0 - 100%) và `currentStage` (Tiếp tục poll). |
| `REVIEW_REQUIRED` | AI đã hoàn thành bóc tách. Đã có dữ liệu review. | **Dừng poll.** Chuyển hướng hoặc render màn hình Review (`GET /api/exam-imports/{jobId}/review`). |
| `VERIFIED` | Giáo viên đã xác nhận tính hợp lệ của đề thi. | Hiển thị badge "Đã xác nhận". Enable nút **"Phát hành đề thi" (Publish)**. |
| `PUBLISHED` | Đề thi đã được tạo thành bài tập chính thức (`Assignment`). | Hiển thị thông báo thành công + Điều hướng đến trang chi tiết đề thi đã phát hành. |
| `FAILED` | Xảy ra lỗi trong quá trình xử lý AI hoặc lưu trữ. | **Dừng poll.** Hiển thị thông báo lỗi từ object `error.message` và nút "Thử lại". |

---

### 3.3. Get Review Data
Lấy toàn bộ dữ liệu bóc tách được từ AI cùng các chỉnh sửa đã lưu của giáo viên và URL xem trước tệp gốc (Presigned Preview URL).

```http
GET /api/exam-imports/{jobId}/review
```

#### Path Parameters
- `jobId` (`string`, UUID): Mã tiến trình import.

#### Response `200 OK`
```json
{
  "jobId": "9b1deb4d-3b7d-4bad-9bdd-2b0d7b3dcb6d",
  "status": "REVIEW_REQUIRED",
  "examName": "Đề kiểm tra giữa kỳ 1 Toán 10",
  "subjectId": "a1b2c3d4-e5f6-7a8b-9c0d-1e2f3a4b5c6d",
  "gradeId": "Grade10",
  "sessionId": "b2c3d4e5-f6a7-8b9c-0d1e-2f3a4b5c6d7e",
  "previewUrl": "https://s3.amazonaws.com/tuteclass-storage/previews/preview.pdf?AWSAccessKeyId=...",
  "previewReference": "exam-imports/9b1deb4d-3b7d-4bad-9bdd-2b0d7b3dcb6d/preview/preview.pdf",
  "questions": [
    {
      "questionId": "c3d4e5f6-a7b8-9c0d-1e2f-3a4b5c6d7e8f",
      "orderIndex": 1,
      "questionType": "MCQ",
      "content": "Tập hợp nào sau đây là tập rỗng?",
      "score": 0.5,
      "explanation": "Phương trình $x^2 + 1 = 0$ vô nghiệm trên tập số thực $\\mathbb{R}$.",
      "choices": [
        {
          "optionId": "d4e5f6a7-b8c9-0d1e-2f3a-4b5c6d7e8f90",
          "content": "$A = \\{x \\in \\mathbb{R} \\mid x^2 + 1 = 0\\}$",
          "isCorrect": true,
          "orderIndex": 1
        },
        {
          "optionId": "e5f6a7b8-c9d0-1e2f-3a4b-5c6d7e8f90a1",
          "content": "$B = \\{x \\in \\mathbb{R} \\mid x^2 - 2 = 0\\}$",
          "isCorrect": false,
          "orderIndex": 2
        },
        {
          "optionId": "f6a7b8c9-d01e-2f3a-4b5c-6d7e8f90a1b2",
          "content": "$C = \\{x \\in \\mathbb{Q} \\mid x^2 - 4 = 0\\}$",
          "isCorrect": false,
          "orderIndex": 3
        },
        {
          "optionId": "a7b8c9d0-1e2f-3a4b-5c6d-7e8f90a1b2c3",
          "content": "$D = \\{x \\in \\mathbb{N} \\mid x < 1\\}$",
          "isCorrect": false,
          "orderIndex": 4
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

#### Possible Errors
- `400 Bad Request`: `JOB_NOT_READY` (Job đang ở trạng thái `QUEUED`/`UPLOADING`/`PROCESSING`), `JOB_FAILED`.
- `403 Forbidden`: Giáo viên không sở hữu Job này.
- `404 Not Found`: Không tìm thấy Job.

---

### 3.4. Update Question (Correction)
Giáo viên cập nhật nội dung câu hỏi, điểm số, thứ tự, lời giải thích và danh sách phương án / đáp án đúng.

```http
PATCH /api/exam-imports/{jobId}/questions/{questionId}
Content-Type: application/json
```

#### Path Parameters
- `jobId` (`string`, UUID): Mã tiến trình import.
- `questionId` (`string`, UUID): Mã câu hỏi cần sửa.

#### Request Body
```json
{
  "content": "Tập hợp nào sau đây là tập hợp rỗng? (Đã hiệu chỉnh)",
  "questionType": "MCQ",
  "score": 1.0,
  "orderIndex": 1,
  "explanation": "Phương trình $x^2 + 1 = 0$ vô nghiệm trên $\\mathbb{R}$.",
  "choices": [
    {
      "optionId": "d4e5f6a7-b8c9-0d1e-2f3a-4b5c6d7e8f90",
      "content": "$A = \\{x \\in \\mathbb{R} \\mid x^2 + 1 = 0\\}$",
      "isCorrect": true,
      "orderIndex": 1
    },
    {
      "optionId": "e5f6a7b8-c9d0-1e2f-3a4b-5c6d7e8f90a1",
      "content": "$B = \\{x \\in \\mathbb{R} \\mid x^2 - 2 = 0\\}$",
      "isCorrect": false,
      "orderIndex": 2
    },
    {
      "optionId": "f6a7b8c9-d01e-2f3a-4b5c-6d7e8f90a1b2",
      "content": "$C = \\{x \\in \\mathbb{Q} \\mid x^2 - 4 = 0\\}$",
      "isCorrect": false,
      "orderIndex": 3
    },
    {
      "optionId": "a7b8c9d0-1e2f-3a4b-5c6d-7e8f90a1b2c3",
      "content": "$D = \\{x \\in \\mathbb{N} \\mid x < 1\\}$",
      "isCorrect": false,
      "orderIndex": 4
    }
  ]
}
```

> **Quy tắc Validation quan trọng:**
> - `content`: Bắt buộc, không được để trống.
> - `score`: Tùy chọn, nếu truyền phải $> 0$ và $\le 999.99$.
> - `choices`: Bắt buộc, phải có **ít nhất 2 phương án**. Phải có **đúng 1 phương án có `isCorrect: true`** (MCQ đơn). `optionId` nếu là phương án mới thêm vào thì có thể bỏ qua hoặc truyền `null` (Backend sẽ tự sinh GUID).
> - Thẻ kiến thức chỉ đổi khi `updateTags` là `true`. Xem mục 3.7.

#### Response `200 OK`
Trả về câu hỏi đã được cập nhật (`ExamImportReviewQuestionResponse`).

#### Possible Errors
- `400 Bad Request`: `EMPTY_QUESTION_CONTENT`, `INVALID_QUESTION_SCORE`, `INVALID_CHOICES_COUNT`, `EMPTY_CHOICE_CONTENT`, `NO_CORRECT_ANSWER`, `MULTIPLE_CORRECT_ANSWERS`, `UNSUPPORTED_QUESTION_TYPE`, `DUPLICATE_CHOICE_ID_OR_ORDER`, `INVALID_JOB_STATUS` (Job không ở trạng thái `REVIEW_REQUIRED`).
- `409 Conflict`: `IMPORT_CORRECTION_CONFLICT` (Xảy ra xung đột đồng thời khi có tiến trình khác vừa cập nhật đề thi).

---

### 3.5. Verify Exam Import
Xác nhận rằng giáo viên đã kiểm tra toàn bộ câu hỏi và đề thi đã sẵn sàng để phát hành.

```http
POST /api/exam-imports/{jobId}/verify
Content-Type: application/json
```

#### Pre-conditions:
- Job phải ở trạng thái `REVIEW_REQUIRED` (hoặc `VERIFIED` - Idempotent).
- Đề thi phải có ít nhất 1 câu hỏi.
- Mọi câu hỏi phải hợp lệ (có nội dung, điểm $>0$, loại `MCQ`, có ít nhất 2 lựa chọn và đúng 1 đáp án đúng).

#### Response `200 OK`
```json
{
  "jobId": "9b1deb4d-3b7d-4bad-9bdd-2b0d7b3dcb6d",
  "status": "VERIFIED",
  "progress": 100,
  "currentStage": null,
  "previewAvailable": true,
  "completedAt": "2026-08-27T08:40:00Z",
  "error": null
}
```

#### Possible Errors
- `400 Bad Request`: `INVALID_STATE_TRANSITION`, `NO_QUESTIONS`, `INVALID_QUESTION`, `INVALID_CORRECT_ANSWER_COUNT`, `INVALID_TOTAL_SCORE`.
- `409 Conflict`: `IMPORT_VERIFY_CONFLICT`.

---

### 3.6. Publish Exam
Chuyển đổi đề thi đã duyệt thành bài thi chính thức (`Assignment`) trong lớp học để học sinh có thể tham gia.

Save draft hiện có: `PUT /api/exam-imports/{jobId}/draft` (không có request body). Xem [contract Save/Publish](ESSAY_GRADING_RUBRIC_FRONTEND_BACKEND_CONTRACT.md#planned-contract-persist-exam-draft-before-publish) cho response mapping, giới hạn hiện tại và yêu cầu backend. Publish draft giữ ID hiện có; khi review chưa được Save, trả `409 DRAFT_REQUIRES_SAVE`.

```http
POST /api/exam-imports/{jobId}/publish
Content-Type: application/json
```

#### Pre-conditions:
- Job phải ở trạng thái `VERIFIED` (hoặc `PUBLISHED` - Idempotent).

#### Request body:

```json
{
  "sessionId": "aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa",
  "deadline": "2026-10-10T10:00:00Z",
  "durationMinutes": 45,
  "examName": "Kiểm tra chương 1"
}
```

`durationMinutes` nullable; `examName` optional. `sessionId` và `deadline` phải được gửi và hợp lệ theo validation backend.

#### Response `200 OK`
```json
{
  "jobId": "9b1deb4d-3b7d-4bad-9bdd-2b0d7b3dcb6d",
  "examId": "e1f2a3b4-c5d6-7e8f-9a0b-1c2d3e4f5a6b",
  "examName": "Đề kiểm tra giữa kỳ 1 Toán 10",
  "classId": "f2a3b4c5-d6e7-8f9a-0b1c-2d3e4f5a6b7c",
  "sessionId": "b2c3d4e5-f6a7-8b9c-0d1e-2f3a4b5c6d7e",
  "questionCount": 20,
  "totalScore": 10.0,
  "status": "Published",
  "publishedAt": "2026-08-27T08:42:00Z"
}
```

#### Possible Errors
- `400 Bad Request`: `INVALID_STATE_TRANSITION` (nếu chưa Verify), `SESSION_NOT_FOUND`.
- `403 Forbidden`: Giáo viên không sở hữu lớp học liên kết với buổi học.
- `409 Conflict`: `PUBLISH_CONFLICT`, `IMPORT_ALREADY_PUBLISHED`.

Khi publish, chỉ thẻ đã xác nhận (`tagConfirmed = true`, có nút kiến thức và mức độ hợp lệ) được chép sang `AssignmentQuestions`. Thẻ chưa xác nhận không chặn publish; câu đó được lưu không có thẻ.

---

### 3.7. Gắn thẻ kiến thức và mức độ (2026-11-01)

Mỗi câu review có thể gắn một nút kiến thức trong cây chương trình và một mức độ tư duy.

| Trường | Ý nghĩa |
| :--- | :--- |
| `curriculumNodeId` | Nút kiến thức. Chương và bài suy ra từ cây cha. |
| `chapterNodeId`, `chapterName`, `lessonNodeId`, `lessonName`, `knowledgeName` | Tên hiển thị, chỉ có trên response review. |
| `cognitiveLevel` | `Recognize` (nhận biết), `Understand` (thông hiểu), `Apply` (vận dụng). |
| `tagSource` | `Matrix` (đề AI sinh theo ma trận), `AiSuggested` (gợi ý sau khi bóc đề), `Teacher` (giáo viên chọn). |
| `tagConfidence` | Độ tin cậy 0–1, làm tròn 3 chữ số. Chỉ giữ khi nguồn là `AiSuggested`. |
| `tagConfirmed` | `true` khi ma trận đã chốt, giáo viên đã chọn, hoặc gợi ý AI có confidence ≥ 0,7. |

`GET /api/exam-imports/{jobId}/review` trả các trường này trên từng câu và `textbookSeriesId` trên job. Nếu gắn thẻ thất bại, `reviewIssues` có mã `taggingFailed`. Gợi ý dưới ngưỡng 0,7 thêm issue `tagNeedsConfirmation` trên câu. Ma trận và độ khó AI lệch nhau thêm issue `difficultyMismatch`; mức độ giữ theo ma trận.

Sửa thẻ bằng cùng `PATCH` câu hỏi, kèm:

```json
{
  "updateTags": true,
  "curriculumNodeId": "11111111-1111-1111-1111-111111111111",
  "cognitiveLevel": "Apply",
  "tagConfirmed": true
}
```

`updateTags: false` hoặc bỏ qua thì giữ thẻ cũ. Nút không thuộc bộ sách của đề, hoặc mức độ không parse được, trả `400` với `INVALID_TEXTBOOK_SERIES` hoặc `INVALID_COGNITIVE_LEVEL`. Giáo viên chọn xong thì `tagSource` thành `Teacher` và `tagConfirmed` thành `true`.

Cây chương trình, role Teacher:

```http
GET /api/curriculum/series?subjectId={uuid}&gradeId=Grade10
GET /api/curriculum/tree?subjectId={uuid}&gradeId=Grade10&textbookSeriesId={uuid}
```

Nút kiến thức trong cây có `requirement` và `requirementLevel` (`Recognize`, `Understand`, `Apply`, `ApplyHigh`). `ApplyHigh` là mức của yêu cầu cần đạt trong sách, không phải giá trị `cognitiveLevel` của câu.

Sinh đề theo ma trận:

```http
POST /api/exam-imports/ai-generate
Content-Type: application/json
```

```json
{
  "examName": "Đề ôn chương 4",
  "subjectId": "a1b2c3d4-e5f6-7a8b-9c0d-1e2f3a4b5c6d",
  "gradeId": "Grade10",
  "sessionId": "b2c3d4e5-f6a7-8b9c-0d1e-2f3a4b5c6d7e",
  "textbookSeriesId": "c3d4e5f6-a7b8-9c0d-1e2f-3a4b5c6d7e8f",
  "totalScore": 10,
  "matrix": [
    {
      "knowledgeNodeId": "11111111-1111-1111-1111-111111111111",
      "recognize": 1,
      "understand": 0,
      "apply": 1,
      "mcq": 1,
      "trueFalse": 1,
      "essay": 0,
      "requirementText": "Tính được tích của vectơ với một số"
    }
  ]
}
```

Mỗi ô ma trận thành một câu đã xác nhận, `tagSource = Matrix`. Response giống upload: `jobId`, trạng thái và tiến trình.

---

### 3.8. Đánh giá học sinh (2026-11-04)

Backend tính hồ sơ từ điểm đã chốt và thẻ kiến thức đã xác nhận. GET không gọi AI. FE Huân nối theo contract này.

Role Teacher, lớp phải thuộc giáo viên đang đăng nhập. Phạm vi môn = `SubjectId` của lớp; lấy mọi bài đã `Graded` của học sinh trong các lớp cùng môn do giáo viên đó phụ trách. Query `from` / `to` (UTC) lọc theo `SubmittedAt`.

#### Xếp loại điểm TB /10

| Điểm TB | `gradeBand` |
| :--- | :--- |
| ≥ 9,0 | Xuất sắc |
| ≥ 8,0 | Giỏi |
| ≥ 6,5 | Khá |
| ≥ 5,0 | Trung bình |
| &lt; 5,0 | Kém |

`needsAttention` = điểm TB &lt; 5,0.

#### Danh sách học viên của lớp (giáo viên)

```http
GET /api/classes/{classId}/students?q=&status=&academicLevel=&sortBy=&sortDirection=&page=1&pageSize=20
```

| Tham số | Giá trị | Ghi chú |
| :--- | :--- | :--- |
| `status` | `Active` / `Left` / `Removed` / … | Bỏ trống = tất cả |
| `academicLevel` | `Excellent` / `Good` / `Fair` / `Average` / `Weak` / `None` | `None` = chưa có điểm TB. Bỏ trống = tất cả |
| `sortBy` | `name` (mặc định) / `averageScore` / `joinedAt` | Theo `averageScore` thì học viên chưa có điểm luôn ở cuối |
| `sortDirection` | `asc` (mặc định) / `desc` | |
| `pageSize` | 1–100, mặc định 20 | |

`totalCount` là số học viên khớp bộ lọc. Giá trị sai trả 400 với mã `ClassStudent.InvalidAcademicLevel`, `ClassStudent.InvalidSort` hoặc `ClassStudent.InvalidSortDirection`.

#### Summary danh sách lớp

```http
GET /api/classes/{classId}/students/assessment-summary?from=&to=
```

```json
{
  "classId": "...",
  "subjectId": "...",
  "subjectName": "Toán",
  "students": [
    {
      "studentId": "...",
      "averageScore": 7.5,
      "gradeBand": "Khá",
      "trend": "Tiến bộ",
      "needsAttention": false,
      "insufficientData": false,
      "gradedAssignmentCount": 8
    }
  ]
}
```

#### Hồ sơ một học sinh (Tổng quan + khối sâu)

```http
GET /api/classes/{classId}/students/{studentId}/assessment?from=&to=
```

Các field chính khớp màn DOCX: `averageScore`, `gradeBand`, `trend`, `strengths[]`, `weaknesses[]`, `scoreSeries[]` (`assignmentId`, `title`, `submittedAt`, `scoreOn10`, `scorePercent`), `insufficientData`.

Khối sâu thêm: `knowledge`, `lessons`, `chapters`, `cognitive`, `recentPace`, `subjectTrend`, `chapterTrends`, `reviewList`, `avoidingApply`, `aiInput`, `aiInputHash`, `savedComment` (nếu đã tạo nhận xét).

Nhãn thành thạo: `Tốt` (≥80%), `Đạt một phần` (≥60%), `Cần cải thiện` (&lt;60%), `Chưa đủ dữ liệu` (&lt;3 câu đã chấm). Câu bỏ trống không vào mẫu số thành thạo.

#### Chi tiết một điểm trên biểu đồ

```http
GET /api/classes/{classId}/students/{studentId}/assessment/assignments/{assignmentId}?from=&to=
```

Trả `knowledgeGood`, `knowledgeWeak`, `cognitive`, so điểm với bài trước (`previousScoreOn10`, `scoreDeltaOn10`, `scoreTrendLabel`).

#### Tạo / tái sử dụng nhận xét AI

```http
POST /api/classes/{classId}/students/{studentId}/assessment/comment?from=&to=
```

Nếu `aiInputHash` trùng bản đã lưu → `reusedExisting: true`, không gọi AI. Đổi hash → gọi AI Services một lần, lưu JSON output theo học sinh–môn.

```json
{
  "generated": false,
  "reusedExisting": true,
  "inputHash": "...",
  "generatedAt": "2026-11-01T10:00:00Z",
  "output": { "nhanXetChung": "..." }
}
```

---

## 4. Student APIs (Exam Taking & Grading)

Tất cả các API dưới đây đều yêu cầu:
```http
Authorization: Bearer <Student_JWT_Token>
```

---

### 4.1. Get Published Exams List
Lấy danh sách các bài thi đã phát hành trong các lớp học mà học sinh đang tham gia.

```http
GET /api/student/exams
```

#### Response `200 OK`
```json
[
  {
    "examId": "e1f2a3b4-c5d6-7e8f-9a0b-1c2d3e4f5a6b",
    "name": "Đề kiểm tra giữa kỳ 1 Toán 10",
    "description": "Đề thi chính thức",
    "className": "Lớp Toán 10A1",
    "subjectName": "Toán học",
    "questionCount": 20,
    "durationMinutes": 45,
    "totalScore": 10.0,
    "availableFrom": "2026-08-27T08:00:00Z",
    "availableUntil": "2026-08-27T10:00:00Z",
    "attemptStatus": "NotStarted",
    "latestAttemptId": null
  },
  {
    "examId": "a2b3c4d5-e6f7-8a9b-0c1d-2e3f4a5b6c7d",
    "name": "Kiểm tra 15 phút Hình học",
    "description": null,
    "className": "Lớp Toán 10A1",
    "subjectName": "Toán học",
    "questionCount": 10,
    "durationMinutes": 15,
    "totalScore": 10.0,
    "availableFrom": "2026-08-26T07:00:00Z",
    "availableUntil": "2026-08-26T23:59:59Z",
    "attemptStatus": "Graded",
    "latestAttemptId": "8f9a0b1c-2d3e-4f5a-6b7c-8d9e0f1a2b3c"
  }
]
```

#### Quy tắc hiển thị UI Badge cho Frontend:
Backend trả về `attemptStatus` là một trong các giá trị: `"NotStarted"`, `"InProgress"`, `"Submitted"`, `"Graded"`, `"Expired"`.
Frontend kết hợp với `availableFrom` và `availableUntil` theo logic:
1. Nếu `now < availableFrom` $\rightarrow$ **Sắp diễn ra (Upcoming)** (Disable nút làm bài).
2. Nếu `now > availableUntil` và `attemptStatus === "NotStarted"` $\rightarrow$ **Đã quá hạn (Expired)** (Disable nút làm bài).
3. Nếu `attemptStatus === "InProgress"` $\rightarrow$ **Đang làm dở (In Progress)** (Hiển thị nút "Tiếp tục làm bài").
4. Nếu `attemptStatus === "Graded"` hoặc `"Submitted"` $\rightarrow$ **Đã hoàn thành (Completed)** (Hiển thị nút "Xem kết quả").
5. Nếu `attemptStatus === "NotStarted"` và trong khung giờ $\rightarrow$ **Có thể làm (Available)** (Hiển thị nút "Bắt đầu làm bài").

---

### 4.2. Get Exam Detail
Lấy thông tin chi tiết của một bài thi trước khi học sinh bấm bắt đầu.

```http
GET /api/student/exams/{examId}
```

#### Path Parameters
- `examId` (`string`, UUID): Mã bài thi (`AssignmentId`).

#### Response `200 OK`
```json
{
  "examId": "e1f2a3b4-c5d6-7e8f-9a0b-1c2d3e4f5a6b",
  "name": "Đề kiểm tra giữa kỳ 1 Toán 10",
  "description": "Đề thi chính thức",
  "className": "Lớp Toán 10A1",
  "subjectName": "Toán học",
  "durationMinutes": 45,
  "questionCount": 20,
  "totalScore": 10.0,
  "availableFrom": "2026-08-27T08:00:00Z",
  "availableUntil": "2026-08-27T10:00:00Z",
  "attemptStatus": "NotStarted",
  "currentAttemptId": null
}
```

---

### 4.3. Start Attempt
Bắt đầu một lượt làm bài mới hoặc khôi phục lượt làm bài đang diễn ra (Resume).

```http
POST /api/student/exams/{examId}/attempts
Content-Type: application/json
```

#### Request Body
Rỗng `{}` hoặc không cần body.

#### Cơ chế hoạt động:
- Nếu học sinh **đã có lượt làm bài đang InProgress** và chưa hết hạn: Backend tự động trả về thông tin của lượt làm bài hiện tại (Idempotent Resume).
- Nếu học sinh **đã nộp bài, đã chấm điểm hoặc lượt cũ đã quá hạn**: Backend trả về lỗi `409 Conflict` (`ATTEMPT_ALREADY_COMPLETED`). Mỗi học sinh chỉ được làm 1 lượt.

#### Response `200 OK`
```json
{
  "attemptId": "8f9a0b1c-2d3e-4f5a-6b7c-8d9e0f1a2b3c",
  "examId": "e1f2a3b4-c5d6-7e8f-9a0b-1c2d3e4f5a6b",
  "examName": "Đề kiểm tra giữa kỳ 1 Toán 10",
  "startedAt": "2026-08-27T08:30:00Z",
  "expiresAt": "2026-08-27T09:15:00Z",
  "durationMinutes": 45,
  "status": "InProgress"
}
```

> **Lưu ý:** API Start Attempt chỉ trả về metadata của lượt làm bài (ID, thời gian hết hạn). Để lấy danh sách câu hỏi và các câu trả lời đã lưu, FE gọi tiếp API `GET /api/student/attempts/{attemptId}`.

---

### 4.4. Get Attempt Questions & Saved Answers
Lấy nội dung các câu hỏi trong đề thi và danh sách các câu trả lời đã lưu trước đó của học sinh.

```http
GET /api/student/attempts/{attemptId}
```

#### Bảo mật (Security Audit):
API này **tuyệt đối KHÔNG trả về** đáp án đúng (`isCorrect`), `answerKey`, lời giải (`explanation`), hoặc thông tin AI. Học sinh không thể xem đáp án thông qua DevTools.

#### Response `200 OK`
```json
{
  "attemptId": "8f9a0b1c-2d3e-4f5a-6b7c-8d9e0f1a2b3c",
  "examId": "e1f2a3b4-c5d6-7e8f-9a0b-1c2d3e4f5a6b",
  "examTitle": "Đề kiểm tra giữa kỳ 1 Toán 10",
  "startedAt": "2026-08-27T08:30:00Z",
  "expiresAt": "2026-08-27T09:15:00Z",
  "durationMinutes": 45,
  "status": "InProgress",
  "questions": [
    {
      "questionId": "11111111-2222-3333-4444-555555555555",
      "orderIndex": 1,
      "questionType": "MCQ",
      "content": "Tập hợp nào sau đây là tập hợp rỗng?",
      "score": 0.5,
      "choices": [
        {
          "optionId": "aaaaaaaa-bbbb-cccc-dddd-eeeeeeeeeeee",
          "content": "$A = \\{x \\in \\mathbb{R} \\mid x^2 + 1 = 0\\}$",
          "orderIndex": 1
        },
        {
          "optionId": "bbbbbbbb-cccc-dddd-eeee-ffffffffffff",
          "content": "$B = \\{x \\in \\mathbb{R} \\mid x^2 - 2 = 0\\}$",
          "orderIndex": 2
        }
      ]
    }
  ],
  "savedAnswers": [
    {
      "questionId": "11111111-2222-3333-4444-555555555555",
      "selectedOptionId": "aaaaaaaa-bbbb-cccc-dddd-eeeeeeeeeeee",
      "answerText": null
    }
  ]
}
```

---

### 4.5. Save Student Answer (Autosave)
Lưu câu trả lời cho một câu hỏi cụ thể trong khi học sinh đang làm bài.

```http
PUT /api/student/attempts/{attemptId}/answers/{questionId}
Content-Type: application/json
```

#### Path Parameters
- `attemptId` (`string`, UUID): Mã lượt làm bài.
- `questionId` (`string`, UUID): Mã câu hỏi.

#### Request Body
```json
{
  "selectedOptionId": "aaaaaaaa-bbbb-cccc-dddd-eeeeeeeeeeee",
  "answerText": null
}
```

#### Response `200 OK`
```json
{
  "message": "Câu trả lời đã được lưu thành công."
}
```

#### Possible Errors
- `400 Bad Request`: `ATTEMPT_SUBMITTED`, `ATTEMPT_EXPIRED`, `INVALID_QUESTION`, `INVALID_CHOICE`.
- `403 Forbidden`: Lượt làm bài thuộc về học sinh khác (Chặn IDOR).
- `409 Conflict`: `ANSWER_WRITE_CONFLICT`, `ANSWER_STATE_CONFLICT` (Xung đột ghi đè đồng thời).

---

### 4.6. Submit Attempt
Nộp bài thi. Backend tự động chấm điểm và trả về kết quả ngay lập tức trong response.

```http
POST /api/student/attempts/{attemptId}/submit
Content-Type: application/json
```

#### Request Body
Rỗng `{}` hoặc không cần body.

#### Đặc tính xử lý:
- **Idempotent:** Nếu học sinh nhấn nộp 2 lần (double submit), request thứ 2 trả về kết quả đã chấm mà không gây lỗi hoặc chấm lại 2 lần.
- **Tự động chấm điểm (Auto-Graded):** Hệ thống so khớp các câu trả lời đã lưu với bảng đáp án chuẩn, tính tổng điểm `score`, đếm số câu đúng (`correctCount`), sai (`wrongCount`), chưa trả lời (`unansweredCount`).

#### Response `200 OK`
```json
{
  "attemptId": "8f9a0b1c-2d3e-4f5a-6b7c-8d9e0f1a2b3c",
  "examId": "e1f2a3b4-c5d6-7e8f-9a0b-1c2d3e4f5a6b",
  "examTitle": "Đề kiểm tra giữa kỳ 1 Toán 10",
  "status": "Graded",
  "score": 8.5,
  "totalScore": 10.0,
  "correctCount": 17,
  "wrongCount": 3,
  "unansweredCount": 0,
  "totalQuestions": 20,
  "startedAt": "2026-08-27T08:30:00Z",
  "submittedAt": "2026-08-27T09:10:00Z",
  "durationSeconds": 2400
}
```

---

### 4.7. Get Attempt Result
Lấy lại kết quả điểm số của lượt làm bài đã hoàn thành.

```http
GET /api/student/attempts/{attemptId}/result
```

#### Response `200 OK`
Cấu trúc hoàn toàn tương tự response của API `SubmitAttempt` ở mục 4.6.

#### Possible Errors
- `400 Bad Request`: `ATTEMPT_NOT_SUBMITTED` (Nếu bài thi chưa nộp và chưa hết giờ).
- `403 Forbidden`: Học sinh không sở hữu lượt làm bài này.

---

## 5. Common Error Response Contract

Khi có lỗi (validation, không tìm thấy, xung đột hoặc lỗi máy chủ), Backend trả về định dạng chuẩn từ `ExceptionHandlingMiddleware`:

```json
{
  "status": 400,
  "title": "Validation failed",
  "code": "ValidationFailed",
  "errors": {
    "ExamName": ["Tên đề thi không được để trống."]
  },
  "traceId": "00-4bf92f3577b34da6a3ce929d0e0e4736-00f067aa0ba902b7-01"
}
```

Đối với các lỗi nghiệp vụ không có validation map (`BadRequestException`, `ConflictException`, v.v.):
```json
{
  "status": 409,
  "title": "Bạn đã hoàn thành lượt làm bài thi này.",
  "code": "ATTEMPT_ALREADY_COMPLETED",
  "errors": null,
  "traceId": "00-4bf92f3577b34da6a3ce929d0e0e4736-00f067aa0ba902b7-01"
}
```

### Các HTTP Status Code cần xử lý trên Frontend

| HTTP Status | Nguyên nhân | Cách xử lý trên Frontend |
| :--- | :--- | :--- |
| `400 Bad Request` | Dữ liệu gửi lên sai quy cách hoặc lỗi nghiệp vụ (Code chi tiết trong field `code`). | Hiển thị thông báo lỗi tại form hoặc toast error. |
| `401 Unauthorized` | Token hết hạn hoặc chưa truyền Authorization Header. | Xóa token, điều hướng về trang Login hoặc gọi Refresh Token. |
| `403 Forbidden` | Sai quyền (ví dụ học sinh gọi API giáo viên, hoặc xem bài của người khác). | Hiển thị màn hình "403 Không có quyền truy cập". |
| `404 Not Found` | Không tìm thấy Job, Bài thi, Lượt làm bài hoặc Câu hỏi. | Hiển thị màn hình "404 Không tìm thấy tài nguyên". |
| `409 Conflict` | Xung đột trạng thái (ví dụ sửa câu hỏi khi đã verify, làm bài thi đã nộp). | Tải lại dữ liệu (Refresh) để đồng bộ trạng thái mới nhất từ server. |
| `413 Payload Too Large` | Tệp tải lên vượt quá 50MB. | Hiển thị cảnh báo dung lượng tệp cho người dùng. |
| `500 / 503 Server Error` | Lỗi nội bộ hoặc lỗi kết nối Object Storage S3. | Hiển thị toast thông báo sự cố máy chủ kèm nút "Thử lại". |

---

## 6. TypeScript Interfaces (Ready to Copy-Paste)

Frontend có thể copy trực tiếp khối mã dưới đây vào file `types/api-contracts.ts`:

```typescript
// ==========================================
// COMMON TYPES & ERRORS
// ==========================================

export interface ApiErrorResponse {
  status: number;
  title: string;
  code: string;
  errors?: Record<string, string[]> | null;
  traceId: string;
}

export type ExamImportStatusType =
  | 'QUEUED'
  | 'UPLOADING'
  | 'PROCESSING'
  | 'REVIEW_REQUIRED'
  | 'VERIFIED'
  | 'PUBLISHED'
  | 'FAILED';

export type AttemptStatusType =
  | 'NotStarted'
  | 'InProgress'
  | 'Submitted'
  | 'Graded'
  | 'Expired';

export type QuestionType = 'MCQ' | 'ESSAY';

// ==========================================
// TEACHER EXAM IMPORT TYPES
// ==========================================

export interface ExamImportUploadResponse {
  jobId: string;
  examName: string;
  subjectId: string;
  gradeId: string;
  sessionId: string;
  fileName: string;
  fileSizeBytes: number;
  contentType: string;
  status: ExamImportStatusType;
  progress: number;
  originalBucket: string | null;
  originalKey: string | null;
  message: string;
}

export interface ExamImportJobErrorResponse {
  code: string;
  message: string;
}

export interface ExamImportJobStatusResponse {
  jobId: string;
  status: ExamImportStatusType;
  progress: number;
  currentStage: string | null;
  previewAvailable: boolean;
  completedAt: string | null;
  error: ExamImportJobErrorResponse | null;
}

export interface ExamImportReviewChoiceResponse {
  optionId: string;
  content: string;
  isCorrect: boolean;
  orderIndex: number;
}

export interface ExamImportReviewIssueResponse {
  code: string;
  message: string;
  severity: 'warning' | 'error' | 'info' | string;
  field: string | null;
}

export interface ExamImportReviewQuestionResponse {
  questionId: string;
  orderIndex: number;
  questionType: QuestionType | string;
  content: string;
  score: number;
  explanation: string | null;
  choices: ExamImportReviewChoiceResponse[];
  reviewIssues: ExamImportReviewIssueResponse[];
}

export interface ExamImportReviewResponse {
  jobId: string;
  status: ExamImportStatusType;
  examName: string;
  subjectId: string;
  gradeId: string;
  sessionId: string;
  previewUrl: string | null;
  previewReference: string | null;
  questions: ExamImportReviewQuestionResponse[];
  reviewIssues: ExamImportReviewIssueResponse[];
}

export interface UpdateExamImportChoiceRequest {
  optionId?: string | null;
  content: string;
  isCorrect: boolean;
  orderIndex: number;
}

export interface UpdateExamImportQuestionRequest {
  content: string;
  questionType?: QuestionType | string | null;
  score?: number | null;
  orderIndex?: number | null;
  explanation?: string | null;
  choices: UpdateExamImportChoiceRequest[];
}

export interface PublishedExamResponse {
  jobId: string;
  examId: string;
  examName: string;
  classId: string;
  sessionId: string;
  questionCount: number;
  totalScore: number;
  status: string;
  publishedAt: string;
}

// ==========================================
// STUDENT EXAM TYPES
// ==========================================

export interface StudentExamSummaryResponse {
  examId: string;
  name: string;
  description: string | null;
  className: string;
  subjectName: string;
  questionCount: number;
  durationMinutes: number | null;
  totalScore: number | null;
  availableFrom: string;
  availableUntil: string | null;
  attemptStatus: AttemptStatusType;
  latestAttemptId: string | null;
}

export interface StudentExamDetailResponse {
  examId: string;
  name: string;
  description: string | null;
  className: string;
  subjectName: string;
  durationMinutes: number | null;
  questionCount: number;
  totalScore: number | null;
  availableFrom: string;
  availableUntil: string | null;
  attemptStatus: AttemptStatusType;
  currentAttemptId: string | null;
}

export interface StudentAttemptStartResponse {
  attemptId: string;
  examId: string;
  examName: string;
  startedAt: string;
  expiresAt: string;
  durationMinutes: number;
  status: AttemptStatusType;
}

export interface StudentChoiceResponse {
  optionId: string;
  content: string;
  orderIndex: number | null;
}

export interface StudentQuestionResponse {
  questionId: string;
  orderIndex: number;
  questionType: QuestionType | string;
  content: string;
  score: number;
  choices: StudentChoiceResponse[];
}

export interface StudentSavedAnswerResponse {
  questionId: string;
  selectedOptionId: string | null;
  answerText: string | null;
}

export interface StudentAttemptResponse {
  attemptId: string;
  examId: string;
  examTitle: string;
  startedAt: string;
  expiresAt: string;
  durationMinutes: number;
  status: AttemptStatusType;
  questions: StudentQuestionResponse[];
  savedAnswers: StudentSavedAnswerResponse[];
}

export interface SaveStudentAnswerRequest {
  selectedOptionId: string | null;
  answerText?: string | null;
}

export interface StudentAttemptResultResponse {
  attemptId: string;
  examId: string;
  examTitle: string;
  status: AttemptStatusType | string;
  score: number;
  totalScore: number;
  correctCount: number;
  wrongCount: number;
  unansweredCount: number;
  totalQuestions: number;
  startedAt: string;
  submittedAt: string | null;
  durationSeconds: number;
}
```

---

## 7. Frontend API Service Implementation (Reference)

```typescript
import axios from 'axios';
import {
  ExamImportUploadResponse,
  ExamImportJobStatusResponse,
  ExamImportReviewResponse,
  ExamImportReviewQuestionResponse,
  UpdateExamImportQuestionRequest,
  PublishedExamResponse,
  StudentExamSummaryResponse,
  StudentExamDetailResponse,
  StudentAttemptStartResponse,
  StudentAttemptResponse,
  SaveStudentAnswerRequest,
  StudentAttemptResultResponse
} from './api-contracts';

const apiClient = axios.create({
  baseURL: process.env.NEXT_PUBLIC_API_URL || 'http://localhost:5000',
});

apiClient.interceptors.request.use((config) => {
  const token = localStorage.getItem('access_token');
  if (token) {
    config.headers.Authorization = `Bearer ${token}`;
  }
  return config;
});

// ==========================================
// TEACHER API SERVICE
// ==========================================

export const TeacherExamService = {
  async uploadExam(params: {
    file: File;
    examName: string;
    subjectId: string;
    gradeId: string;
    sessionId: string;
  }): Promise<ExamImportUploadResponse> {
    const formData = new FormData();
    formData.append('file', params.file);
    formData.append('examName', params.examName);
    formData.append('subjectId', params.subjectId);
    formData.append('gradeId', params.gradeId);
    formData.append('sessionId', params.sessionId);

    const { data } = await apiClient.post<ExamImportUploadResponse>(
      '/api/exam-imports',
      formData,
      { headers: { 'Content-Type': 'multipart/form-data' } }
    );
    return data;
  },

  async getImportStatus(jobId: string): Promise<ExamImportJobStatusResponse> {
    const { data } = await apiClient.get<ExamImportJobStatusResponse>(
      `/api/exam-imports/${jobId}`
    );
    return data;
  },

  async getReviewData(jobId: string): Promise<ExamImportReviewResponse> {
    const { data } = await apiClient.get<ExamImportReviewResponse>(
      `/api/exam-imports/${jobId}/review`
    );
    return data;
  },

  async updateQuestion(
    jobId: string,
    questionId: string,
    body: UpdateExamImportQuestionRequest
  ): Promise<ExamImportReviewQuestionResponse> {
    const { data } = await apiClient.patch<ExamImportReviewQuestionResponse>(
      `/api/exam-imports/${jobId}/questions/${questionId}`,
      body
    );
    return data;
  },

  async verifyExam(jobId: string): Promise<ExamImportJobStatusResponse> {
    const { data } = await apiClient.post<ExamImportJobStatusResponse>(
      `/api/exam-imports/${jobId}/verify`
    );
    return data;
  },

  async publishExam(jobId: string, settings: {
    sessionId: string;
    deadline: string;
    durationMinutes: number | null;
    examName?: string;
  }): Promise<PublishedExamResponse> {
    const { data } = await apiClient.post<PublishedExamResponse>(
      `/api/exam-imports/${jobId}/publish`, settings
    );
    return data;
  }
};

// ==========================================
// STUDENT API SERVICE
// ==========================================

export const StudentExamService = {
  async getExams(): Promise<StudentExamSummaryResponse[]> {
    const { data } = await apiClient.get<StudentExamSummaryResponse[]>(
      '/api/student/exams'
    );
    return data;
  },

  async getExamDetail(examId: string): Promise<StudentExamDetailResponse> {
    const { data } = await apiClient.get<StudentExamDetailResponse>(
      `/api/student/exams/${examId}`
    );
    return data;
  },

  async startAttempt(examId: string): Promise<StudentAttemptStartResponse> {
    const { data } = await apiClient.post<StudentAttemptStartResponse>(
      `/api/student/exams/${examId}/attempts`
    );
    return data;
  },

  async getAttempt(attemptId: string): Promise<StudentAttemptResponse> {
    const { data } = await apiClient.get<StudentAttemptResponse>(
      `/api/student/attempts/${attemptId}`
    );
    return data;
  },

  async saveAnswer(
    attemptId: string,
    questionId: string,
    body: SaveStudentAnswerRequest
  ): Promise<{ message: string }> {
    const { data } = await apiClient.put<{ message: string }>(
      `/api/student/attempts/${attemptId}/answers/${questionId}`,
      body
    );
    return data;
  },

  async submitAttempt(attemptId: string): Promise<StudentAttemptResultResponse> {
    const { data } = await apiClient.post<StudentAttemptResultResponse>(
      `/api/student/attempts/${attemptId}/submit`
    );
    return data;
  },

  async getAttemptResult(attemptId: string): Promise<StudentAttemptResultResponse> {
    const { data } = await apiClient.get<StudentAttemptResultResponse>(
      `/api/student/attempts/${attemptId}/result`
    );
    return data;
  }
};
```

---

## 8. Chi tiết quy trình tích hợp Frontend (Step-by-Step Flow)

### 8.1. Teacher Flow

```text
[1. Upload File] ── POST /api/exam-imports ──> { jobId, status: "QUEUED" }
       │
       ▼
[2. Polling Processing] ── GET /api/exam-imports/{jobId} ── (mỗi 2s)
       │
       ├─► Status: "PROCESSING" ──> Cập nhật ProgressBar + Stage
       ├─► Status: "FAILED" ──────> Báo lỗi, nút Thử lại
       └─► Status: "REVIEW_REQUIRED" (Hoặc "VERIFIED")
             │
             ▼
[3. Màn hình Review] ── GET /api/exam-imports/{jobId}/review
       │ (Hiển thị song song PDF Preview và danh sách câu hỏi)
       │
[4. Chỉnh sửa câu hỏi] ── PATCH /api/exam-imports/{jobId}/questions/{questionId}
       │ (Sửa nội dung, đổi đáp án đúng, thêm/xóa lựa chọn)
       │
       ▼
[5. Xác nhận đề thi] ── POST /api/exam-imports/{jobId}/verify
       │ (Backend validate toàn bộ câu hỏi, chuyển status sang VERIFIED)
       │
       ▼
[6. Phát hành đề thi] ── POST /api/exam-imports/{jobId}/publish
       │ (Tạo Assignment chính thức cho lớp học)
       ▼
[7. Chuyển hướng sang trang chi tiết bài tập đã phát hành]
```

---

### 8.2. Student Flow

```text
[1. Danh sách bài thi] ── GET /api/student/exams
       │ (Render danh sách đề thi kèm trạng thái: Sắp diễn ra / Có thể làm / Đang làm / Đã nộp)
       ▼
[2. Chi tiết bài thi] ── GET /api/student/exams/{examId}
       │ (Hiển thị thời lượng, số câu, tổng điểm, hạn nộp)
       ▼
[3. Bắt đầu làm bài] ── POST /api/student/exams/{examId}/attempts
       │ ──> Nhận { attemptId, expiresAt, durationMinutes }
       ▼
[4. Tải câu hỏi & Đáp án cũ] ── GET /api/student/attempts/{attemptId}
       │ (Bắt đầu bộ đếm đếm ngược Countdown Timer dựa theo expiresAt)
       │
[5. Làm bài & Autosave] ── PUT /api/student/attempts/{attemptId}/answers/{questionId}
       │ (Gọi debounce mỗi khi học sinh chọn đáp án)
       │
[6. Nộp bài] ── POST /api/student/attempts/{attemptId}/submit
       │ (Hoặc tự động gọi khi hết giờ đếm ngược)
       ▼
[7. Hiển thị kết quả điểm số]
       │ (Render điểm số, số câu đúng/sai, thời gian làm bài)
       ▼
(Nếu F5 hoặc xem lại sau) ── GET /api/student/attempts/{attemptId}/result
```

---

## 9. API Dependency Matrix (Phục vụ chia Task)

| Màn hình (FE Screen) | API Endpoint | HTTP Method | Request Body / Params | Response DTO |
| :--- | :--- | :---: | :--- | :--- |
| **Teacher: Upload Form** | `/api/exam-imports` | `POST` | `FormData` (`file`, `examName`, `subjectId`, `gradeId`, `sessionId`, `textbookSeriesId`) | `ExamImportUploadResponse` |
| **Teacher: Curriculum** | `/api/curriculum/series`, `/api/curriculum/tree` | `GET` | Query: `subjectId`, `gradeId`, và `textbookSeriesId` với tree | Danh sách bộ sách hoặc cây chương / bài / yêu cầu |
| **Teacher: AI generate** | `/api/exam-imports/ai-generate` | `POST` | Body: tên đề, môn, khối, buổi, bộ sách, ma trận, tổng điểm | `ExamImportAiGenerateResponse` |
| **Teacher: Processing Modal** | `/api/exam-imports/{jobId}` | `GET` | Path: `jobId` | `ExamImportJobStatusResponse` |
| **Teacher: Review & Edit** | `/api/exam-imports/{jobId}/review` | `GET` | Path: `jobId` | `ExamImportReviewResponse` |
| **Teacher: Review & Edit** | `/api/exam-imports/{jobId}/questions/{questionId}` | `PATCH` | Body: `UpdateExamImportQuestionRequest` | `ExamImportReviewQuestionResponse` |
| **Teacher: Review & Edit** | `/api/exam-imports/{jobId}/verify` | `POST` | Path: `jobId` | `ExamImportJobStatusResponse` |
| **Teacher: Review & Edit** | `/api/exam-imports/{jobId}/publish` | `POST` | Path: `jobId` | `PublishedExamResponse` |
| **Student: Exam List** | `/api/student/exams` | `GET` | None | `StudentExamSummaryResponse[]` |
| **Student: Exam Detail** | `/api/student/exams/{examId}` | `GET` | Path: `examId` | `StudentExamDetailResponse` |
| **Student: Take Exam** | `/api/student/exams/{examId}/attempts` | `POST` | Path: `examId` | `StudentAttemptStartResponse` |
| **Student: Take Exam** | `/api/student/attempts/{attemptId}` | `GET` | Path: `attemptId` | `StudentAttemptResponse` |
| **Student: Take Exam** | `/api/student/attempts/{attemptId}/answers/{questionId}` | `PUT` | Body: `SaveStudentAnswerRequest` | `{ message: string }` |
| **Student: Result Screen** | `/api/student/attempts/{attemptId}/submit` | `POST` | Path: `attemptId` | `StudentAttemptResultResponse` |
| **Student: Result Screen** | `/api/student/attempts/{attemptId}/result` | `GET` | Path: `attemptId` | `StudentAttemptResultResponse` |

---

## 10. FE Integration Gaps (Phân tích khoảng trống Backend)

Dưới đây là các khoảng trống giữa mong đợi Frontend và triển khai Backend hiện tại:

### 1. Bounding Box (BBox) Coordinates trên màn hình Review
- **Vấn đề:** Hiện tại `ExamImportReviewResponse` và `ExamImportReviewQuestionResponse` **chưa trả về tọa độ chuẩn hóa BBox** (`x`, `y`, `width`, `height`, `pageNumber`) cho từng câu hỏi. Trường `reviewIssues` chỉ chứa tham chiếu dạng chuỗi `field: "page:1"` hoặc `field: "block:<guid>"`.
- **Mức độ:** `NICE-TO-HAVE` (Giai đoạn hiện tại FE hiển thị PDF viewer dạng iframe/canvas từ `previewUrl` bên cạnh danh sách câu hỏi thay vì vẽ bounding box overlay).

### 2. API lấy danh sách Môn học (Subjects) & Khối lớp (Grades) độc lập
- **Vấn đề:** Controller `SubjectsController` hiện tại chỉ là skeleton chưa có endpoint `GET /api/subjects`.
- **Giải pháp tạm thời khả dụng:** Giáo viên có thể gọi API `GET /api/classes/create-options` (có sẵn) để lấy danh sách `subjects` và `gradeLevels`.

### 3. API lấy danh sách Buổi học (Sessions) để chọn khi Upload
- **Vấn đề:** Để upload đề thi, giáo viên cần `sessionId`.
- **Giải pháp tạm thời khả dụng:** Giáo viên có thể lấy danh sách buổi học thông qua `GET /api/schedules/calendar?startDate=...&endDate=...` hoặc `GET /api/schedules/my-classes`.

### 4. Xem chi tiết bài làm sau khi nộp (Answer Key Review)
- **Vấn đề:** API `GET /api/student/attempts/{attemptId}/result` hiện chỉ trả về điểm số tổng quan (`score`, `correctCount`, `wrongCount`), **chưa hỗ trợ xem lại từng câu hỏi kèm đáp án đúng của hệ thống và giải thích chi tiết** cho học sinh.
- **Mức độ:** `NICE-TO-HAVE` (Cần mở thêm endpoint `GET /api/student/attempts/{attemptId}/review` cho học sinh nếu muốn xem lời giải sau thi).

## Tuition per-student cycles — 2026-10-11

Class settings add `settings.tuitionPerSessionPricing` (boolean, default false). FE explicitly saves true when adopting the new per-session price model; Monthly then means collection at calendar-month end, not a monthly unit price. Activation begins today in Vietnam time. Existing invoices keep their previous amounts.

`GET /api/tuition?classId=...` includes Draft/Review estimates and published Unpaid/Pending/Paid invoices. Added fields: `reviewDeadline`, `publishedAt`, `sessions: [{sessionId,startDateTime,unitAmount}]`. `amount` is the effective payable amount. DueDate applies only to published invoices.

| Endpoint | Input / behavior |
|---|---|
| POST /api/tuition/classes/{classId}/preview-settings | `{feeType,feeAmount,cycleSessions}`; teacher only; returns studentName/before/after/units/status rows; does not save |
| GET /api/tuition/classes/{classId}/students/{studentId}/dates | Teacher only; returns effective startDate/endDate |
| POST /api/tuition/classes/{classId}/students/{studentId}/preview-dates | `{startDate,endDate,reason}`; returns fingerprint and invoice changes with added/removed session counts |
| PUT /api/tuition/classes/{classId}/students/{studentId}/dates | Same input + expectedFingerprint from preview; stale or forbidden adjustment returns 409 |
| GET /api/tuition/{invoiceId}/checkout | Only Unpaid published invoice; returns VietQR account/amount/reference |
| POST /api/tuition/{invoiceId}/report-transfer | `{bankBin,accountNumber,accountHolder}` matching checkout; validates shape and creates Pending payment |
| POST /api/tuition/{invoiceId}/received or not-received | Teacher confirmation/rejection; Pending returns Paid or Unpaid |
| POST /api/tuition/{invoiceId}/cash | Teacher records cash against Unpaid invoice |

N-session cycles enter Review for 48 hours, then issue automatically; monthly cycles issue after month end. Estimates never expose QR or a report-transfer action. Teacher edits apply to unpublished cycles; published corrections only cover late enrollment and unpaid invoices. Paid/Pending amounts are locked. Rejected transfers may be reported again.

FE placement: teacher Overview tuition card displays price/session and progress, with Edit linking to `/classes/{classId}/settings#tuition-settings`. The existing tuition management screen retains payment actions and adds billing-date preview/edit. Student Overview card prioritizes issued outstanding debt; estimates appear inside View details while debt exists, and become the card amount after debt is settled. Modals stay within the viewport with internal scrolling. Notification/badge/Dashboard approval changes are deferred.
<!-- Tuition compliance update: 2026-10-12 -->
Tuition date preview now includes newly created, removed, and repartitioned unpublished periods using the same calculator as save. New invoice IDs in a preview are provisional; save requires the returned fingerprint and persists the recalculated plan. Preview does not persist changes. Class settings retain legacy pricing unless the teacher explicitly enables `tuitionPerSessionPricing`; editing only the class name does not enable it.

## Learning materials upload — 2026-12-03

`POST /api/materials/upload` (multipart): `file` (required), `sessionId` and `folderId` (optional), `kind` (optional, `media` | `docs`).

- When `kind` is omitted the server decides it from the file extension: JPG/JPEG/PNG/WEBP/MP4/WEBM → `media` (max 100 MB); PDF/DOC(X)/XLS(X)/PPT(X) → `docs` (max 25 MB). Any other extension → 400 "Định dạng file không được hỗ trợ…".
- When `kind` is sent it is still checked against the file (old clients keep working).
- The file content must match its extension (magic bytes / Office package), otherwise 400.
- The web app no longer sends `kind`: teachers pick or drop several files at once and each one is filed into its group; the group buttons only filter the list.
