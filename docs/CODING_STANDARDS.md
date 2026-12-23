# Quy chuẩn code — TuteClass Backend

Tài liệu hướng dẫn cách viết code đúng tầng, Application Services, validation, logging và đồng bộ tài liệu.

## Đồng bộ tài liệu (bắt buộc khi PR)

| Thay đổi | Phải cập nhật |
|---|---|
| Schema DB (entity, bảng, quan hệ, migration) | [TuteClass_Database_Design.md](TuteClass_Database_Design.md) **và** seeder liên quan (+ bump `SeedConstants.CurrentVersion` nếu đổi data seed) |
| Thêm / sửa / xóa **data seed** hoặc seeder | **[DATABASE_SEEDING.md](DATABASE_SEEDING.md)** (bắt buộc) + code `Persistence/Seeders/` + bump version nếu data đổi |
| Thêm/đổi giá trị status-type đóng / `GradeLevel` / danh sách môn chuẩn | `Domain/Enums/*` + Database Design + seeder + [DATABASE_SEEDING.md](DATABASE_SEEDING.md) nếu ảnh hưởng inventory |
| Thêm seeder module mới | [STRUCTURE.md](STRUCTURE.md) + [DATABASE_SEEDING.md](DATABASE_SEEDING.md) + `SeedConstants` Order |
| Thêm/thay công nghệ, package, service mới | [TECH_STACK.md](TECH_STACK.md) |
| Thay đổi cấu trúc folder / dependency rule | [STRUCTURE.md](STRUCTURE.md) |

**PR có thay đổi DB, seed hoặc tech mà không cập nhật doc tương ứng → chưa đạt review.**

## Database seeding

Chi tiết luồng, config, inventory data demo và checklist: **[DATABASE_SEEDING.md](DATABASE_SEEDING.md)**.

Tóm tắt: `DbSeeder` điều phối theo version `__SeedHistory`; data nằm ở `RoleSeeder` / `SubjectSeeder` / `UserSeeder` / `ClassSeeder`. Đổi seed → cập nhật `DATABASE_SEEDING.md` + bump `CurrentVersion`.

## Quy tắc phân tầng (Clean Architecture)

```text
API --> Application <-- Infrastructure
              |
           Domain
```

| Tầng | Được làm | Không được làm |
|---|---|---|
| **Domain** | Entity, enum, domain rule | EF, HTTP, ILogger |
| **Application** | Service, Validator, Interface (port), DTO, `ILogger<T>` | EF Core (`DbSet`, `Include`, `DbContext`), HttpClient |
| **Infrastructure** | DbContext, **repository impl**, HttpClient, Identity | Business rule, Controller |
| **API** | Controller, middleware, map request/response | Logic nghiệp vụ, query EF |

Chi tiết folder: [STRUCTURE.md](STRUCTURE.md).

## TuteClass.Domain

Lõi nghiệp vụ thuần — entity, rule, enum, domain event. **Không reference** project nào khác.

### Cấu trúc folder

```text
Domain/
  Common/              # SoftDeletableEntity, AuditableEntity, IDomainEvent
  Entities/{Module}/   # Users, Classes, Assignments…
  Enums/               # UserStatus, ClassStatus, SessionStatus, AttendanceStatus, RepeatEndType, ClassGradeLevel, RoleNames, TeachingScheduleDefaults…
  ValueObjects/        # (khi cần)
  Events/              # Domain event class
  Exceptions/          # Domain exception
  GlobalUsings.cs
```

### Catalog & GradeLevel (Domain)

- Môn chuẩn hệ thống (seed): **Toán, Lý, Hóa, Anh, Văn**.
- Cấp lớp (`ClassGradeLevel` / `ClassGradeLevels`): contract và storage dùng `"Grade6"`…`"Grade12"`, `"University"`, `"College"`, `"Other"`.
### Quy ước entity

| Quy tắc | Ví dụ |
|---|---|
| Kế thừa base phù hợp | `ClassEntity : AuditableEntity` |
| PK đặt trên entity con | `ClassId` — không dùng chung `Id` abstract |
| Navigation property cho quan hệ | `Teacher`, `ClassStudents`, … |
| Không attribute EF | Không `[Table]`, `[Column]` trên entity |
| String required | Init `= string.Empty` |
| Collection | Init `= []` |

Base class: `SoftDeletableEntity` (soft delete, audit timestamp, domain events) → `AuditableEntity` (thêm `CreatedByUserId`, `UpdatedByUserId`).

**Exception — hard delete:** `ClassNote` và `ClassTodo` **không** kế thừa soft-delete. Xóa bằng `DbSet.Remove` (xoá cứng) theo nghiệp vụ Overview. Không thêm `IsDeleted` cho hai bảng này.

### Được làm / không được làm

| Được | Không được |
|---|---|
| Property, navigation, method domain rule | `DbContext`, `IQueryable`, LINQ EF |
| `AddDomainEvent()` khi có sự kiện nghiệp vụ | `ILogger`, `HttpClient` |
| Enum / Value Object | FluentValidation (thuộc Application) |

### Khi thêm entity mới

1. Tạo class trong `Entities/{Module}/`
2. Cập nhật [TuteClass_Database_Design.md](TuteClass_Database_Design.md)
3. Tạo EF Configuration + migration ở **Infrastructure**
4. Thêm method vào **repository interface** tương ứng (`IUserRepository`…) — **không** expose `DbSet` lên Application

### Domain rule đặt ở đâu?

| Mức độ | Nơi đặt |
|---|---|
| Rule gắn entity | Method trên entity (vd. `EnrollStudent()`) |
| Rule phức tạp nhiều entity | `Domain/Services/` hoặc Service (Application) |
| Validate input API | Application Validator (FluentValidation) |

---

## TuteClass.Application

Use case gom theo **Application Service** từng module. Ví dụ module **Users**:

```text
Application/Services/Users/
  IUserProfileService.cs
  UserProfileService.cs
  Models/
    UserProfileDto.cs
    UpdateMyProfileInput.cs
    ChangeAvatarInput.cs
    ChangePasswordInput.cs
  Validators/
    UpdateMyProfileValidator.cs
    ChangeAvatarValidator.cs
    ChangePasswordValidator.cs
```

**Quy ước:**

- Một module = một (hoặc vài) service interface + implementation.
- Input/DTO nằm `Services/{Module}/Models/`.
- Validator kế thừa `AbstractValidator<TInput>` — đặt trong `Services/{Module}/Validators/`.
- Service gọi `ValidateAndThrowAppAsync` (xem `Common/Validation/`) ở đầu method có input.
- Không trả entity Domain ra API — chỉ DTO.
- Ví dụ: `Services/Health/`, `Services/Auth/`, `Services/Users/`.

---

## TuteClass.Infrastructure

Implement **cách làm**: EF Core, HTTP client, Identity, file storage… Không chứa use case / business rule.

### Cấu trúc folder

```text
Infrastructure/
  Persistence/
    ApplicationDbContext.cs
    Configurations/{Module}/   # mirror Domain/Entities
    Interceptors/
    Migrations/
  Repositories/                # implement I*Repository (EF query)
  ExternalServices/Ai/
  Services/                    # ICurrentUser, IDateTime, IFileStorage impl
  Identity/, Caching/, Messaging/…  # sau
  DependencyInjection.cs
```

### EF Configuration

Mỗi entity = 1 file `{Entity}Configuration.cs` trong `Configurations/{Module}/`:

| Quy tắc | Chi tiết |
|---|---|
| Fluent API only | Không Data Annotation trên Domain entity |
| Index + soft-delete filter | `HasFilter("\"IsDeleted\" = false")` |
| FK | Mặc định `DeleteBehavior.Restrict`. Cascade chỉ dành cho các quan hệ phụ thuộc được liệt kê trong Database Design §19.1 |
| Tên bảng/index | Khớp [TuteClass_Database_Design.md](TuteClass_Database_Design.md) |
| Migration | Commit cùng PR; không sửa migration đã merge |

Ví dụ: `Persistence/Configurations/Classes/ClassEntityConfiguration.cs`.

### DbContext & Interceptor

- `ApplicationDbContext` implement `IUnitOfWork` (`SaveChangesAsync` và transaction callback không lộ kiểu EF). Dùng transaction callback khi một use case phải kiểm tra rồi ghi atomically.
- Soft-delete global query filter đặt ở DbContext
- `AuditableEntityInterceptor` tự set `CreatedAt`, `UpdatedAt`, `CreatedByUserId`, `UpdatedByUserId` theo base entity — Service **không** set tay audit field trên entity kế thừa `SoftDeletableEntity`.
- Ngoại lệ: entity hard-delete (`ClassNote`, `ClassTodo`), outbox/log không kế thừa base và timestamp nghiệp vụ (`JoinedAt`, `SubmittedAt`, `GradesPublishedAt`, `UpdatedAt` trong rubric JSON) được quản lý riêng. `ClassInvitation.CreatedByUserId` là FK nghiệp vụ bắt buộc chỉ người tạo lời mời, không thuộc `AuditableEntity`. Worker import có thể truyền `CreatedByUserId` của người khởi tạo vì worker không có JWT.
- **EF chỉ nằm ở Infrastructure** — Application không reference package EF

Đăng ký DI trong `Infrastructure/DependencyInjection.cs`:

```csharp
services.AddDbContext<ApplicationDbContext>(...);
services.AddScoped<IUnitOfWork>(sp => sp.GetRequiredService<ApplicationDbContext>());
services.AddScoped<IUserRepository, UserRepository>();
```

### Repository (bắt buộc để truy cập DB từ Application)

| Thành phần | Vị trí |
|---|---|
| `IUserRepository`, `IClassRepository`… | `Application/IRepository/` |
| `UserRepository`, `ClassRepository`… | `Infrastructure/Repositories/` |
| `IUnitOfWork` | `Application/Common/Interfaces/` — commit thay đổi |
| Generic `IRepository<T>` | **Không dùng** |

Service **không** `using Microsoft.EntityFrameworkCore`. Mọi `Include` / query EF nằm trong repository impl.

### External Services

- Implement interface từ Application (vd. `IAiService` → `AiServiceClient`)
- Config qua `IOptions<T>` + `appsettings.json`
- Inject `ILogger<T>` — không log secret/API key
- AI logic/prompt nằm repo Git riêng — Infrastructure chỉ gọi HTTP

### Services (stub / impl)

| Interface (Application) | Impl (Infrastructure) |
|---|---|
| `IDateTime` | `SystemDateTime` |
| `ICurrentUser` | `CurrentUserStub` → sau: đọc JWT |
| `IFileStorage` | `LocalFileStorage` (wwwroot/uploads) → sau: Cloudinary |

---

## TuteClass.API

Cổng HTTP: nhận request → gọi Application Service → trả response. **Mỏng** — không business logic.

### Cấu trúc folder

```text
API/
  Controllers/       # REST endpoint theo module
  Contracts/{Module}/  # Request body HTTP (bind JSON) — không đặt chung file Controller
  Middlewares/       # ExceptionHandlingMiddleware…
  Hubs/              # SignalR (sau)
  Program.cs
  DependencyInjection.cs
  appsettings.json
```

### Contracts (request HTTP)

| Quy tắc | Chi tiết |
|---|---|
| Vị trí | `API/Contracts/{Module}/` — mirror module (`Users`, `Auth`, `Classes`…) |
| Mục đích | Shape JSON từ FE (`[FromBody]`, form…) — **presentation layer** |
| Không nhầm với Application DTO | Response/input: `Application/Services/{Module}/Models/` |
| Controller map sang Service | Request → Service input; không validate business rule ở đây |

Ví dụ: `Contracts/Users/UpdateMyProfileRequest.cs` + `Controllers/UsersController.cs`.

### Controller — pattern chuẩn

| Quy tắc | Chi tiết |
|---|---|
| `sealed class` | Không cần kế thừa controller |
| Inject service interface | `IUserProfileService`, `IAuthService`… — không inject `DbContext` |
| Route | `api/[controller]` hoặc `api/classes` |
| Trả DTO/Response từ Application | Không trả entity Domain |
| `[ProducesResponseType]` | Khai báo status code cho Swagger |
| `CancellationToken` | Luôn truyền vào service method |

```csharp
[ApiController]
[Route("api/users")]
public sealed class UsersController(IUserProfileService userProfileService) : ControllerBase
{
    [HttpGet("me")]
    public async Task<ActionResult<UserProfileDto>> GetMyProfile(CancellationToken ct)
    {
        return Ok(await userProfileService.GetMyProfileAsync(ct));
    }
}
```

**Không làm trong Controller:**

- Query EF / `_context.Classes.Where(...)`
- Validate business rule — để Validator + Service
- Try/catch từng action — dùng `ExceptionHandlingMiddleware`

### Pipeline (`Program.cs`)

```csharp
builder.Services.AddApplication();
builder.Services.AddInfrastructure(builder.Configuration);
builder.Services.AddApiServices();

app.UseMiddleware<ExceptionHandlingMiddleware>();
app.UseHttpsRedirection();
// app.UseAuthentication(); app.UseAuthorization();  // sau
app.MapControllers();
```

API chỉ đăng ký presentation (Swagger, Controllers, auth policy). Không đăng ký DbContext ở đây.

### Logging ở API

- Middleware: log exception (`LogError`)
- Controller: hạn chế log — logic quan trọng log ở Service/Infrastructure
- Không log body chứa password/token

---

## Repository và Interface

| Thành phần | Vị trí |
|---|---|
| `IUnitOfWork`, `IAiService`, `ICurrentUser`, `IPasswordHasher`, `IFileStorage`… | `Application/Common/Interfaces/` |
| `IUserRepository`, `IClassRepository`… | `Application/IRepository/` |
| Repo impl | `Infrastructure/Repositories/` |

- Interface ở Application; implementation + EF ở Infrastructure.
- Không dùng generic `IRepository<T>`.
- Feature mới cần đọc/ghi DB → thêm method vào repo cụ thể (hoặc tạo repo mới), **không** inject DbContext vào Service.

## Validation

- Validator nằm `Services/{Module}/Validators/` (vd. `UpdateMyProfileValidator.cs`).
- Service gọi `ValidateAndThrowAppAsync` ở đầu method (FluentValidation scan theo assembly khi DI). Ngoại lệ publication replay: kiểm tra quyền và trả kết quả đã phát hành trước khi validate settings mới, để giữ tính idempotent.
- API **không** validate business rule — chỉ model binding cơ bản nếu cần.

## Logging (ILogger)

- Dùng **`ILogger<T>`** (Abstractions) — **được phép trong Application và Infrastructure** (không phải EF).
- Inject qua constructor (primary constructor OK).
- **Nên log:** exception, thao tác quan trọng, gọi external service, cảnh báo config thiếu.
- **Không log:** password, token, secret.
- Domain **không** dùng `ILogger`.
- Ví dụ: Service `ChangePassword`, `ExceptionHandlingMiddleware`, `AiServiceClient`.
- Config log level: `src/TuteClass.API/appsettings.json`.

## Migration

- Đổi entity/config → `dotnet ef migrations add ...` → commit migration cùng PR.
- Bắt buộc tạo migration bằng lệnh EF CLI; không tạo thủ công file migration/designer, không viết lại hoặc gộp nội dung migration đã sinh. Nếu kết quả sai, sửa model/snapshot nền, dùng `dotnet ef migrations remove` cho migration chưa áp dụng rồi chạy `dotnet ef migrations add` lại.
- Cập nhật [TuteClass_Database_Design.md](TuteClass_Database_Design.md) khi schema thay đổi.
- Không sửa migration đã merge trên máy người khác — tạo migration mới.
- Sau khi pull code: chạy `database update` trước khi chạy API.
- Chi tiết lệnh: section **Làm việc với EF Core Migration** trong [README.md](../README.md).

## Git

- Branch / commit: [GIT_WORKFLOW.md](GIT_WORKFLOW.md).

## Unit test (xUnit + Moq)

### Test project

| Project | Vị trí | Test gì |
|---|---|---|
| `TuteClass.Application.UnitTests` | `tests/TuteClass.Application.UnitTests/` | Service, Validator |

Chạy toàn bộ test:

```bash
dotnet test tests/TuteClass.Application.UnitTests
```

Packages: **xUnit**, **Moq**, **FluentAssertions**.

### Tổ chức folder (mirror Application)

```text
tests/TuteClass.Application.UnitTests/
  Services/
    Users/
      UserProfileServiceTests.cs
      UserProfileValidatorTests.cs
    Auth/
      AuthServiceTests.cs
    Health/
      HealthServiceTests.cs
  TestHelpers/
    MockCurrentUser.cs
```

**Quy ước:**

- File test: `{ClassName}Tests.cs` (vd. `UserProfileServiceTests.cs`).
- Folder mirror `Application/Services/{Module}/`.
- Feature PR nên có test Service (+ Validator nếu có).
- Branch: `test/studentid-test-case-name` — commit: `[DE180995] test: add UserProfileService tests`.

### Mock dependencies

Service inject `IUserRepository`, `IUnitOfWork`, `ICurrentUser`… — mock bằng **Moq** (không mock `DbSet`/EF):

```csharp
var users = new Mock<IUserRepository>();
users.Setup(x => x.GetByIdAsync(userId, It.IsAny<CancellationToken>())).ReturnsAsync(user);

var uow = new Mock<IUnitOfWork>();
var sut = new UserProfileService(users.Object, uow.Object, currentUser, ...);
```

Helper: `TestHelpers/MockCurrentUser.cs`.

### Test mẫu trong repo

| File | Mục đích |
|---|---|
| `Services/Health/HealthServiceTests.cs` | Service đơn giản (template) |
| `Services/Users/UserProfileServiceTests.cs` | Profile / password / avatar / sessions |
| `Services/Auth/AuthServiceTests.cs` | Register / login / email flows |

### Nên test / không test

| Nên test | Không cần unit test |
|---|---|
| Service (happy path, not found, unauthorized…) | Controller mỏng (chỉ gọi Service) |
| Validator rules | Auto-generated migration |
| | EF mapping / repository impl cần kiểm tra bằng persistence/integration tests |

Hiện tại project này cũng chứa `Infrastructure/` và `API/` tests, gồm EF InMemory và PostgreSQL integration tests cho Assignments/Subscriptions. PostgreSQL tests dùng database test riêng qua `ANTICHEAT_TEST_CONNECTION` và `SUBSCRIPTION_TEST_CONNECTION`; chỉ đặt `SKIP_POSTGRES_TESTS=1` khi chủ động bỏ qua và phải báo rõ số test bị skip. Không dùng database ứng dụng để kiểm thử migration.

---

## Luồng làm feature mới (4 tầng)

```text
1. Domain         → Entity (+ rule nếu có)
2. Infrastructure → Configuration + Migration
3. Application    → Service + Models + Validators
4. API            → Contracts (request HTTP) + Controller gọi Service
```

Ví dụ **UpdateMyProfile**:

| Tầng | File |
|---|---|
| Application | `Services/Users/UserProfileService.cs`, `Models/`, `Validators/` |
| API | `Contracts/Users/UpdateMyProfileRequest.cs`, `Controllers/UsersController.cs` |

Input shape errors use Application `ValidationException`: HTTP 400, `code=ValidationFailed`, field messages in `errors`. Business-state errors retain their existing codes. Publication replay keeps ignoring new settings after ownership checks.
