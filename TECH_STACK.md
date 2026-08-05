# TuteClass Backend — Tech Stack

| Công nghệ | Dùng để làm gì |
|---|---|
| **ASP.NET Core 8 Web API** | Host REST API, middleware pipeline, DI |
| **Clean Architecture** | Tách Domain / Application / Infrastructure / API |
| **CQRS + MediatR** | Mỗi use case = Command/Query + Handler |
| **FluentValidation** | Validate request trước khi vào Handler |
| **Global Exception Middleware** | Bắt lỗi tập trung, trả JSON thống nhất |
| **ILogger** | Ghi log ứng dụng (request, lỗi, nghiệp vụ) |
| **ASP.NET Core Identity** | Quản lý user, password, role, claim |
| **JWT Bearer Authentication** | Xác thực API bằng access token |
| **Refresh Token** | Cấp lại access token mà không bắt login lại |
| **Google OAuth 2.0** | Đăng nhập bằng tài khoản Google |
| **Role-based Authorization** | Phân quyền Teacher / Student / Admin |
| **Entity Framework Core 8** | ORM map entity ↔ database |
| **PostgreSQL 17.10** | Database chính |
| **Npgsql** | Provider EF Core / ADO.NET cho PostgreSQL |
| **Soft Delete + Audit Fields** | Xóa mềm; lưu Created/Modified (ai, lúc nào) |
| **EF DbContext as Unit of Work** | `IApplicationDbContext.SaveChangesAsync` — không bọc IUnitOfWork riêng |
| **Specific repositories** | Chỉ cho aggregate/query phức tạp (IClassRepository…); CRUD đơn dùng DbContext |
| **SignalR** | Realtime (thông báo, cập nhật lịch…) |
| **Hangfire** | Background job (nhắc học phí, báo cáo…) |
| **RabbitMQ** | Message broker — hàng đợi sự kiện/async (domain event, gửi email, đồng bộ AI…) |
| **Redis** | Cache, tối ưu đọc thường xuyên |
| **Cloudinary** | Lưu file (tài liệu, bài nộp…) |
| **HttpClient (`IAiService`)** | Gọi AI Service (repo Git riêng) qua HTTP |
| **Docker / Docker Compose** | Đóng gói và chạy local (API + DB + Redis + RabbitMQ) |
| **Swagger / OpenAPI** | Tài liệu và thử API khi dev |
| **xUnit + Moq** | Unit test (dự kiến) |
