# Quy chuẩn code — TuteClass Backend

Tài liệu hướng dẫn cách viết code đúng tầng, CQRS, validation, logging và đồng bộ tài liệu.

## Đồng bộ tài liệu (bắt buộc khi PR)

| Thay đổi | Phải cập nhật |
|---|---|
| Schema DB (entity, bảng, quan hệ, migration) | [TuteClass_Database_Design.md](TuteClass_Database_Design.md) |
| Thêm/thay công nghệ, package, service mới | [TECH_STACK.md](TECH_STACK.md) |
| Thay đổi cấu trúc folder / dependency rule | [STRUCTURE.md](STRUCTURE.md) |

**PR có thay đổi DB hoặc tech mà không cập nhật doc tương ứng → chưa đạt review.**

## Quy tắc phân tầng (Clean Architecture)

```text
API --> Application <-- Infrastructure
              |
           Domain
```

| Tầng | Được làm | Không được làm |
|---|---|---|
| **Domain** | Entity, enum, domain rule | EF, HTTP, MediatR, ILogger |
| **Application** | CQRS, Validator, Interface (port), DTO | DbContext trực tiếp, HttpClient |
| **Infrastructure** | DbContext, repo impl, HttpClient, Identity | Business rule, Controller |
| **API** | Controller, middleware, map request/response | Logic nghiệp vụ, query EF |

Chi tiết folder: [STRUCTURE.md](STRUCTURE.md).

## TuteClass.Domain

Lõi nghiệp vụ thuần — entity, rule, enum, domain event. **Không reference** project nào khác.

### Cấu trúc folder

```text
Domain/
  Common/              # SoftDeletableEntity, AuditableEntity, IDomainEvent
  Entities/{Module}/   # Users, Classes, Assignments…
  Enums/               # Status, RoleType… (khi cần)
  ValueObjects/        # (khi cần)
  Events/              # Domain event class
  Exceptions/          # Domain exception
  GlobalUsings.cs
```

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

### Được làm / không được làm

| Được | Không được |
|---|---|
| Property, navigation, method domain rule | `DbContext`, `IQueryable`, LINQ EF |
| `AddDomainEvent()` khi có sự kiện nghiệp vụ | `ILogger`, `HttpClient`, MediatR |
| Enum / Value Object | FluentValidation (thuộc Application) |

### Khi thêm entity mới

1. Tạo class trong `Entities/{Module}/`
2. Cập nhật [TuteClass_Database_Design.md](TuteClass_Database_Design.md)
3. Tạo EF Configuration + migration ở **Infrastructure**
4. Thêm `DbSet<>` vào `IApplicationDbContext` (Application)

### Domain rule đặt ở đâu?

| Mức độ | Nơi đặt |
|---|---|
| Rule gắn entity | Method trên entity (vd. `EnrollStudent()`) |
| Rule phức tạp nhiều entity | `Domain/Services/` hoặc Handler (Application) |
| Validate input API | Application Validator (FluentValidation) |

---

## TuteClass.Application

Cấu trúc **vertical slice** theo module. Ví dụ feature **Classes**:

```text
Application/Features/Classes/
  Commands/
    CreateClass/
      CreateClassCommand.cs
      CreateClassHandler.cs
      CreateClassValidator.cs
    UpdateClass/
    DeleteClass/
  Queries/
    GetClassById/
      GetClassByIdQuery.cs
      GetClassByIdHandler.cs
    GetAllClasses/
  DTOs/
    ClassDto.cs
    ClassDetailDto.cs
```

**Quy ước:**

- Mỗi use case = 1 folder con (`CreateClass/`, `GetClassById/`).
- Command/Query implement `IRequest<TResponse>`.
- Handler implement `IRequestHandler<TRequest, TResponse>`.
- Validator kế thừa `AbstractValidator<TCommand>` — đặt **cùng folder** Command/Query (không gom vào `Common/Validators`).
- Rule dùng chung nhiều use case → tách helper/extension trong `Common/Validation/`.
- DTO đặt trong `Features/{Module}/DTOs/` — không trả entity ra API.
- Ví dụ có sẵn: `Features/Health/Queries/Ping/` + `HealthController`.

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
    Repositories/              # chỉ khi query phức tạp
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
| FK | `DeleteBehavior.Restrict` — tránh cascade xóa nhầm |
| Tên bảng/index | Khớp [TuteClass_Database_Design.md](TuteClass_Database_Design.md) |
| Migration | Commit cùng PR; không sửa migration đã merge |

Ví dụ: `Persistence/Configurations/Classes/ClassEntityConfiguration.cs`.

### DbContext & Interceptor

- `ApplicationDbContext` implement `IApplicationDbContext`
- Soft-delete global query filter đặt ở DbContext
- `AuditableEntityInterceptor` tự set `CreatedAt`, `UpdatedByUserId` — Handler **không** set tay audit field

Đăng ký DI trong `Infrastructure/DependencyInjection.cs`:

```csharp
services.AddDbContext<ApplicationDbContext>(...);
services.AddScoped<IApplicationDbContext>(sp => sp.GetRequiredService<ApplicationDbContext>());
```

### Repository

| Trường hợp | Cách làm |
|---|---|
| CRUD đơn | Handler dùng `IApplicationDbContext` |
| Query phức tạp | `IClassRepository` (Application) → `ClassRepository` (Infrastructure) |
| Generic `IRepository<T>` | **Không dùng** |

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
| `IFileStorage` | `FileStorageStub` → sau: Cloudinary |

---

## TuteClass.API

Cổng HTTP: nhận request → gọi MediatR → trả response. **Mỏng** — không business logic.

### Cấu trúc folder

```text
API/
  Controllers/       # REST endpoint theo module
  Middlewares/       # ExceptionHandlingMiddleware…
  Hubs/              # SignalR (sau)
  Program.cs
  DependencyInjection.cs
  appsettings.json
```

### Controller — pattern chuẩn

| Quy tắc | Chi tiết |
|---|---|
| `sealed class` | Không cần kế thừa controller |
| Inject `ISender` (MediatR) | Không inject `DbContext`, Handler trực tiếp |
| Route | `api/[controller]` hoặc `api/classes` |
| Trả DTO/Response từ Application | Không trả entity Domain |
| `[ProducesResponseType]` | Khai báo status code cho Swagger |
| `CancellationToken` | Luôn truyền vào `sender.Send(..., ct)` |

Ví dụ: `Controllers/HealthController.cs`.

```csharp
[ApiController]
[Route("api/[controller]")]
public sealed class ClassesController(ISender sender) : ControllerBase
{
    [HttpPost]
    [Authorize(Roles = "Teacher")]
    [ProducesResponseType(typeof(Guid), StatusCodes.Status201Created)]
    public async Task<ActionResult<Guid>> Create(CreateClassCommand command, CancellationToken ct)
    {
        var id = await sender.Send(command, ct);
        return CreatedAtAction(nameof(GetById), new { id }, id);
    }
}
```

**Không làm trong Controller:**

- Query EF / `_context.Classes.Where(...)`
- Validate business rule — để Validator + Handler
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
- Controller: hạn chế log — logic quan trọng log ở Handler/Infrastructure
- Không log body chứa password/token

---

## Repository và Interface

| Thành phần | Vị trí |
|---|---|
| `IApplicationDbContext`, `IAiService`, `ICurrentUser`… | `Application/Common/Interfaces/` |
| `IClassRepository`… (chỉ khi query phức tạp) | `Application/Common/IRepository/` |
| `ClassRepository` impl | `Infrastructure/Persistence/Repositories/` |
| CRUD đơn giản | Dùng `IApplicationDbContext` trong Handler |

Interface đăng ký ở Application; implementation đăng ký ở `Infrastructure/DependencyInjection.cs`.
Không dùng generic `IRepository<T>`.

## Validation

- Validator nằm cùng folder Command/Query (vd. `CreateClassValidator.cs`).
- Pipeline `ValidationBehavior` chạy trước Handler (FluentValidation scan theo assembly).
- API **không** validate business rule — chỉ model binding cơ bản nếu cần.

## Logging (ILogger)

- Dùng **`ILogger<T>`** mặc định ASP.NET Core (inject qua constructor).
- **Nên log:** exception, thao tác quan trọng, gọi external service, cảnh báo config thiếu.
- **Không log:** password, token, secret.
- Ví dụ: `ExceptionHandlingMiddleware`, `AiServiceClient`.
- Config log level: `src/TuteClass.API/appsettings.json`.

## Migration

- Đổi entity/config → `dotnet ef migrations add ...` → commit migration cùng PR.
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
| `TuteClass.Application.UnitTests` | `tests/TuteClass.Application.UnitTests/` | Handler, Validator, Behavior |

Chạy toàn bộ test:

```bash
dotnet test tests/TuteClass.Application.UnitTests
```

Packages: **xUnit**, **Moq**, **MockQueryable.Moq** (mock `DbSet`), **FluentAssertions**.

### Tổ chức folder (mirror Application)

```text
tests/TuteClass.Application.UnitTests/
  Features/
    Classes/
      Commands/
        CreateClass/
          CreateClassHandlerTests.cs
          CreateClassValidatorTests.cs
      Queries/
        GetClassById/
          GetClassByIdHandlerTests.cs
  Common/
    Behaviors/
      ValidationBehaviorTests.cs
  TestHelpers/
    MockDbContextFactory.cs
```

**Quy ước:**

- File test: `{ClassName}Tests.cs` (vd. `CreateClassHandlerTests.cs`).
- Folder mirror `Application/Features/{Module}/Commands|Queries/{UseCase}/`.
- Feature PR nên có test Handler (+ Validator nếu có).
- Branch: `test/studentid-test-case-name` — commit: `[DE180995] test: add CreateClass handler tests`.

### Mock dependencies

Handler thường inject `IApplicationDbContext`, `ICurrentUser`, repo… — mock bằng **Moq**:

```csharp
var context = MockDbContextFactory.Create();
context.Setup(x => x.Classes).Returns(MockDbContextFactory.CreateDbSet(classes).Object);

var handler = new CreateClassHandler(context.Object, currentUserMock.Object);
```

Helper có sẵn: `TestHelpers/MockDbContextFactory.cs`.

### Test mẫu trong repo

| File | Mục đích |
|---|---|
| `Features/Health/Queries/Ping/PingQueryHandlerTests.cs` | Handler đơn giản (template) |
| `Common/Behaviors/ValidationBehaviorTests.cs` | Pipeline validation |
| `TestHelpers/MockDbContextFactory.cs` | Mock DbContext / DbSet |

### Nên test / không test

| Nên test | Không cần unit test |
|---|---|
| Handler (happy path, not found, unauthorized…) | Controller mỏng (chỉ gọi MediatR) |
| Validator rules | Auto-generated migration |
| `ValidationBehavior` | EF mapping chi tiết (dùng integration test sau) |

Integration test (Infrastructure/API + DB thật) sẽ bổ sung sau — không nằm trong project này.

---

## Luồng làm feature mới (4 tầng)

```text
1. Domain         → Entity (+ rule nếu có)
2. Infrastructure → Configuration + Migration
3. Application    → Command/Query/Handler/Validator/DTO
4. API            → Controller gọi ISender.Send()
```

Ví dụ **CreateClass**:

| Tầng | File |
|---|---|
| Domain | `Entities/Classes/ClassEntity.cs` |
| Infrastructure | `Configurations/Classes/ClassEntityConfiguration.cs` + migration |
| Application | `Features/Classes/Commands/CreateClass/*` |
| API | `Controllers/ClassesController.cs` |
