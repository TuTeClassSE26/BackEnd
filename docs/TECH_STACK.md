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
| **EF Core 8** | ORM — chỉ dùng trong Infrastructure |
| **PostgreSQL 17.10** | Database chính |
| **Npgsql** | Provider EF Core / ADO.NET cho PostgreSQL |
| **Soft Delete + Audit Fields** | Xóa mềm; lưu Created/Modified (ai, lúc nào) |
| **Specific repositories** | `IUserRepository`… trong Application; impl + EF trong Infrastructure |
| **IUnitOfWork** | `SaveChangesAsync` — DbContext implement, không expose `DbSet` lên Application |
| **SignalR** | Realtime in-app: `AppHub` `/hubs/app`; `NotificationsChanged` (inbox học tập); `ChatChanged` / `ChatReadChanged` (invalidation chat, không kèm nội dung tin) |
| **Hangfire** | Background job (nhắc học phí, báo cáo…) — chưa dùng cho notifications |
| **RabbitMQ** | Message broker cho **import đề thi** (outbox `OutboxMessages`). Notifications in-app **không** dùng RabbitMQ; dùng bảng `NotificationOutbox` + BackgroundService. Chat dùng bảng `ChatOutbox` + `ChatOutboxProcessor` (tách khỏi inbox học tập). File chat dùng `ChatStorage` + `ChatAttachmentCleanupProcessor` |
| **Redis** | Cache, tối ưu đọc thường xuyên |
| **Amazon S3 / MinIO** | Object storage: import đề (`ObjectStorage`) và đính kèm chat private (`ChatStorage`, prefix `chat/`) |
| **HttpClient (`IAiService`)** | Gọi AI Service (repo Git riêng) qua HTTP |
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
