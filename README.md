# TuteClass Backend

Backend API cho nền tảng quản lý lớp học thêm **TuteClass** (TCMS) — ASP.NET Core 8, Clean Architecture, Application Services, PostgreSQL.

## Tài liệu liên quan

| File | Nội dung |
|---|---|
| [docs/TECH_STACK.md](docs/TECH_STACK.md) | Công nghệ và mục đích sử dụng |
| [docs/STRUCTURE.md](docs/STRUCTURE.md) | Vai trò từng tầng / folder |
| [docs/AUTHENTICATION_REQUIREMENTS.md](docs/AUTHENTICATION_REQUIREMENTS.md) | Business rules cho Authentication |
| [docs/TuteClass_Database_Design.md](docs/TuteClass_Database_Design.md) | Thiết kế database |
| [docs/GIT_WORKFLOW.md](docs/GIT_WORKFLOW.md) | Quy ước branch / commit |
| [docs/CODING_STANDARDS.md](docs/CODING_STANDARDS.md) | Quy chuẩn code |

## Yêu cầu môi trường

- [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0)
- [Docker Desktop](https://www.docker.com/) (khuyến nghị — chạy PostgreSQL/Redis)
- `dotnet-ef` 8.x:

```bash
dotnet tool install --global dotnet-ef --version 8.0.11
```

## Cấu trúc solution

```text
BackEnd/
  TuteClass.sln
  src/
    TuteClass.Domain/          # Entities, domain rules
    TuteClass.Application/     # Application Services, ports, validators
    TuteClass.Infrastructure/  # EF Core, external services
    TuteClass.API/             # Controllers, Contracts, middleware, host
  docker-compose.yml
```

Chi tiết folder: xem [docs/STRUCTURE.md](docs/STRUCTURE.md).

```text
API --> Application <-- Infrastructure
              |
           Domain
```

## Setup lần đầu

### 1. Clone và restore

```bash
git clone https://github.com/TuTeClassSE26/BackEnd.git
cd BackEnd
dotnet restore
```

### 2. Cấu hình local

`.env` và `appsettings.Development.json` **không commit** (đã gitignore). Copy `.env.example` để tạo cấu hình local:

```bash
# Windows (PowerShell)
Copy-Item .env.example .env

# macOS / Linux
cp .env.example .env
```

JWT signing key cho local development phải được lưu bằng .NET User Secrets, không ghi vào file cấu hình:

```bash
dotnet user-secrets set "JwtSettings:SecretKey" "<REQUIRED>" --project src/TuteClass.API
```

Thay placeholder bằng secret ngẫu nhiên của riêng máy bạn. Không commit hoặc chia sẻ giá trị này.

Connection string mẫu (Postgres map host port **5433**):

```text
Host=localhost;Port=5433;Database=TuteClassDb;Username=postgres;Password=12345678
```

Chỉnh password/port cho khớp máy bạn nếu khác.

Các key nhạy cảm như `GoogleOAuth__ClientId`, `Email__Password`, `POSTGRES_PASSWORD` cũng đặt trong `.env`. Docker Compose tự đọc file `.env` ở root repo.

### 3. Chạy PostgreSQL

```bash
docker compose up postgres -d
```

### 4. Apply migration

```bash
dotnet ef database update --project src/TuteClass.Infrastructure --startup-project src/TuteClass.API
```

Roles seed sẵn: `Admin`, `Teacher`, `Student`.

### 5. Chạy API

```bash
dotnet run --project src/TuteClass.API
```

| Mục | URL |
|---|---|
| Swagger | http://localhost:5261/swagger |
| Health ping | `GET` http://localhost:5261/api/health/ping |

## Docker Compose (full stack local)

Chạy API + PostgreSQL + Redis:

```bash
docker compose up --build
```

- API: http://localhost:8080
- Postgres (host): `localhost:5433`
- Redis: `localhost:6379`

**Lưu ý:** AI Service và RabbitMQ **không** nằm trong compose hiện tại.

## Làm việc với EF Core Migration

Migration nằm ở `src/TuteClass.Infrastructure/Persistence/Migrations`.
Luôn chạy lệnh từ thư mục gốc solution (`BackEnd/`).

### Thêm migration mới

Sau khi sửa entity / EF configuration:

```bash
dotnet ef migrations add <TenMigration> --project src/TuteClass.Infrastructure --startup-project src/TuteClass.API --output-dir Persistence/Migrations
```

Ví dụ: `AddRefreshTokenExpiry`.

### Apply migration lên database

```bash
dotnet ef database update --project src/TuteClass.Infrastructure --startup-project src/TuteClass.API
```

### Xem danh sách migration

```bash
dotnet ef migrations list --project src/TuteClass.Infrastructure --startup-project src/TuteClass.API
```

### Rollback 1 migration (về migration trước)

```bash
dotnet ef database update <TenMigrationTruocDo> --project src/TuteClass.Infrastructure --startup-project src/TuteClass.API
```

### Xóa migration chưa apply (mới tạo nhầm)

```bash
dotnet ef migrations remove --project src/TuteClass.Infrastructure --startup-project src/TuteClass.API
```

### Quy ước migration

- Đổi schema qua **entity + configuration + migration**, không sửa tay DB production.
- Commit file migration cùng PR thay đổi model.
- Không sửa migration đã merge / đã `database update` trên máy người khác — tạo migration mới.
- Sau khi pull code: chạy `database update` trước khi chạy API.

## Quy ước nhóm

- Git: xem [docs/GIT_WORKFLOW.md](docs/GIT_WORKFLOW.md) (branch + commit).
- Code: xem [docs/CODING_STANDARDS.md](docs/CODING_STANDARDS.md) (phân tầng, Application Services, logging, unit test).
- Chạy test: `dotnet test tests/TuteClass.Application.UnitTests`
- Không commit `.env`, `.env.*`, `appsettings.json`, `appsettings.Development.json` nếu chứa secret local.
- Feature mới: Service trong `Application/Services/{Module}/` (+ Models, Validators).
- Persistence: dùng `IUnitOfWork` + specific repository (`IUserRepository`…). Không expose `DbSet` lên Application.
