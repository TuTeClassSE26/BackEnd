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
| **SignalR** | Realtime in-app: `AppHub` `/hubs/app`, sự kiện `NotificationsChanged` (không chat trong phiên bản này) |
| **Hangfire** | Background job (nhắc học phí, báo cáo…) — chưa dùng cho notifications |
| **RabbitMQ** | Message broker — hàng đợi sự kiện/async (Exam Import, Essay Grading, AI sync…) |
| **Redis** | Cache, tối ưu đọc thường xuyên |
| **Object Storage (AWS S3 / MinIO)** | Lưu trữ file (đề thi docx/pdf, tài liệu, bài nộp…) |
| **Cloudinary** | Lưu file ảnh / media công khai |
| **HttpClient (`IAiService`)** | Gọi AI Service (repo Git riêng) qua HTTP |
| **Docker / Docker Compose** | Đóng gói và chạy local (API + DB + Redis + RabbitMQ) |
| **Swagger / OpenAPI** | Tài liệu và thử API khi dev |
| **IPasswordHasher** | Hash/verify mật khẩu (Identity PasswordHasher) — dùng chung Auth + ChangePassword |
| **xUnit + Moq** | Unit test |
