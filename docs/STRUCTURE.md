# TuteClass Backend — Vai trò từng tầng / folder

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
| `Entities/Materials/` | LearningMaterial |
| `Entities/Assignments/` | Assignment (IsExam), questions, submissions, grades… |
| `Entities/QuestionBank/` | Ngân hàng đề giáo viên |
| `Entities/Analytics/` | Topic mastery, risk alert |
| `Entities/Communication/` | Comment, Notification, templates |
| `Entities/Ai/` | AIRequest, AIUsageLimit (log/quota) |
| `Entities/Audit/` | ActivityLog |
| `Enums/` / `ValueObjects/` / `Events/` / `Exceptions/` / `Services/` | Dự phòng (enum, VO, domain event, domain exception, domain service) |
| `GlobalUsings.cs` | Import nhanh các namespace Entities.* trong Domain |

---

## TuteClass.Application

Use case (CQRS + MediatR). Không chứa EF/SQL.

| Folder | Vai trò |
|---|---|
| `Features/` | Use case theo module (Commands/Queries/Handlers/Validators) |
| `Features/Health/` | Sample Ping — kiểm tra MediatR + API |
| `Features/Auth`, `Users`, `Classes`, … | Placeholder feature (sẽ viết handler sau) |
| `Common/Interfaces/` | Port: `IUnitOfWork`, `IAiService`, `ICurrentUser`, `IFileStorage`, `IPasswordHasher`… |
| `Common/IRepository/` | Repository interfaces (`IUserRepository`…) — **không** expose EF |
| `Common/Behaviors/` | Pipeline MediatR (ValidationBehavior…) |
| `Common/Exceptions/` | Lỗi use case (Validation, NotFound) |
| `Common/Models/` | Result wrapper dùng chung |
| `Common/Mappings/` | AutoMapper profiles (khi dùng) |
| `DependencyInjection.cs` | Đăng ký MediatR, FluentValidation, behaviors |
| `GlobalUsings.cs` | Import Domain entities (Application được phụ thuộc Domain) |

---

## TuteClass.Infrastructure

Implement “làm bằng cách nào”: EF, HTTP AI, file, identity…

| Folder | Vai trò |
|---|---|
| `Persistence/` | DbContext (= Unit of Work), migrations, specific repositories |
| `Persistence/Configurations/{Module}/` | Fluent API map entity ↔ bảng (theo module như Domain) |
| `Persistence/Repositories/` | Implement `IUserRepository`… — EF `Include`/query chỉ ở đây |
| `Persistence/Interceptors/` | AuditableEntityInterceptor |
| `Persistence/Migrations/` | EF migrations |
| `ExternalServices/Ai/` | AiServiceClient gọi AI repo riêng |
| `ExternalServices/Email/` | SMTP implementation của `IEmailSender` |
| `ExternalServices/Google/` | Google OAuth token verification |
| `Identity/` | JWT generation/validation và current-user mapping |
| `Caching/` | Redis (sau) |
| `FileStorage/` | Cloudinary (sau) |
| `BackgroundJobs/` | Hangfire (sau) |
| `Messaging/` | RabbitMQ — publish/consume message (sau) |
| `Realtime/` | SignalR registration (sau) |
| `Services/` | Stub: CurrentUser, DateTime, FileStorage |
| `DependencyInjection.cs` | AddDbContext, HttpClient, repos… |
| `GlobalUsings.cs` | Import Domain entities |

---

## TuteClass.API

Cổng HTTP: nhận request → gọi Application → trả response. Không chứa business logic.

| Folder / file | Vai trò |
|---|---|
| `Controllers/` | Endpoint REST (HealthController, UsersController, AuthController…) |
| `Contracts/{Module}/` | Request body HTTP (`UpdateMyProfileRequest`…) — bind JSON, map sang Command/Query |
| `Middlewares/` | ExceptionHandlingMiddleware |
| `Hubs/` | SignalR hubs (sau) |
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
| `tests/` | Unit test — `TuteClass.Application.UnitTests` (xUnit + Moq) |
