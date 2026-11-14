# TuteClass Backend — Vai trò từng tầng / folder

## Module LearningPaths (2026-11-10)

- Domain: `Entities/LearningPaths/` — LearningPath → LearningPathStage → LearningPathSession → LearningPathActivity (tiến độ HS nằm trên activity); hằng số trong `Enums/LearningPathConstants.cs`.
- Application: `Services/LearningPaths/` — `LearningPathService` (điều phối), luật pure trong `Planning/` (planner phân hoá yếu/khá/giỏi, mở khoá) và `Content/` (chọn câu từ kho, chấm). Tín hiệu điểm lấy qua `IStudentAssessmentService.GetLearningSignalsAsync`.
- Infrastructure: `LearningPathRepository`, `ExternalServices/Ai/LearningPathAiClient` (AI-Services `/api/v1/learning-paths/content`), migration `AddLearningPaths`.
- API: `LearningPathsController` (route GV + `api/student/learning-paths`). Chi tiết luật, API, việc còn lại: [LEARNING_PATH.md](LEARNING_PATH.md).

## Module Subscriptions (2026-09-18)

- Domain: `Entities/Subscriptions/` — ServicePlan, SubscriptionOrder, SubscriptionPayment, TeacherSubscription; enum trong `Enums/`.
- Application: `Services/Subscriptions/` gồm SubscriptionService (quyền/gói) và SubscriptionPaymentService (mua/đối soát), Models/Validators. Repository interfaces trong `IRepository/` theo aggregate; payment thuộc order aggregate.
- Port `Common/Interfaces/IPaymentGateway`; models port tại `Common/Models/Payments/`.
- Infrastructure: `Configurations/Subscriptions/`, repositories, `ExternalServices/PayOS/`, `BackgroundJobs/SubscriptionPaymentReconciliationWorker` (chỉ gọi Application Service), `ServicePlanSeeder` order 25, `TeacherSubscriptionSeeder` order 32.
- API: một `SubscriptionsController`, request contracts ở `Contracts/Subscriptions/`. Không tạo Billing; Tuition giữ VietQR và xác nhận thủ công.
- Chi tiết vận hành và API: [SUBSCRIPTIONS.md](SUBSCRIPTIONS.md).

## Dependency rule

API → Application ← Infrastructure  
Application → Domain  
Infrastructure → Domain  

Mọi dependency hướng vào trong (Domain không phụ thuộc tầng ngoài).

---

## TuteClass.Domain

Lõi nghiệp vụ: entity, rule, không biết EF/HTTP.

| Folder | Vai trò |
|---|---|
| `Common/` | Base dùng chung: soft delete, audit, domain event |
| `Entities/` | Entity nghiệp vụ, chia module |
| `Entities/Users/` | Role, User, RefreshToken, UserToken, Teacher/Student profile |
| `Entities/Subjects/` | Subject, TeacherSubject, SubjectRequest |
| `Entities/Classes/` | Class, ClassStudent, ClassInvitation |
| `Entities/Schedules/` | SchedulePattern, ClassSession, Lesson, Attendance |
| `Entities/Tuition/` | TuitionInvoice, TuitionPayment |
| `Entities/Materials/` | LearningMaterial, MaterialFolder, SessionMaterial |
| `Entities/Assignments/` | Assignment (IsExam), questions, submissions, grades… |
| `Entities/QuestionBank/` | Ngân hàng đề giáo viên |
| `Entities/Analytics/` | Topic mastery, risk alert |
| `Entities/Communication/` | Comment, NotificationTemplate, ChatConversation, ChatMembershipPeriod, ChatMessage, ChatAttachment, ChatReadState, ChatOutbox |
| `Entities/Notifications/` | Notification inbox, NotificationOutbox |
| `Entities/Ai/` | AIRequest, AIUsageLimit (log/quota), KnowledgeChunk, KnowledgeChunkEmbedding (RAG & Vector Search) |
| `Entities/Audit/` | ActivityLog |
| `Enums/` / `ValueObjects/` / `Events/` / `Exceptions/` / `Services/` | Enum status/type đóng (`UserStatus`, `ClassGradeLevel`…); VO/event/exception khi cần |
| `GlobalUsings.cs` | Import nhanh các namespace Entities.* trong Domain |

---

## TuteClass.Application

Use case qua **Application Services** theo module. Không chứa EF/SQL.

| Folder | Vai trò |
|---|---|
| `Services/{Module}/` | `IUserProfileService`, `IAuthService`, `IClassService`… (1 service / module) |
| `Services/{Module}/Models/` | Input records + response DTO |
| `Services/{Module}/Validators/` | FluentValidation cho input |
| `Services/Notifications/` | Inbox (API hộp thư), Outbox (enqueue/policy), Dispatch (worker fan-out) |
| `Common/Interfaces/` | Port: `IUnitOfWork`, `ICurrentUser`, `IPasswordHasher`, `IEmailSender`, `INotificationRealtimePublisher`, `IChatRealtimePublisher`, `IChatAttachmentStorage`… |
| `IRepository/` | Repository interfaces — **1 interface / aggregate**, **không** expose EF |
| `Common/Exceptions/` | Lỗi use case (Validation, NotFound, Unauthorized…) |
| `Common/Models/` | Model dùng chung port (EmailMessage, GoogleUserInfo, AccessTokenResult) |
| `Common/Validation/` | `ValidateAndThrowAppAsync` helper |
| `DependencyInjection.cs` | Đăng ký Services + FluentValidation |
| `GlobalUsings.cs` | Import Domain entities |

**Module skeletons (đã tạo sẵn):** Classes, Schedules, Subjects, Tuition, Materials, Assignments, QuestionBank, Analytics, Communication, Notifications, Ai — mỗi module có Service + Repo + Controller. Communication giữ comment/template **và chat lớp/1-1** (mở rộng skeleton, không tạo module chat song song). Inbox in-app nằm ở module Notifications. Notifications chia `Inbox/`, `Outbox/`, `Dispatch/` — Models/Validators của hộp thư nằm trong Inbox. Thành viên **chỉ thêm method / Models / Validators / Contracts**, không tạo file Service/Controller/Repository trùng.

---

## TuteClass.Infrastructure

Implement “làm bằng cách nào”: EF, HTTP AI, file, identity…

| Folder | Vai trò |
|---|---|
| `Persistence/` | DbContext (= Unit of Work), migrations, configurations |
| `Persistence/Configurations/{Module}/` | Fluent API map entity ↔ bảng (theo module như Domain) |
| `Persistence/Seeders/` | Runtime seed: `DbSeeder` + `Role`/`Subject`/`ServicePlan`/`TeacherSubscription`/`User`/`Class`/`ClassWorkspace`/`Schedule`/`Assignment`Seeder; marker `__SeedHistory`. Chi tiết inventory: [DATABASE_SEEDING.md](DATABASE_SEEDING.md) |
| `Repositories/` | Implement `IUserRepository`… — EF `Include`/query chỉ ở đây |
| `Persistence/Interceptors/` | AuditableEntityInterceptor |
| `Persistence/Migrations/` | EF migrations |
| `ExternalServices/Ai/` | AiServiceClient gọi AI repo riêng |
| `ExternalServices/Email/` | SMTP implementation của `IEmailSender` |
| `ExternalServices/Google/` | Google OAuth token verification |
| `Identity/` | JWT generation/validation và current-user mapping |
| `Caching/` | Redis (sau) |
| `FileStorage/` | Local disk upload (`LocalFileStorage`); S3 exam import v? kho t?i li?u (`S3ObjectStorageService`); chat attachments (`S3ChatAttachmentStorage`, `ChatFileInspector`) |
| `BackgroundJobs/` | Hangfire (sau) |
| `BackgroundServices/` | `NotificationOutboxProcessor`, `ChatOutboxProcessor`, `ChatAttachmentCleanupProcessor`, `ChatMembershipReconcileProcessor` (lease/retry, không dùng Hangfire) |
| `Messaging/` | RabbitMQ — import đề thi (outbox `OutboxMessages`) |
| `Realtime/` | NoOp SignalR publishers; adapter `IHubContext<AppHub>` nằm API (`NotificationRealtimePublisher`, `ChatRealtimePublisher`) |
| `Services/` | Stub: CurrentUser, DateTime, FileStorage |
| `DependencyInjection.cs` | AddDbContext, HttpClient, repos… |
| `GlobalUsings.cs` | Import Domain entities |

---

## TuteClass.API

Cổng HTTP: nhận request → gọi Application → trả response. Không chứa business logic.

| Folder / file | Vai trò |
|---|---|
| `Controllers/` | Endpoint REST — **1 controller / module** (Users, Auth, Classes, Notifications…) |
| `Contracts/{Module}/` | Request body HTTP — bind JSON, map sang Service input |
| `Middlewares/` | ExceptionHandlingMiddleware |
| `Hubs/` | `AppHub` tại `/hubs/app` (JWT, `IUserIdProvider` = NameIdentifier); sự kiện `NotificationsChanged`, `ChatChanged`, `ChatReadChanged` |
| `Program.cs` | Pipeline host: AddApplication, AddInfrastructure |
| `DependencyInjection.cs` | Swagger, Controllers |
| `.env` | Config local chứa secret, API tự load khi chạy local (gitignore) |
| `.env.example` | Mẫu biến môi trường để copy khi setup |
| `appsettings.json` | Config chung, không commit nếu chứa secret local |
| `appsettings.Development.json` | Config local override, gitignore |

---

## Root repo (ngoài src)

| File / folder | Vai trò |
|---|---|
| `Dockerfile` / `docker-compose.yml` | Chạy API + Postgres + Redis |
| `docs/` | Tài liệu: TECH_STACK, STRUCTURE, Database Design, Git, Coding Standards, API_USERS_PROFILE |
| `README.md` | Onboarding nhanh (root) |
| `tests/` | `TuteClass.Application.UnitTests` (xUnit + Moq): Services/Validators, API contracts, Infrastructure/InMemory và PostgreSQL integration tests |

## Assignments / Essay grading (source reconciliation 2026-10-04)

- AssignmentService partial files cover grading, essay uploads/OCR, import/publish and draft persistence under the same DI registration. Student OCR extends IAssignmentService and StudentExamsController.
- Services/Assignments/Helpers contains EssayAnswerInput (text/OCR via ports), EssayRubricInput (canonical input), EssayStepMapping and EssayDeductionScoring. No direct EF/HttpClient dependencies.
- Services/Assignments/Models/AiContracts contains wire DTOs. Services/EssayGrading/Models contains rubric/OCR/evaluation DTOs. Existing EssayGradingService and EssayGradingEventService handle rubric/freeform evaluation and event persistence.
- EssayBatchJobTracker is process-local; RubricGenerationSnapshot guards async input. Durable access uses repositories/UoW.
- Existing Assignments, StudentExams, TeacherGrading and EssayGrading controllers partition routes by workflow/authorization. Do not create duplicate OCR modules/controllers/repositories.
- Infrastructure ExternalServices/Ai implements EssayGradingAiClient; Messaging handles exam, rubric and grading events. API realtime adapters publish to AppHub.
- OCR uses existing StudentAnswers/StudentAnswerAttachments; migrations stay in Infrastructure. See [essay contract](ESSAY_GRADING_RUBRIC_FRONTEND_BACKEND_CONTRACT.md).

## Input and persistence compliance (2026-10-04)

- EssayGrading HTTP bodies live in `API/Contracts/EssayGrading/`; request records map to existing Application inputs without changing JSON fields or routes.
- Assignments and EssayGrading input validators live in their module `Validators/` folders and run through `ValidateAndThrowAppAsync`. DB ownership/state/score-policy checks remain in services.
- Domain embeddings use `float[]`; Pgvector conversion and equality/snapshot comparison belong to Infrastructure configurations.
- Auth HTTP records are in `API/Contracts/Auth/`; TeacherGrading confirmation uses `Contracts/Assignments/ConfirmGradeAnswerRequest` and maps to the service input.

## Tuition cycles (2026-10-11)

- Application: TuitionService containing payment, editing, preview and cycle calculation methods; payment input validation under Services/Tuition/Validators. Existing ClassService serializes tuition settings updates and records the last billing date when membership ends.
- Domain: TuitionInvoiceSession snapshots and TuitionDateChange immutable history. TuitionInvoiceStatus distinguishes estimates, review and published debt.
- Infrastructure: TuitionBillingWorker invokes Application reconciliation every minute. Configurations/Tuition maps snapshots/history; existing TuitionRepository owns EF queries and locks.
- API: existing TuitionController; request records under Contracts/Tuition. No new notification or Dashboard approval module in this stage.

Tuition compliance update (2026-10-12): date and settings preview inputs have Application validators. TuitionService plans date changes on detached copies using its SynchronizeCycles method, then applies the same plan after fingerprint verification. Editing and calculation are kept in TuitionService.cs.

### STEM Visual review

- Application/Services/Assignments/StemVisualService.cs owns review, generation, publication and event use cases.
- Application/Services/Assignments/Models/StemVisualDtos.cs contains inputs and response DTOs; Validators/ validates HTTP input shapes.
- Application/IRepository/IStemVisualRepository.cs is the persistence port; Infrastructure/Repositories/StemVisualRepository.cs owns EF queries.
- API/Contracts/Assignments/StemVisualRequests.cs maps HTTP requests to Application inputs.
- Each of the four visual entities has its own EF configuration under Infrastructure/Persistence/Configurations/Assignments/.
- Object storage uses IObjectStorageService and its Infrastructure implementation; the Application service has no EF dependency.

### Thẻ kiến thức câu hỏi

- `AssignmentService.QuestionTags.cs` gọi `IQuestionTagger` sau khi import xong và gắn tên chương, bài khi mở review.
- `Helpers/QuestionTagApplicator.cs`, `QuestionTagFields.cs`, `QuestionTagPlan.cs` áp gợi ý, ngưỡng xác nhận 0,7 và kế hoạch ma trận.
- `QuestionTaggingAiClient` gọi HTTP `POST /api/v1/question-tagging/tag`.
- `CurriculumController` phục vụ `GET /api/curriculum/series` và `GET /api/curriculum/tree`. `CurriculumSeeder` nạp `RequirementLevel` trên nút kiến thức.

### Đánh giá học sinh

- `Helpers/StudentAssessmentCalculator.cs` tính thuần thành thạo, nhịp, xu hướng, nên ôn từ điểm đã chốt + thẻ.
- `StudentAssessmentService` + `StudentAssessmentController`: summary lớp, hồ sơ, chi tiết bài, POST comment (hash cache).
- Bảng `StudentAssessmentComments` lưu JSON nhận xét theo học sinh–môn.
- `StudentAssessmentCommentAiClient` → `POST /api/v1/student-assessment/comment` (AI Services).
