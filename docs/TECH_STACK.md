# TuteClass Backend — Tech Stack

| Công nghệ | Dùng để làm gì |
|---|---|
| **ASP.NET Core 8 Web API** | Host REST API, middleware pipeline, DI |
| **Clean Architecture** | Tách Domain / Application / Infrastructure / API |
| **Application Services** | Use case theo module (`IAuthService`, `IUserProfileService`…) |
| **FluentValidation** | Validate input trong Service trước khi chạy nghiệp vụ |
| **Global Exception Middleware** | Bắt lỗi tập trung, trả JSON thống nhất |
| **ILogger** | Ghi log ứng dụng (request, lỗi, nghiệp vụ) |
| **ASP.NET Core Identity** | Quản lý user, password, role, claim |
| **JWT Bearer Authentication** | Xác thực API bằng access token |
| **Refresh Token** | Cấp lại access token mà không bắt login lại |
| **Google OAuth 2.0** | Đăng nhập bằng tài khoản Google |
| **SMTP Email Integration** | Gửi email xác minh bằng link và password-reset OTP qua `IEmailSender` |
| **User Token Hashing** | Token một lần dùng sinh bằng CSPRNG, PostgreSQL chỉ lưu SHA-256 hash |
| **Role-based Authorization** | Phân quyền Teacher / Student / Admin |
| **PostgreSQL 17.10 & pgvector** | Database chính & Vector Database lưu trữ Embedding HNSW |
| **Npgsql & Pgvector.EntityFrameworkCore** | Provider EF Core / ADO.NET cho PostgreSQL và Vector Search |
| **Soft Delete + Audit Fields** | Xóa mềm; lưu Created/Modified (ai, lúc nào) |
| **Specific repositories** | `IUserRepository`… trong Application; impl + EF trong Infrastructure |
| **IUnitOfWork** | `SaveChangesAsync` — DbContext implement, không expose `DbSet` lên Application |
| **SignalR** | Realtime in-app: `AppHub` `/hubs/app`; `NotificationsChanged` (inbox học tập); `ChatChanged` / `ChatReadChanged` (invalidation chat, không kèm nội dung tin) |
| **Hangfire** | Background job (nhắc học phí, báo cáo…) — chưa dùng cho notifications |
| **RabbitMQ** | Exam import, rubric generation and async essay grading via OutboxMessages. Notifications use NotificationOutbox + BackgroundService |
| **Redis** | Cache, tối ưu đọc thường xuyên |
| **S3-compatible storage (AWSSDK.S3)** | IObjectStorageService for exam import and answer files; signed URLs; separate chat storage port |
| **HttpClient (`IAiService`, `IEssayGradingAiClient`)** | External AI HTTP integration: OCR, grading, rubric generation and official ingest |
| **Docker / Docker Compose** | Đóng gói và chạy local (API + DB + Redis + RabbitMQ) |
| **Swagger / OpenAPI** | Tài liệu và thử API khi dev |
| **IPasswordHasher** | Hash/verify mật khẩu (Identity PasswordHasher) — dùng chung Auth + ChangePassword |
| **xUnit + Moq** | Unit test |

# Bổ sung thanh toán gói dịch vụ (2026-09-18)

- NuGet `payOS` **2.1.0**, đặt tại Infrastructure; dùng SDK tạo/lấy/hủy link và xác minh chữ ký webhook.
- `IPaymentGateway` thuộc Application; options qua `IOptions<PayOsOptions>`; secret lấy từ môi trường.
- PostgreSQL row lock + transaction Read Committed và unique indexes đảm bảo một đơn chỉ cấp quyền một lần.
- BackgroundService đối soát mỗi phút; không cần bổ sung Hangfire. Tuition/VietQR độc lập.
- Hướng dẫn: [SUBSCRIPTIONS.md](SUBSCRIPTIONS.md).

## Essay grading / OCR (source reconciliation 2026-10-04)

The text/OCR correction adds no packages. Application coordinates AI/storage ports; Infrastructure implements HTTP/S3. System.Text.Json handles wire/rubric JSON. OCR providers live in the external AI service. EssayBatchJobTracker stores process-local progress, not durable Redis/database jobs; restart or multiple replicas can lose/distribute progress. PostgreSQL stores grading results. SignalR publishes essay/rubric progress and invalidation.

## Vector persistence boundary (2026-10-04)

Domain exposes embedding values as `float[]`; only Infrastructure uses Pgvector/Vector via an EF value converter and array value comparer. PostgreSQL storage remains `vector(1024)` with HNSW.


### STEM Visual review integration

STEM Visual uses the existing EF Core/PostgreSQL persistence, RabbitMQ outbox/event consumer,
FluentValidation and S3 object storage; no new package or runtime dependency is introduced.
StemVisual configuration is bound with IOptions and validated at startup. Immutable uploads use
conditional create (If-None-Match: *) followed by size/checksum verification before reuse.
Application owns review/publication rules; Infrastructure implements repositories and storage.
