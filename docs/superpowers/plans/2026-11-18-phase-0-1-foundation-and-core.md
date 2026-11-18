# เฟส 0–1: โครงโปรเจกต์และแกนหลัก — Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** ตั้งโครงโปรเจกต์ทั้งระบบ (Docker, backend, frontend, ชุดทดสอบ) และส่งมอบแกนหลักที่ใช้งานได้จริง: ล็อกอิน + สิทธิ์ 3 บทบาท, ข้อมูลหลัก, ทะเบียนทรัพย์สิน (ค้นหา/กรอง/สแกน QR กรอกฟอร์ม), Audit Log

**Architecture:** ASP.NET Core minimal API แบบ modular monolith (โมดูลละโฟลเดอร์ใต้ `Modules/`) + EF Core/PostgreSQL, Audit Log ผ่าน EF interceptor, log ไป Loki ผ่าน Serilog; React SPA (Vite) คุยกับ API ผ่าน Vite proxy `/api` ใช้ access token ใน memory + refresh token ใน cookie HttpOnly

**Tech Stack:** .NET 10, EF Core 10 + Npgsql, FluentValidation, Serilog (+ Grafana Loki sink), BCrypt.Net-Next, xUnit 2.9 + FluentAssertions 7 + Testcontainers + Respawn; React 19 + TypeScript + Vite + Tailwind CSS 4, React Router 7, TanStack Query 5, React Hook Form 7 + Zod 4, Vitest + Testing Library; Docker Compose (Postgres 16, Loki, Grafana)

**Spec:** `docs/superpowers/specs/2026-11-18-it-asset-management-design.md` (แผนนี้ครอบคลุมเฟส 0 และ 1 ใน §13)

## Global Constraints

- .NET 10 (SDK 10.0.404 ติดตั้งแล้ว), PostgreSQL 16 (`postgres:16-alpine`), React + TypeScript (Vite) + Tailwind CSS
- REST prefix `/api/v1`; ทุก endpoint group มี `.WithTags("<Module>")` (ใช้จัดโฟลเดอร์ใน Postman)
- รายการแบ่งหน้า: `{ items, page, pageSize, total }`; `page` ค่าเริ่ม 1 (ต่ำกว่า 1 → 1), `pageSize` ค่าเริ่ม 20 (ต่ำกว่า 1 → 20, เกิน 500 → 500)
- Error: RFC 7807 ProblemDetails + `errors` รายฟิลด์ (key เป็น camelCase, ข้อความไทย) + `traceId` (= `Activity.Current.TraceId` ตัวเดียวกับที่ log ลง Loki)
- JSON: camelCase; enum เป็น UPPER_SNAKE string (`IN_USE`, `ADMIN`, `LOGIN_FAILED`) ไม่รับค่าตัวเลข; `DateOnly` = `yyyy-MM-dd`; เวลาเป็น UTC ISO-8601
- Query string ที่เป็น enum รับเป็น `string` แล้วแปลงด้วย `UpperSnake.TryParse` (minimal API ไม่ใช้ JSON converter กับ query)
- DB: ชื่อ snake_case; enum เก็บเป็น text UPPER_SNAKE; เวลา `timestamptz` UTC; เงิน `numeric(14,2)`; ทุก FK เป็น `ON DELETE RESTRICT`
- Backend ตั้ง `CultureInfo.DefaultThreadCurrentCulture/UICulture = InvariantCulture` ตอนเริ่ม — เครื่อง Windows ภาษาไทยใช้ปฏิทินพุทธ ห้าม parse/format วันที่ด้วย culture ของ OS; frontend ระบุ `'th-TH'` ทุกครั้งที่แสดงผล
- UI ภาษาไทยทั้งหมด; วันที่แสดง พ.ศ.; เก็บเป็น ISO ค.ศ.
- ความปลอดภัย: access token JWT 15 นาที; refresh token 7 วัน ใน cookie `itasset_rt` HttpOnly + Secure + SameSite=Strict, path `/api/v1/auth`, หมุนทุกครั้ง, เก็บเป็น SHA-256 hash; BCrypt work factor 12; รหัสผ่าน ≥ 8 ตัว; ผิด 5 ครั้งล็อก 15 นาที; ครั้งแรกบังคับเปลี่ยน; `/auth/login` จำกัด 10 ครั้ง/นาที/IP
- ห้าม log รหัสผ่าน, token, license key; Audit mask `PasswordHash`, `LicenseKey` เป็น `"***"`
- รหัสทรัพย์สิน `IT-000123` (6 หลัก); QR ของระบบ = `https://<host>/a/IT-000123`
- สถานะทรัพย์สิน `IN_USE | SPARE | REPAIR | DISPOSED`; ไม่ลบทรัพย์สินจริง; ฟอร์มแก้ไขไม่มี status/ผู้ถือ/สถานที่/หน่วยงาน
- บทบาท `ADMIN | STAFF | USER` ตามตาราง spec §6; policy `Admin` = ADMIN, `Staff` = ADMIN หรือ STAFF
- เวลา "วันนี้" ทางธุรกิจคิดตาม `Asia/Bangkok` (`BangkokTime.Today(TimeProvider)`); ทุกโค้ดอ่านเวลาจาก `TimeProvider` ที่ inject (ห้าม `DateTime.UtcNow`)

### ข้อความมาตรฐาน (`Infrastructure/Errors/Messages.cs` — เทสต์ assert ตามนี้)

| ค่าคงที่ | สถานะ | `detail` |
|---|---|---|
| `InvalidCredentials` | 401 | ชื่อผู้ใช้หรือรหัสผ่านไม่ถูกต้อง |
| `AccountLocked` | 401 | บัญชีถูกล็อกชั่วคราว กรุณาลองใหม่ภายหลัง |
| `Unauthenticated` | 401 | กรุณาเข้าสู่ระบบ |
| `Forbidden` | 403 | คุณไม่มีสิทธิ์ดำเนินการนี้ |
| `PasswordChangeRequired` | 403 (+ `code: "PASSWORD_CHANGE_REQUIRED"`) | กรุณาเปลี่ยนรหัสผ่านก่อนใช้งาน |
| `NotFound` | 404 | ไม่พบข้อมูล |
| `ValidationFailed` | 400 | ข้อมูลไม่ถูกต้อง |
| `ConcurrencyConflict` | 409 | ข้อมูลถูกแก้ไขโดยผู้อื่น กรุณาโหลดใหม่ |
| `Duplicate` | 409 | ข้อมูลซ้ำกับที่มีอยู่แล้ว |
| `InUse` | 409 | ข้อมูลนี้ถูกใช้งานอยู่ ไม่สามารถลบได้ (ให้ปิดใช้งานแทน) |
| `RateLimited` | 429 | เข้าสู่ระบบบ่อยเกินไป กรุณารอสักครู่ |
| `Internal` | 500 | เกิดข้อผิดพลาดภายในระบบ กรุณาติดต่อผู้ดูแลระบบพร้อมรหัสอ้างอิง |
| `AssetDisposedLocked` | 409 | ทรัพย์สินถูกจำหน่ายแล้ว ไม่สามารถแก้ไขได้ |
| `CannotChangeSelf` | 409 | ไม่สามารถเปลี่ยนบทบาทหรือปิดใช้งานบัญชีของตนเองได้ |

## Review Focus

1. Serial / คำค้นที่มีช่องว่างหรือตัวพิมพ์เล็ก-ใหญ่ต่างกัน (`" 4ce509c1px "`) ต้องตรวจซ้ำและค้นเจอ `4CE509C1PX` → Task 10 (ตรวจซ้ำ), Task 11 (ค้นหา)
2. ข้อความ QR จากเครื่องอ่าน/โปรแกรมอื่น: `\r\n`, colon แบบเต็มความกว้าง `：`, บรรทัดว่างเกิน, ช่องว่างท้ายบรรทัด → ผลเหมือนเดิม → Task 12
3. Access token หมดอายุ (15 นาที) ระหว่างเจ้าหน้าที่กรอกฟอร์มยาว → กดบันทึกแล้ว refresh อัตโนมัติและสำเร็จ ฟอร์มไม่หาย → Task 16
4. ผู้ดูแลปิดใช้งานหรือรีเซ็ตรหัสผ่านผู้ใช้ที่ล็อกอินค้างอยู่ → refresh ของผู้ใช้นั้นต้องล้มเหลว (เซสชันจบภายใน 15 นาที) → Task 7
5. วันที่จัดซื้อตรงรอยต่อปีงบ (30 ก.ย. / 1 ต.ค.) → ท้ายเลขครุภัณฑ์ `/68` กับ `/69` → Task 11

## นอกขอบเขตแผนนี้ (อยู่ในแผนเฟสถัดไป)

มอบหมาย/โอนย้าย/ยืม-คืน/ซ่อม (P2); จำหน่าย, view ค่าเสื่อม, แจ้งเตือน + กระดิ่ง + อีเมล + MailHog, หน้าตั้งค่าระบบ (P3); report-service, แดชบอร์ด, Grafana dashboard, พิมพ์ฉลาก QR (P4); ตรวจนับ (P5); test script รายคำขอใน Postman (สัปดาห์ 11–12)

## File Structure

```
/.config/dotnet-tools.json                 dotnet-ef (local tool)
/global.json                               pin SDK 10.0.404 (rollForward latestFeature)
/docker-compose.yml                        postgres, loki, grafana
/docker/grafana/provisioning/datasources/loki.yaml
/scripts/test.ps1                          รันเทสต์ backend + frontend
/scripts/postman-postprocess.mjs
/docs/postman/                             openapi.json, collection, environment
/backend/ItAsset.slnx
/backend/ItAsset.Api/
  Program.cs                               composition root เท่านั้น
  Infrastructure/
    Errors/      Messages.cs, Exceptions.cs (DomainException, NotFoundException, ValidationFailedException),
                 ExceptionMapping.cs, GlobalExceptionHandler.cs, ProblemDetailsSetup.cs
    Http/        ApiJson.cs, UpperSnake.cs, PageQuery.cs, PagedResult.cs, ValidationFilter.cs
    Logging/     LoggingSetup.cs
    Time/        BangkokTime.cs
    Text/        TextNormalize.cs
    Persistence/ AppDbContext.cs, Entity.cs, UpperSnakeEnumConverter.cs, StampInterceptor.cs, Migrations/
    Audit/       AuditLog.cs, AuditAction.cs, AuditInterceptor.cs, AuditWriter.cs
    Auth/        ICurrentUser.cs, HttpCurrentUser.cs, JwtOptions.cs, JwtTokenService.cs, PasswordHasher.cs,
                 Policies.cs, AuthSetup.cs, MustChangePasswordMiddleware.cs, RateLimiting.cs
    Seeding/     AdminBootstrapper.cs, DevSeeder.cs
  Modules/
    Health/      HealthEndpoints.cs
    Auth/        AuthEndpoints.cs, AuthService.cs, IAuthProvider.cs, LocalAuthProvider.cs, RefreshToken.cs, AuthDtos.cs, AuthValidators.cs
    Users/       User.cs, UserRole.cs, UsersEndpoints.cs, UsersService.cs, UserDtos.cs, UserValidators.cs
    MasterData/  MasterDataEndpoints.cs
                 Departments/ Locations/ Categories/ Vendors/ Contracts/   (Entity, Endpoints, Dtos, Validators ต่อโฟลเดอร์)
    Assets/      Asset.cs, AssetStatus.cs, AssetConfiguration.cs, AssetCodeGenerator.cs, GovAssetNumber.cs,
                 AssetsEndpoints.cs, AssetsService.cs, AssetListQuery.cs, AssetDtos.cs, AssetValidators.cs,
                 Qr/ QrTextParser.cs, ThaiDateParser.cs, QrParseResult.cs, QrMatchingService.cs, QrDtos.cs
    Me/          MeEndpoints.cs
    Audit/       AuditEndpoints.cs, AuditDtos.cs
/backend/ItAsset.Api.Tests/
  Infrastructure/ ApiFactory.cs, ApiCollection.cs, TestClock.cs, TestJson.cs, TestData.cs, HttpExtensions.cs
  <Module>/...Tests.cs  (โครงตามโมดูล)
/frontend/
  src/lib/        api.ts, dates.ts, labels.ts, crud.ts, forms.ts
  src/types/      api.ts
  src/auth/       AuthProvider.tsx, useAuth.ts, RequireAuth.tsx, RequireRole.tsx
  src/layout/     AppLayout.tsx, nav.ts
  src/components/ DataTable, Pagination, Modal, Field, ConfirmDialog, StatusBadge, SearchInput, QrScanDialog
  src/features/   auth/ masterdata/ users/ audit/ assets/ me/
```

---

## เฟส 0: โครงโปรเจกต์

### Task 1: โครง repo + Docker Compose

**Files:**
- Create: `.gitignore`, `docker-compose.yml`, `docker/grafana/provisioning/datasources/loki.yaml`, `README.md`

**Interfaces:**
- Produces: Postgres ที่ `localhost:5432` (db `itasset`, user `itasset`, password `itasset_dev`), Loki ที่ `http://localhost:3100`, Grafana ที่ `http://localhost:3000`

- [ ] **Step 1: เขียน `.gitignore`** ครอบคลุม `bin/ obj/ node_modules/ dist/ coverage/ .vs/ .idea/ *.user .env` (ยกเว้น `.env.example`)

- [ ] **Step 2: เขียน `docker-compose.yml`**
  - `postgres`: `postgres:16-alpine`, env ตาม Interfaces, port `5432:5432`, volume `pgdata`, healthcheck `pg_isready -U itasset -d itasset`
  - `loki`: `grafana/loki:3.4.2`, port `3100:3100`, command `-config.file=/etc/loki/local-config.yaml`
  - `grafana`: `grafana/grafana:11.5.2`, port `3000:3000`, env `GF_AUTH_ANONYMOUS_ENABLED=true`, `GF_AUTH_ANONYMOUS_ORG_ROLE=Admin` (คอมเมนต์ว่าใช้เฉพาะ dev), mount `./docker/grafana/provisioning:/etc/grafana/provisioning`, `depends_on: loki`

- [ ] **Step 3: เขียน datasource** `loki.yaml`: name `Loki`, type `loki`, url `http://loki:3100`, `isDefault: true`

- [ ] **Step 4: ตรวจว่าระบบขึ้น**

Run: `docker compose up -d` แล้ว `docker compose ps`
Expected: postgres `healthy`; `curl -s http://localhost:3100/ready` → `ready` (รอ ~15 วิ); `curl -s http://localhost:3000/api/datasources` → มี `"type":"loki"`

- [ ] **Step 5: README** หัวข้อ "สิ่งที่ต้องติดตั้ง" (Docker Desktop, .NET 10 SDK, Node 22) และ "เริ่มระบบ" (`docker compose up -d`) — Task 22 เติมส่วนที่เหลือ

- [ ] **Step 6: Commit**
```bash
git add .gitignore docker-compose.yml docker README.md
git commit -m "chore: add docker compose for postgres, loki, grafana"
```

### Task 2: โครง backend, error handling, logging, test harness

**Files:**
- Create: `global.json`, `backend/ItAsset.slnx`, `backend/ItAsset.Api/` (`ItAsset.Api.csproj`, `Program.cs`, `appsettings.json`, `appsettings.Development.json`, `Properties/launchSettings.json`)
- Create: `Infrastructure/Errors/*`, `Infrastructure/Http/*`, `Infrastructure/Logging/LoggingSetup.cs`, `Infrastructure/Time/BangkokTime.cs`, `Infrastructure/Persistence/AppDbContext.cs` (ยังไม่มี entity), `Modules/Health/HealthEndpoints.cs`
- Create: `backend/ItAsset.Api.Tests/` (`ItAsset.Api.Tests.csproj`, `Infrastructure/ApiFactory.cs`, `ApiCollection.cs`, `TestClock.cs`, `TestJson.cs`, `HttpExtensions.cs`)
- Test: `HealthTests.cs`, `Infrastructure/ExceptionMappingTests.cs`, `Infrastructure/PageQueryTests.cs`, `Infrastructure/UpperSnakeTests.cs`

**Interfaces:**
- Produces:
  - `public partial class Program;` (ให้ WebApplicationFactory ใช้)
  - Module wiring: `IServiceCollection Add<Module>Module(this IServiceCollection)` และ `RouteGroupBuilder Map<Module>Endpoints(this RouteGroupBuilder api)`; Program สร้าง `var api = app.MapGroup("/api/v1");`
  - `DomainException(string message)` → 409, `NotFoundException(string message = Messages.NotFound)` → 404, `ValidationFailedException(string field, string message)` → 400 (`errors[field]`)
  - `record MappedError(int Status, string Title, string Detail, IDictionary<string, string[]>? Errors = null)`; `static MappedError ExceptionMapping.Map(Exception ex)`
  - `sealed class PageQuery { int? Page; int? PageSize; int SafePage; int SafePageSize; }` (ใช้กับ `[AsParameters]`)
  - `sealed record PagedResult<T>(IReadOnlyList<T> Items, int Page, int PageSize, int Total)`; `Task<PagedResult<T>> IQueryable<T>.ToPagedResultAsync(PageQuery q, CancellationToken ct)`
  - `RouteHandlerBuilder WithValidation<T>(this RouteHandlerBuilder b)` (endpoint filter เรียก `IValidator<T>`)
  - `static class ApiJson { JsonSerializerOptions Options; void Configure(JsonSerializerOptions o); }` (camelCase + `JsonStringEnumConverter(JsonNamingPolicy.SnakeCaseUpper, allowIntegerValues: false)`)
  - `static class UpperSnake { string Name<TEnum>(TEnum v); bool TryParse<TEnum>(string? s, out TEnum v); }` (case-insensitive)
  - `static class BangkokTime { DateOnly Today(TimeProvider tp); }`
  - `static string TraceIds.Current(HttpContext ctx)` = `Activity.Current?.TraceId.ToString() ?? ctx.TraceIdentifier`
  - Config keys: `ConnectionStrings:Default`, `Database:MigrateOnStartup`, `Logging:LokiUrl` (ว่าง = ไม่ส่ง Loki), `Cors:AllowedOrigins` (string[])
  - Tests: `ApiFactory : WebApplicationFactory<Program>, IAsyncLifetime` มี `TestClock Clock`, `HttpClient CreateApiClient()` (BaseAddress `https://localhost` — ให้ cookie `Secure` ทำงาน, `HandleCookies = true`); `[Collection(ApiCollection.Name)]`; `TestClock : TimeProvider { DateTimeOffset Now; void Advance(TimeSpan d); }`; `Task<T> HttpResponseMessage.ReadJsonAsync<T>()`; `Task<ProblemBody> ReadProblemAsync()` โดย `record ProblemBody(int Status, string? Title, string? Detail, string? TraceId, Dictionary<string,string[]>? Errors, string? Code)`

- [ ] **Step 1: สร้าง solution และโปรเจกต์**

```bash
dotnet new globaljson --sdk-version 10.0.404 --roll-forward latestFeature
dotnet new sln -n ItAsset -o backend            # .NET 10 สร้าง ItAsset.slnx
dotnet new web -n ItAsset.Api -o backend/ItAsset.Api
dotnet new xunit -n ItAsset.Api.Tests -o backend/ItAsset.Api.Tests
dotnet sln backend/ItAsset.slnx add backend/ItAsset.Api backend/ItAsset.Api.Tests
dotnet add backend/ItAsset.Api.Tests reference backend/ItAsset.Api
```
แพ็กเกจ Api: `Npgsql.EntityFrameworkCore.PostgreSQL` 10.*, `EFCore.NamingConventions` 10.*, `Microsoft.EntityFrameworkCore.Design` 10.*, `FluentValidation` 12.*, `FluentValidation.DependencyInjectionExtensions` 12.*, `Serilog.AspNetCore`, `Serilog.Sinks.Grafana.Loki`, `Microsoft.AspNetCore.OpenApi` 10.*, `Swashbuckle.AspNetCore.SwaggerUI`
แพ็กเกจ Tests: `Microsoft.AspNetCore.Mvc.Testing` 10.*, `Testcontainers.PostgreSql` 4.*, `Respawn` 6.*, `FluentAssertions` 7.* (v8 ขึ้นไปต้องมีไลเซนส์เชิงพาณิชย์), `xunit` 2.9.* (ถ้า template ให้ xunit.v3 ให้เปลี่ยนเป็น 2.9)
ถ้า `EFCore.NamingConventions` ไม่มี 10.x ให้เขียน `ModelBuilder.ApplySnakeCaseNames()` ใน `Persistence/` แทน

- [ ] **Step 2: เขียน unit test ที่ล้มเหลว**

```csharp
// ExceptionMappingTests
Map(new DomainException("x"))            → Status 409, Detail "x"
Map(new NotFoundException())             → 404, Detail Messages.NotFound
Map(new ValidationFailedException("serialNumber", "m")) → 400, Errors["serialNumber"] == ["m"], Detail Messages.ValidationFailed
Map(new DbUpdateConcurrencyException())  → 409, Detail Messages.ConcurrencyConflict
Map(new DbUpdateException("", new PostgresException("", "ERROR", "ERROR", "23505"))) → 409, Messages.Duplicate
Map(new DbUpdateException("", new PostgresException("", "ERROR", "ERROR", "23503"))) → 409, Messages.InUse
Map(new InvalidOperationException())     → 500, Messages.Internal
// PageQueryTests
new PageQuery { Page = 0, PageSize = 0 }      → SafePage 1, SafePageSize 20
new PageQuery { Page = 3, PageSize = 10000 }  → 3, 500
new PageQuery()                               → 1, 20
// UpperSnakeTests (ใช้ enum ในเทสต์: enum Sample { InUse, LoginFailed })
UpperSnake.Name(Sample.InUse) == "IN_USE"; TryParse<Sample>("login_failed") → true, LoginFailed; TryParse<Sample>("InUse") → false; TryParse<Sample>(null) → false
```

- [ ] **Step 3: รันให้เห็นว่าล้มเหลว** — Run: `dotnet test backend/ItAsset.slnx` → FAIL (compile error: types ไม่มี)

- [ ] **Step 4: Implement** `Messages`, exceptions, `ExceptionMapping`, `PageQuery`, `PagedResult`, `UpperSnake`, `ApiJson`, `BangkokTime`, `TraceIds`

- [ ] **Step 5: รัน unit test ให้ผ่าน** — Run: `dotnet test backend/ItAsset.slnx` → PASS

- [ ] **Step 6: เขียน integration test ที่ล้มเหลว** (`HealthTests`, `[Collection(ApiCollection.Name)]`)

```csharp
[Fact] Health_returns_ok_with_database_ok()
  // GET /api/v1/health → 200, body { status: "ok", database: "ok" }
[Fact] Unknown_api_route_returns_problem_details_with_traceId()
  // GET /api/v1/does-not-exist → 404, Content-Type application/problem+json, problem.Detail == Messages.NotFound, problem.TraceId not empty
```
`ApiFactory`: เริ่ม `PostgreSqlContainer` (`postgres:16-alpine`) ใน `InitializeAsync`; `ConfigureWebHost` → `UseEnvironment("Testing")`, `UseSetting` connection string, `Database:MigrateOnStartup=true`, `Logging:LokiUrl=""`; `ConfigureTestServices` แทน `TimeProvider` ด้วย `Clock` (`Clock.Now` เริ่มที่ `TimeProvider.System.GetUtcNow()`)

- [ ] **Step 7: Implement `Program.cs`**
  - ตั้ง InvariantCulture (Global Constraints), `ValidatorOptions.Global.LanguageManager.Culture = new CultureInfo("th")`
  - `TimeProvider.System` (TryAdd), `AddDbContext<AppDbContext>` + `UseNpgsql` + `UseSnakeCaseNamingConvention()`, migrate ตอนเริ่มเมื่อ `Database:MigrateOnStartup`
  - `ConfigureHttpJsonOptions(o => ApiJson.Configure(o.SerializerOptions))`
  - `AddProblemDetails(CustomizeProblemDetails: เติม traceId = TraceIds.Current; ถ้า detail ว่าง: 401→Unauthenticated, 403→Forbidden, 404→NotFound)`, `AddExceptionHandler<GlobalExceptionHandler>()` (ใช้ `ExceptionMapping.Map`, log exception เป็น Error เฉพาะ 500), `UseExceptionHandler()`, `UseStatusCodePages()`
  - `LoggingSetup`: `builder.Services.AddSerilog((sp, lc) => ...)` (ไม่ใช้ static logger กันปัญหาหลาย host ในเทสต์) — console เสมอ, Loki เมื่อ `Logging:LokiUrl` ไม่ว่าง โดย label `app=itasset-api`, `env=<EnvironmentName>` และมี level; `UseSerilogRequestLogging` เติม `traceId`, `userId` (claim `sub`); ไม่ log body
  - CORS policy จาก `Cors:AllowedOrigins` + `AllowCredentials`
  - `AddOpenApi()`; ใน Development: `MapOpenApi()` + `UseSwaggerUI(o => o.SwaggerEndpoint("/openapi/v1.json", "v1"))`
  - `GET /api/v1/health` (anonymous) → `{ status: "ok", database: db.Database.CanConnectAsync() ? "ok" : "down" }`
  - `launchSettings.json`: `http://localhost:5080`; `appsettings.Development.json`: connection string ตาม Task 1, `Logging:LokiUrl=http://localhost:3100`, `Database:MigrateOnStartup=true`

- [ ] **Step 8: รันเทสต์ทั้งหมดให้ผ่าน** — Run: `dotnet test backend/ItAsset.slnx` → PASS (ต้องเปิด Docker Desktop)

- [ ] **Step 9: ตรวจ log ใน Loki ด้วยมือ**

Run: `docker compose up -d`, `dotnet run --project backend/ItAsset.Api`, `curl http://localhost:5080/api/v1/health` แล้ว
`curl -G -s http://localhost:3100/loki/api/v1/query_range --data-urlencode 'query={app="itasset-api"}'`
Expected: ผลลัพธ์มีบรรทัด request `/api/v1/health` พร้อม `traceId`; `http://localhost:5080/swagger` เปิดได้

- [ ] **Step 10: Commit**
```bash
git add global.json backend
git commit -m "feat(api): scaffold api with problem details, serilog/loki, health, test harness"
```

### Task 3: โครง frontend + util วันที่ไทย + สคริปต์รันเทสต์

**Files:**
- Create: `frontend/` (Vite react-ts), `frontend/vite.config.ts`, `frontend/src/index.css`, `frontend/src/main.tsx`, `frontend/src/App.tsx`, `frontend/src/test/setup.ts`
- Create: `frontend/src/lib/dates.ts`, `frontend/src/lib/labels.ts`, `scripts/test.ps1`
- Test: `frontend/src/lib/dates.test.ts`

**Interfaces:**
- Produces:
  - `formatThaiDate(iso: string | null | undefined): string` — `'2025-04-01'` → `'1 เม.ย. 2568'`, ค่าว่าง → `'-'` (format ด้วย `Intl.DateTimeFormat('th-TH', { day: 'numeric', month: 'short', year: 'numeric', timeZone: 'UTC' })`)
  - `formatThaiDateTime(iso: string | null | undefined): string` — ต่อ `formatThaiDate` (โซน `Asia/Bangkok`) + `' '` + `HH:mm` (ประกอบเองเพื่อให้ผลแน่นอน)
  - `toBuddhistYear(ceYear: number): number`
  - `labels.ts`: `assetStatusLabel` (IN_USE ใช้งาน, SPARE สำรอง, REPAIR ซ่อม, DISPOSED จำหน่าย), `roleLabel` (ADMIN ผู้ดูแลระบบ, STAFF เจ้าหน้าที่, USER ผู้ใช้ทั่วไป), `categoryKindLabel` (HARDWARE ฮาร์ดแวร์, SOFTWARE ซอฟต์แวร์), `auditActionLabel` (CREATE สร้าง, UPDATE แก้ไข, DELETE ลบ, LOGIN_SUCCESS เข้าสู่ระบบ, LOGIN_FAILED เข้าสู่ระบบไม่สำเร็จ, ROLE_CHANGE เปลี่ยนบทบาท, EXPORT ส่งออก)

- [ ] **Step 1: Scaffold**
```bash
npm create vite@latest frontend -- --template react-ts
npm --prefix frontend i react-router@7 @tanstack/react-query@5 react-hook-form@7 zod@4 @hookform/resolvers@5 sonner@2 @fontsource/sarabun
npm --prefix frontend i -D tailwindcss@4 @tailwindcss/vite@4 vitest jsdom @testing-library/react @testing-library/jest-dom @testing-library/user-event
```
`vite.config.ts`: plugin `@tailwindcss/vite`, `server.proxy['/api'] = 'http://localhost:5080'`, `test: { environment: 'jsdom', globals: true, setupFiles: './src/test/setup.ts' }`; `index.css` = `@import "tailwindcss";` + ฟอนต์ Sarabun (import ใน `main.tsx` น้ำหนัก 400/600); `package.json` script `"test": "vitest"`; `main.tsx` ครอบ `QueryClientProvider` + `<Toaster richColors />`

- [ ] **Step 2: เขียนเทสต์ที่ล้มเหลว** (`dates.test.ts`)
```ts
expect(formatThaiDate('2025-04-01')).toBe('1 เม.ย. 2568')
expect(formatThaiDate('2028-03-31')).toBe('31 มี.ค. 2571')
expect(formatThaiDate(null)).toBe('-')
expect(formatThaiDateTime('2025-04-01T03:05:00Z')).toBe('1 เม.ย. 2568 10:05')
expect(formatThaiDateTime('2025-03-31T20:00:00Z')).toBe('1 เม.ย. 2568 03:00')   // ข้ามวันตามเวลาไทย
expect(toBuddhistYear(2025)).toBe(2568)
```

- [ ] **Step 3: รันให้เห็นว่าล้มเหลว** — Run: `npm --prefix frontend run test -- --run` → FAIL

- [ ] **Step 4: Implement `dates.ts`, `labels.ts`**

- [ ] **Step 5: รันให้ผ่าน + build** — Run: `npm --prefix frontend run test -- --run` → PASS; `npm --prefix frontend run build` → สำเร็จ

- [ ] **Step 6: เขียน `scripts/test.ps1`** — รัน `dotnet test backend/ItAsset.slnx` แล้ว `npm --prefix frontend run test -- --run`; ถ้าตัวใดล้มเหลวให้ exit code ไม่เป็น 0
Run: `powershell -File scripts/test.ps1` → ทั้งสองชุดผ่าน, exit 0

- [ ] **Step 7: Commit**
```bash
git add frontend scripts/test.ps1
git commit -m "feat(web): scaffold react app with tailwind, thai date utils, test script"
```

---

## เฟส 1: แกนหลัก

### Task 4: Persistence foundation + Audit interceptor

**Files:**
- Create: `.config/dotnet-tools.json` (`dotnet new tool-manifest` + `dotnet tool install dotnet-ef --version 10.*`)
- Create: `Infrastructure/Persistence/{Entity.cs, UpperSnakeEnumConverter.cs, StampInterceptor.cs}`, `Infrastructure/Auth/{ICurrentUser.cs, HttpCurrentUser.cs}`, `Infrastructure/Audit/{AuditLog.cs, AuditAction.cs, AuditInterceptor.cs, AuditWriter.cs}`
- Create: `Modules/Users/{User.cs, UserRole.cs}`, `Modules/MasterData/Departments/Department.cs`, `Modules/Auth/RefreshToken.cs`
- Modify: `Infrastructure/Persistence/AppDbContext.cs`, `Program.cs`
- Create: migration `InitialIdentityAndAudit`
- Modify test: `Infrastructure/ApiFactory.cs` (เพิ่ม `ResetDatabaseAsync`)
- Test: `Infrastructure/AuditInterceptorTests.cs`

**Interfaces:**
- Produces:
  - `abstract class Entity { Guid Id = Guid.CreateVersion7(); DateTimeOffset CreatedAt; DateTimeOffset UpdatedAt; Guid? CreatedBy; Guid? UpdatedBy; }`
  - `interface ICurrentUser { Guid? UserId { get; } UserRole? Role { get; } string? IpAddress { get; } }` (scoped; อ่าน claim `sub`/`role` จาก HttpContext — ไม่มี HttpContext = null ทั้งหมด)
  - `enum UserRole { Admin, Staff, User }`
  - `class User : Entity { string Username; string PasswordHash; string FullName; string? Email; UserRole Role; Guid? DepartmentId; Department? Department; bool IsActive = true; bool MustChangePassword; int FailedLoginCount; DateTimeOffset? LockedUntil; string AuthProvider = "LOCAL"; string? ExternalId; }` (username unique, เก็บเป็นตัวพิมพ์เล็ก)
  - `class Department : Entity { string Code; string Name; bool IsActive = true; }` (code unique)
  - `class RefreshToken : Entity { Guid UserId; string TokenHash; DateTimeOffset ExpiresAt; DateTimeOffset? RevokedAt; Guid? ReplacedById; }` (index `token_hash` unique)
  - `enum AuditAction { Create, Update, Delete, LoginSuccess, LoginFailed, RoleChange, Export }`
  - `class AuditLog { long Id; DateTimeOffset At; Guid? UserId; AuditAction Action; string EntityType; string? EntityId; string? Before; string? After; string? Ip; }` (`Before/After` = `jsonb`, index (`entity_type`, `entity_id`), (`at`))
  - `interface IAuditWriter { void Add(AuditAction action, string entityType, string? entityId, object? before = null, object? after = null); }` — เพิ่มแถวเข้า `AppDbContext` (ผู้เรียกเป็นคน `SaveChangesAsync`)
  - `sealed class UpperSnakeEnumConverter<TEnum> : ValueConverter<TEnum, string>` ลงทะเบียนใน `AppDbContext.ConfigureConventions` — task ต่อ ๆ ไปเพิ่ม enum ของตัวเองที่นี่
  - `AppDbContext`: DbSet `Users`, `Departments`, `RefreshTokens`, `AuditLogs`; `ApplyConfigurationsFromAssembly`; ตั้ง `DeleteBehavior.Restrict` ให้ทุก FK
  - Test: `Task ApiFactory.ResetDatabaseAsync()` (Respawn: `DbAdapter.Postgres`, ignore `__EFMigrationsHistory`, แล้ว `ALTER SEQUENCE IF EXISTS asset_code_seq RESTART WITH 1`, ตั้ง `Clock.Now` ใหม่) — test class ทุกตัวเรียกใน `IAsyncLifetime.InitializeAsync`

- [ ] **Step 1: เขียนเทสต์ที่ล้มเหลว** (`AuditInterceptorTests` — ใช้ `factory.Services.CreateScope()` → `AppDbContext`)
```csharp
[Fact] Creating_entity_writes_CREATE_audit_with_after_values()
  // add Department{Code="IT", Name="ฝ่ายไอที"} → 1 audit: Action Create, EntityType "Department", EntityId == id.ToString(),
  // Before null, After JSON มี "code":"IT","name":"ฝ่ายไอที"
[Fact] Updating_entity_writes_only_changed_properties()
  // แก้ Name เท่านั้น → audit Update: Before == {"name":"ฝ่ายไอที"}, After == {"name":"ฝ่ายเทคโนโลยีสารสนเทศ"} (ไม่มี updatedAt)
[Fact] Masked_property_is_written_as_stars()
  // แก้ User.PasswordHash → Before {"passwordHash":"***"}, After {"passwordHash":"***"}
[Fact] Update_touching_only_ignored_properties_writes_no_audit()
  // แก้ User.FailedLoginCount อย่างเดียว → ไม่มี audit แถวใหม่
[Fact] Deleting_entity_writes_DELETE_audit_with_before_values()
[Fact] Stamp_interceptor_sets_created_and_updated_times_from_clock()
  // CreatedAt == UpdatedAt == factory.Clock.Now; หลัง Clock.Advance(1h) + แก้ไข → UpdatedAt เปลี่ยน, CreatedAt คงเดิม
```

- [ ] **Step 2: รันให้เห็นว่าล้มเหลว** — Run: `dotnet test backend/ItAsset.slnx --filter AuditInterceptorTests` → FAIL

- [ ] **Step 3: Implement** entity, converter, `HttpCurrentUser`, interceptor (ลงทะเบียนลำดับ `StampInterceptor` แล้วจึง `AuditInterceptor`; ทั้งคู่ scoped)
  - `AuditInterceptor.SavingChangesAsync`: เรียก `ChangeTracker.DetectChanges()` ก่อน แล้วสร้าง `AuditLog` จาก entry ที่ Added/Modified/Deleted ยกเว้นชนิด `AuditLog`, `RefreshToken`; JSON key = ชื่อ property แบบ camelCase, serialize ด้วย `ApiJson.Options`
  - `MaskedProperties = { "PasswordHash", "LicenseKey" }` → ค่าเป็น `"***"`; `IgnoredProperties = { "FailedLoginCount", "LockedUntil", "UpdatedAt", "UpdatedBy", "RowVersion" }`; Update ที่เหลือ property เปลี่ยน 0 ตัว → ไม่เขียน audit
  - `UserId` / `Ip` มาจาก `ICurrentUser`; `At` มาจาก `TimeProvider`

- [ ] **Step 4: สร้าง migration** — Run: `dotnet ef migrations add InitialIdentityAndAudit --project backend/ItAsset.Api --output-dir Infrastructure/Persistence/Migrations` แล้วตรวจไฟล์ว่าชื่อตาราง/คอลัมน์เป็น snake_case และ FK เป็น `Restrict`

- [ ] **Step 5: รันให้ผ่าน** — Run: `dotnet test backend/ItAsset.slnx` → PASS

- [ ] **Step 6: Commit**
```bash
git add .config backend
git commit -m "feat(api): add persistence foundation, users/departments schema, audit interceptor"
```

### Task 5: Authentication — login, JWT, lockout, admin bootstrap

**Files:**
- Create: `Infrastructure/Auth/{JwtOptions.cs, JwtTokenService.cs, PasswordHasher.cs, Policies.cs, AuthSetup.cs}`
- Create: `Modules/Auth/{IAuthProvider.cs, LocalAuthProvider.cs, AuthService.cs, AuthEndpoints.cs, AuthDtos.cs, AuthValidators.cs}`
- Create: `Infrastructure/Seeding/AdminBootstrapper.cs`
- Modify: `Program.cs`, `appsettings.json`, `appsettings.Development.json`, test `ApiFactory.cs`
- Test: `Auth/LoginTests.cs`, `Auth/AdminBootstrapTests.cs`

**Interfaces:**
- Consumes: `User`, `RefreshToken`, `IAuditWriter`, `ICurrentUser` (Task 4)
- Produces:
  - Config: `Jwt:Issuer` (`itasset`), `Jwt:Audience` (`itasset`), `Jwt:SigningKey` (≥ 32 ไบต์ — ไม่ใส่ใน `appsettings.json`; Development ใส่ค่า dev; ตรวจตอนเริ่มด้วย `ValidateOnStart`), `Jwt:AccessTokenMinutes` (15), `Jwt:RefreshTokenDays` (7), `Auth:RefreshCookieSecure` (true), `Bootstrap:AdminUsername`, `Bootstrap:AdminPassword`
  - `interface IPasswordHasher { string Hash(string password); bool Verify(string password, string hash); }` (BCrypt WF 12)
  - `enum AuthStatus { Success, InvalidCredentials, Locked }`; `record AuthResult(AuthStatus Status, User? User)`
  - `interface IAuthProvider { Task<AuthResult> AuthenticateAsync(string username, string password, CancellationToken ct); }` — `LocalAuthProvider` ทำ lockout
  - `record AccessToken(string Token, DateTimeOffset ExpiresAt)`; `AccessToken JwtTokenService.CreateAccessToken(User user)` — claims `sub`, `name` (username), `role` (UPPER_SNAKE), `full_name`, `pwd_change` (`"true"`/`"false"`)
  - JwtBearer: `MapInboundClaims = false`, `RoleClaimType = "role"`, `NameClaimType = "name"`, `LifetimeValidator` ใช้ `TimeProvider` (ClockSkew 30 วินาที)
  - `Policies.Admin = "Admin"`, `Policies.Staff = "Staff"`
  - DTOs: `record LoginRequest(string Username, string Password)`; `record AuthUserDto(Guid Id, string Username, string FullName, UserRole Role, bool MustChangePassword)`; `record AuthResponse(string AccessToken, DateTimeOffset ExpiresAt, AuthUserDto User)`
  - `AuthService.IssueSessionAsync(User user, HttpResponse response, CancellationToken ct) -> Task<AuthResponse>` — สร้าง access token + refresh token (32 ไบต์สุ่ม base64url, เก็บ SHA-256 hex) + set cookie `itasset_rt`
  - Endpoints: `POST /auth/login` (anonymous), `GET /auth/me` (authenticated → `AuthUserDto`)
  - Test helpers (`ApiFactory`): `Task<User> CreateUserAsync(UserRole role, string? username = null, string password = "Passw0rd!", bool mustChangePassword = false, bool isActive = true, string? fullName = null)`, `Task<HttpClient> CreateClientAsAsync(UserRole role)` (สร้างผู้ใช้ + login + ใส่ Bearer), `Task<HttpResponseMessage> LoginAsync(HttpClient c, string username, string password)`; ตั้ง `Jwt:SigningKey` ค่าทดสอบ และ `RateLimit:LoginPermitPerMinute=1000` (ใช้ใน Task 6)

- [ ] **Step 1: เขียนเทสต์ที่ล้มเหลว** (`LoginTests`)
```csharp
[Fact] Login_with_valid_credentials_returns_token_user_and_refresh_cookie()
  // 200; body.User.Role == UserRole.Admin; body.AccessToken not empty; body.ExpiresAt == Clock.Now.AddMinutes(15)
  // Set-Cookie ที่ขึ้นต้น "itasset_rt=" (lowercase) มี "httponly", "secure", "samesite=strict", "path=/api/v1/auth"
[Fact] Login_username_is_trimmed_and_case_insensitive()        // สร้าง "staff1" → login "  STAFF1 " → 200
[Fact] Wrong_password_returns_401_generic_message()            // Detail == Messages.InvalidCredentials
[Fact] Unknown_user_returns_same_401_message()
[Fact] Inactive_user_returns_401()                             // Detail == Messages.InvalidCredentials
[Fact] Fifth_wrong_password_locks_account_for_15_minutes()
  // ผิด 5 ครั้ง → ครั้งที่ 6 รหัสถูก → 401 Messages.AccountLocked
  // Clock.Advance(15 นาที + 1 วิ) → รหัสถูก → 200 และ user.FailedLoginCount == 0
[Fact] Successful_login_resets_failed_count()                  // ผิด 2 → ถูก → FailedLoginCount == 0
[Fact] Login_writes_LOGIN_SUCCESS_and_LOGIN_FAILED_audit()
  // ผู้ใช้ไม่มีอยู่ → LOGIN_FAILED, UserId null, After มี "username"; สำเร็จ → LOGIN_SUCCESS, UserId == user.Id
[Fact] Access_token_expires_after_15_minutes()
  // GET /auth/me ด้วย token → 200; Clock.Advance(15 นาที + 31 วิ) → 401
[Fact] Empty_username_returns_400_with_field_error()           // Errors ContainsKey "username"
// AdminBootstrapTests
[Fact] Bootstraps_admin_when_no_users_exist()
  // factory.WithWebHostBuilder(UseSetting Bootstrap:AdminUsername=admin, AdminPassword=ChangeMe123!) → เริ่ม host
  // → มีผู้ใช้ "admin" Role Admin, MustChangePassword true
[Fact] Does_not_bootstrap_when_users_exist()                   // มีผู้ใช้อยู่แล้ว → จำนวนผู้ใช้ไม่เพิ่ม
```

- [ ] **Step 2: รันให้เห็นว่าล้มเหลว** — Run: `dotnet test backend/ItAsset.slnx --filter "LoginTests|AdminBootstrapTests"` → FAIL

- [ ] **Step 3: Implement**
  - `LocalAuthProvider`: normalize username (trim + lower); ไม่พบ/ปิดใช้งาน → `InvalidCredentials`; `LockedUntil > now` → `Locked`; รหัสผิด → `FailedLoginCount++` และเมื่อถึง 5 ให้ตั้ง `LockedUntil = now + 15 นาที` แล้วรีเซ็ตตัวนับเป็น 0; สำเร็จ → ตัวนับ 0, `LockedUntil = null`
  - login endpoint: เขียน audit `LoginSuccess`/`LoginFailed` ผ่าน `IAuditWriter`; ตอบ 401 พร้อม detail ตามตารางข้อความ
  - `AdminBootstrapper`: เรียกหลัง migrate; สร้าง admin เมื่อไม่มีผู้ใช้เลยและมีค่าใน config ครบ

- [ ] **Step 4: รันให้ผ่าน** — Run: `dotnet test backend/ItAsset.slnx` → PASS

- [ ] **Step 5: Commit**
```bash
git add backend
git commit -m "feat(auth): login with jwt, lockout, login audit, admin bootstrap"
```

### Task 6: Refresh token rotation, logout, change password, rate limit

**Files:**
- Modify: `Modules/Auth/{AuthEndpoints.cs, AuthService.cs, AuthDtos.cs, AuthValidators.cs}`
- Create: `Infrastructure/Auth/RateLimiting.cs`
- Test: `Auth/RefreshTests.cs`, `Auth/ChangePasswordTests.cs`, `Auth/RateLimitTests.cs`

**Interfaces:**
- Consumes: `AuthService.IssueSessionAsync`, `AuthResponse` (Task 5)
- Produces:
  - `POST /auth/refresh` (anonymous, อ่าน cookie) → 200 `AuthResponse` + cookie ใหม่; ไม่ผ่าน → 401 + ลบ cookie
  - `POST /auth/logout` (anonymous) → 204, revoke token ใน cookie, ลบ cookie
  - `POST /auth/change-password` (authenticated) `record ChangePasswordRequest(string CurrentPassword, string NewPassword)` → 200 `AuthResponse` (token ใหม่ที่ `pwd_change=false`)
  - `Task AuthService.RevokeAllAsync(Guid userId, CancellationToken ct)` — Task 7 ใช้
  - Config `RateLimit:LoginPermitPerMinute` (10); policy ชื่อ `"login"` แบบ fixed window แยกตาม IP (`RemoteIpAddress` หรือ `"unknown"`); ถูกปฏิเสธ → 429 ProblemDetails `Messages.RateLimited`

- [ ] **Step 1: เขียนเทสต์ที่ล้มเหลว**
```csharp
// RefreshTests
[Fact] Refresh_with_valid_cookie_returns_new_token_and_rotates()
  // login → refresh → 200; แถวเดิม RevokedAt != null และ ReplacedById == แถวใหม่
[Fact] Refresh_without_cookie_returns_401()
[Fact] Refresh_with_expired_token_returns_401()                 // Clock.Advance(7 วัน + 1 นาที)
[Fact] Reusing_rotated_token_revokes_all_user_tokens()
  // เก็บ cookie เก่า A → refresh ได้ B → ส่ง A ซ้ำ → 401 → ส่ง B → 401
[Fact] Logout_revokes_token_and_clears_cookie()
  // logout → 204, Set-Cookie itasset_rt มี expires ในอดีต; refresh ด้วย cookie เดิม → 401
// ChangePasswordTests
[Fact] Change_password_returns_new_session_and_revokes_old_tokens()
  // user mustChangePassword=true → change → 200, body.User.MustChangePassword false;
  // refresh token เดิม (ก่อนเปลี่ยน) ใช้ไม่ได้; login ด้วยรหัสใหม่ → 200
[Fact] Wrong_current_password_returns_400()                     // Errors["currentPassword"] == ["รหัสผ่านปัจจุบันไม่ถูกต้อง"]
[Fact] Same_new_password_returns_400()                          // Errors["newPassword"] == ["รหัสผ่านใหม่ต้องไม่ซ้ำกับรหัสผ่านเดิม"]
[Fact] Short_new_password_returns_400()                         // "1234567" → Errors ContainsKey "newPassword"
// RateLimitTests
[Fact] Login_beyond_limit_returns_429()
  // factory.WithWebHostBuilder(UseSetting RateLimit:LoginPermitPerMinute=3) → login 3 ครั้ง (รหัสผิดก็ได้) → ครั้งที่ 4 = 429, Detail Messages.RateLimited
```

- [ ] **Step 2: รันให้เห็นว่าล้มเหลว** — Run: `dotnet test backend/ItAsset.slnx --filter "RefreshTests|ChangePasswordTests|RateLimitTests"` → FAIL

- [ ] **Step 3: Implement** rotation (revoke แถวเดิม + `ReplacedById`), การตรวจ reuse (token ที่ถูก revoke แล้วถูกส่งมาอีก → `RevokeAllAsync`), ผู้ใช้ที่ปิดใช้งานแล้ว → revoke + 401, change password (ตรวจรหัสเดิม → hash ใหม่ → `MustChangePassword=false` → `RevokeAllAsync` → `IssueSessionAsync`), ผูก rate limit `"login"` กับ endpoint login

- [ ] **Step 4: รันให้ผ่าน** — Run: `dotnet test backend/ItAsset.slnx` → PASS

- [ ] **Step 5: Commit**
```bash
git add backend
git commit -m "feat(auth): refresh rotation with reuse detection, logout, change password, login rate limit"
```

### Task 7: จัดการผู้ใช้ (Admin) + lookup + บังคับเปลี่ยนรหัสผ่าน

**Files:**
- Create: `Modules/Users/{UsersEndpoints.cs, UsersService.cs, UserDtos.cs, UserValidators.cs}`, `Infrastructure/Auth/MustChangePasswordMiddleware.cs`
- Modify: `Program.cs` (middleware อยู่หลัง `UseAuthentication` ก่อน `UseAuthorization`)
- Test: `Users/UsersTests.cs`, `Auth/MustChangePasswordTests.cs`

**Interfaces:**
- Consumes: `AuthService.RevokeAllAsync` (Task 6), `IAuditWriter` (Task 4), `IPasswordHasher` (Task 5)
- Produces:
  - `record UserDto(Guid Id, string Username, string FullName, string? Email, UserRole Role, Guid? DepartmentId, string? DepartmentName, bool IsActive, bool MustChangePassword, DateTimeOffset? LockedUntil, DateTimeOffset CreatedAt)`
  - `record CreateUserRequest(string Username, string FullName, string? Email, UserRole Role, Guid? DepartmentId, string InitialPassword)`
  - `record UpdateUserRequest(string FullName, string? Email, UserRole Role, Guid? DepartmentId, bool IsActive)`
  - `record ResetPasswordRequest(string NewPassword)`
  - `record UserLookupDto(Guid Id, string Username, string FullName, string? DepartmentName)`
  - Endpoints (Admin): `GET /users?q=&role=&isActive=&page=&pageSize=` (เรียงตาม username; q ค้น username/fullName/email), `GET /users/{id}`, `POST /users` → 201, `PUT /users/{id}`, `POST /users/{id}/reset-password` → 204
  - Endpoint (Staff): `GET /users/lookup?q=` → `UserLookupDto[]` เฉพาะผู้ใช้ที่ active สูงสุด 20 รายการ
  - Middleware: ผู้ใช้ที่ล็อกอินแล้วและมี claim `pwd_change == "true"` เรียก path นอก `/api/v1/auth/` → 403 `Messages.PasswordChangeRequired` + `code: "PASSWORD_CHANGE_REQUIRED"`

- [ ] **Step 1: เขียนเทสต์ที่ล้มเหลว**
```csharp
// UsersTests
[Fact] Admin_creates_user_who_must_change_password()
  // POST → 201; login ด้วย InitialPassword → body.User.MustChangePassword == true
[Fact] Duplicate_username_case_insensitive_returns_409()        // "Somchai" มีแล้ว → "somchai" → 409 Detail "ชื่อผู้ใช้นี้มีอยู่แล้ว"
[Fact] Invalid_create_returns_400_field_errors()
  // Username "a b" → Errors["username"]; InitialPassword "1234567" → Errors["initialPassword"]; DepartmentId ไม่มีอยู่ → Errors["departmentId"] == ["ไม่พบหน่วยงานที่เลือกหรือถูกปิดใช้งาน"]
[Fact] Staff_and_user_get_403_on_admin_user_endpoints()        // GET /users เป็น STAFF → 403, USER → 403
[Fact] Admin_cannot_demote_or_deactivate_self()                // PUT ตัวเอง Role=Staff → 409 Messages.CannotChangeSelf; IsActive=false → 409
[Fact] Role_change_writes_ROLE_CHANGE_audit()                  // Before {"role":"USER"}, After {"role":"STAFF"}
[Fact] Deactivated_user_cannot_refresh_or_login()              // Review Focus #4
  // ผู้ใช้ login (มี cookie) → admin PUT IsActive=false → refresh ของผู้ใช้ → 401; login → 401
[Fact] Reset_password_revokes_sessions_unlocks_and_requires_change()
  // ผู้ใช้ถูกล็อกและมีเซสชันอยู่ → reset → refresh เดิม 401; login รหัสใหม่ → 200, MustChangePassword true
[Fact] Lookup_returns_active_matches_for_staff_only()
  // 25 ผู้ใช้ชื่อมี "สม" → 20 รายการ; ผู้ใช้ที่ปิดใช้งานไม่อยู่ในผล; USER → 403
// MustChangePasswordTests
[Fact] User_flagged_for_change_gets_403_outside_auth()
  // STAFF mustChangePassword=true → GET /users/lookup → 403, Code "PASSWORD_CHANGE_REQUIRED"
  // POST /auth/change-password → 200 → ใช้ token ใหม่ GET /users/lookup → 200
```

- [ ] **Step 2: รันให้เห็นว่าล้มเหลว** — Run: `dotnet test backend/ItAsset.slnx --filter "UsersTests|MustChangePasswordTests"` → FAIL

- [ ] **Step 3: Implement** validators (username: trim + lower, 3–50 ตัว, `^[a-z0-9._-]+$`; fullName จำเป็น ≤ 200; email รูปแบบอีเมล; password ≥ 8), service (ตรวจ username ซ้ำก่อนบันทึก, หน่วยงานต้องมีอยู่และ active, กันแก้ตัวเอง, เปลี่ยน role → `IAuditWriter.Add(RoleChange, "User", id, new { role = old }, new { role = new })`, ปิดใช้งาน/รีเซ็ต → `RevokeAllAsync`), middleware

- [ ] **Step 4: รันให้ผ่าน** — Run: `dotnet test backend/ItAsset.slnx` → PASS

- [ ] **Step 5: Commit**
```bash
git add backend
git commit -m "feat(users): admin user management, lookup, forced password change"
```

### Task 8: ข้อมูลหลัก — หน่วยงาน สถานที่ ประเภท

**Files:**
- Create: `Modules/MasterData/MasterDataEndpoints.cs`
- Create: `Modules/MasterData/Departments/{DepartmentsEndpoints.cs, DepartmentDtos.cs, DepartmentValidators.cs}`
- Create: `Modules/MasterData/Locations/{Location.cs, LocationsEndpoints.cs, LocationDtos.cs, LocationValidators.cs}`
- Create: `Modules/MasterData/Categories/{AssetCategory.cs, CategoryKind.cs, CategoriesEndpoints.cs, CategoryDtos.cs, CategoryValidators.cs}`
- Modify: `AppDbContext.cs` (DbSet + converter ของ `CategoryKind`); migration `MasterData`
- Create test: `Infrastructure/TestData.cs` (`ApiFactory.Data`)
- Test: `MasterData/DepartmentsTests.cs`, `MasterData/LocationsTests.cs`, `MasterData/CategoriesTests.cs`

**Interfaces:**
- Produces:
  - `class Location : Entity { string Code; string Name; string? Building; string? Floor; string? Room; bool IsActive = true; }`
  - `enum CategoryKind { Hardware, Software }`
  - `class AssetCategory : Entity { string Code; string Name; CategoryKind Kind; string? GovCodePrefix; int UsefulLifeYears; int? MaintenanceIntervalMonths; bool IsActive = true; }` (ตาราง `asset_categories`)
  - DTOs: `DepartmentDto(Guid Id, string Code, string Name, bool IsActive)` / `SaveDepartmentRequest(string Code, string Name, bool IsActive)`; `LocationDto(Guid Id, string Code, string Name, string? Building, string? Floor, string? Room, bool IsActive)` / `SaveLocationRequest(...)` ฟิลด์เดียวกันไม่มี Id; `CategoryDto(Guid Id, string Code, string Name, CategoryKind Kind, string? GovCodePrefix, int UsefulLifeYears, int? MaintenanceIntervalMonths, bool IsActive)` / `SaveCategoryRequest(...)` ฟิลด์เดียวกันไม่มี Id
  - สัญญา endpoint ของแต่ละ resource `{departments, locations, categories}`:
    - `GET /{r}?q=&includeInactive=false&page=&pageSize=` (ผู้ล็อกอินทุกคน; เรียงตาม code; q ค้น code/name)
    - `GET /{r}/{id}` (ผู้ล็อกอินทุกคน)
    - `POST /{r}` → 201 + Location header, `PUT /{r}/{id}` → 200, `DELETE /{r}/{id}` → 204 (Staff); ถ้ามีการอ้างอิงอยู่ → 409 `Messages.InUse` (มาจาก FK 23503)
  - กฎร่วม: `code` trim, จำเป็น, ≤ 20 ตัว, `^[A-Za-z0-9._-]+$`, ซ้ำ → 409 `รหัส '{code}' มีอยู่แล้ว`; `name` จำเป็น ≤ 200
  - Category: `UsefulLifeYears` 1–50; `MaintenanceIntervalMonths` null หรือ 1–120; `GovCodePrefix` null หรือ `^\d+(-\d+)*$` ≤ 20 ตัว
  - `TestData`: `CreateDepartmentAsync(string code = "D1", string name = "ฝ่ายทดสอบ", bool isActive = true)`, `CreateLocationAsync(string code = "L1", bool isActive = true)`, `CreateCategoryAsync(string code = "PC", CategoryKind kind = CategoryKind.Hardware, string? govCodePrefix = "7440-001", int usefulLifeYears = 3, bool isActive = true)` (insert ผ่าน DbContext ตรง)

- [ ] **Step 1: เขียนเทสต์ที่ล้มเหลว**
```csharp
// DepartmentsTests
[Fact] Staff_can_create_list_update_delete()                   // POST 201 → GET list มี → PUT ชื่อใหม่ → DELETE 204 → GET {id} 404
[Fact] User_role_can_read_but_not_write()                      // GET 200, POST 403
[Fact] Duplicate_code_returns_409()                             // Detail "รหัส 'IT' มีอยู่แล้ว"
[Fact] List_hides_inactive_unless_requested()
[Fact] Search_matches_code_or_name()                            // q "เทคโนโลยี" เจอ
[Fact] Deleting_department_used_by_user_returns_409()           // Detail Messages.InUse
// LocationsTests
[Fact] Crud_roundtrip_keeps_building_floor_room()
// CategoriesTests
[Fact] Invalid_numbers_return_400()                             // UsefulLifeYears 0 → Errors["usefulLifeYears"]; MaintenanceIntervalMonths 0 → Errors["maintenanceIntervalMonths"]
[Fact] Gov_prefix_format_is_validated()                         // "7440-001" ผ่าน; "abc" → Errors["govCodePrefix"]
[Fact] Kind_is_serialized_upper_snake()                         // JSON มี "kind":"SOFTWARE"
```

- [ ] **Step 2: รันให้เห็นว่าล้มเหลว** — Run: `dotnet test backend/ItAsset.slnx --filter "DepartmentsTests|LocationsTests|CategoriesTests"` → FAIL

- [ ] **Step 3: Implement** Departments ก่อนเพื่อเป็นแบบ แล้วทำ Locations/Categories ตามแบบเดียวกัน (แยกไฟล์ตามโมดูล); `MapMasterDataEndpoints` รวมทุก resource ใต้ `.RequireAuthorization()` และใส่ `Policies.Staff` ให้ endpoint ที่เขียนข้อมูล

- [ ] **Step 4: Migration + รันให้ผ่าน** — Run: `dotnet ef migrations add MasterData --project backend/ItAsset.Api --output-dir Infrastructure/Persistence/Migrations` แล้ว `dotnet test backend/ItAsset.slnx` → PASS

- [ ] **Step 5: Commit**
```bash
git add backend
git commit -m "feat(masterdata): departments, locations, asset categories"
```

### Task 9: ผู้ขายและสัญญา

**Files:**
- Create: `Modules/MasterData/Vendors/{Vendor.cs, VendorsEndpoints.cs, VendorDtos.cs, VendorValidators.cs}`, `Modules/MasterData/Contracts/{Contract.cs, ContractsEndpoints.cs, ContractDtos.cs, ContractValidators.cs}`, `Infrastructure/Text/TextNormalize.cs`
- Modify: `AppDbContext.cs`, `MasterDataEndpoints.cs`, `TestData.cs`; migration `VendorsContracts`
- Test: `MasterData/VendorsTests.cs`, `MasterData/ContractsTests.cs`, `Infrastructure/TextNormalizeTests.cs`

**Interfaces:**
- Produces:
  - `class Vendor : Entity { string Name; string? VendorCode; string? ServiceDeskPhone; string? Email; string? ContactNote; }` (name unique; `vendor_code` unique เมื่อไม่เป็น null)
  - `class Contract : Entity { string ContractNo; Guid VendorId; Vendor Vendor; DateOnly StartDate; DateOnly EndDate; string? Description; }` (`contract_no` unique)
  - `static string TextNormalize.CollapseSpaces(string s)` — trim และยุบ whitespace ที่ติดกันเหลือช่องว่างเดียว
  - DTOs: `VendorDto(Guid Id, string Name, string? VendorCode, string? ServiceDeskPhone, string? Email, string? ContactNote)` / `SaveVendorRequest(...)`; `ContractDto(Guid Id, string ContractNo, Guid VendorId, string VendorName, DateOnly StartDate, DateOnly EndDate, string? Description)` / `SaveContractRequest(string ContractNo, Guid VendorId, DateOnly StartDate, DateOnly EndDate, string? Description)`
  - Endpoints ใช้สัญญาเดียวกับ Task 8 (ไม่มี `includeInactive`); `GET /contracts` รับ `vendorId` เพิ่ม; q ของ vendors ค้น name/vendorCode, ของ contracts ค้น contractNo
  - `TestData`: `CreateVendorAsync(string name = "บริษัท ทดสอบ จำกัด", string? vendorCode = null, string? serviceDeskPhone = null)`, `CreateContractAsync(Guid vendorId, string contractNo = "C-001/2568", DateOnly? start = null, DateOnly? end = null)`

- [ ] **Step 1: เขียนเทสต์ที่ล้มเหลว**
```csharp
// TextNormalizeTests
CollapseSpaces("  จพ.(สบส.)   038/2568 ") == "จพ.(สบส.) 038/2568"; CollapseSpaces("a\t\nb") == "a b"
// VendorsTests
[Fact] Crud_and_duplicate_vendor_code_returns_409()
[Fact] Vendor_code_is_optional_and_multiple_nulls_allowed()
[Fact] Deleting_vendor_with_contracts_returns_409()            // Messages.InUse
// ContractsTests
[Fact] Contract_requires_existing_vendor()                     // Errors["vendorId"] == ["ไม่พบผู้ขายที่เลือก"]
[Fact] End_before_start_returns_400()                          // Errors["endDate"] == ["วันสิ้นสุดต้องไม่ก่อนวันเริ่ม"]
[Fact] Contract_no_whitespace_is_normalized()                  // ส่ง " จพ.(สบส.)  038/2568 " → เก็บ "จพ.(สบส.) 038/2568"
[Fact] Duplicate_contract_no_returns_409()
[Fact] List_filters_by_vendor()
```

- [ ] **Step 2: รันให้เห็นว่าล้มเหลว** — Run: `dotnet test backend/ItAsset.slnx --filter "VendorsTests|ContractsTests|TextNormalizeTests"` → FAIL

- [ ] **Step 3: Implement** ตามแบบ Task 8; normalize `ContractNo` และ `Vendor.Name` ด้วย `CollapseSpaces` ก่อนบันทึก

- [ ] **Step 4: Migration + รันให้ผ่าน** — Run: `dotnet ef migrations add VendorsContracts ...` แล้ว `dotnet test backend/ItAsset.slnx` → PASS

- [ ] **Step 5: Commit**
```bash
git add backend
git commit -m "feat(masterdata): vendors and contracts"
```

### Task 10: ทรัพย์สิน — สร้าง/ดู/แก้ไข, กฎข้อมูล, concurrency, ทรัพย์สินของฉัน

**Files:**
- Create: `Modules/Assets/{Asset.cs, AssetStatus.cs, AssetConfiguration.cs, AssetCodeGenerator.cs, AssetsEndpoints.cs, AssetsService.cs, AssetDtos.cs, AssetValidators.cs}`, `Modules/Me/MeEndpoints.cs`
- Modify: `AppDbContext.cs` (DbSet, converter ของ `AssetStatus`, `HasSequence<long>("asset_code_seq")`), `TestData.cs`; migration `Assets`
- Test: `Assets/AssetCreateUpdateTests.cs`, `Me/MyAssetsTests.cs`

**Interfaces:**
- Consumes: `AssetCategory`, `Location`, `Department`, `Vendor`, `Contract`, `User` (Task 4/8/9); `Messages`; `ValidationFailedException`
- Produces:
  - `enum AssetStatus { InUse, Spare, Repair, Disposed }`
  - `class Asset : Entity` ฟิลด์ตาม spec §3: `AssetCode, GovAssetNo?, CategoryId, Brand, Model, Spec?, SerialNumber?, PurchaseDate?, PurchasePrice?, VendorId?, ContractId?, WarrantyStart?, WarrantyEnd?, LicenseKey?, LicenseExpiry?, LocationId, DepartmentId?, HolderUserId?, Status, StatusBeforeRepair?, NextMaintenanceDate?, QrRaw?, Notes?` + `uint RowVersion` แมปกับ `xmin` (`.IsRowVersion().HasColumnName("xmin")` — migration ต้องไม่สร้างคอลัมน์นี้) + navigation ไปยังทุกตารางที่อ้างอิง; index: `asset_code` unique, `serial_number` unique เมื่อไม่เป็น null, `gov_asset_no` unique เมื่อไม่เป็น null, (`status`), (`holder_user_id`)
  - `Task<string> AssetCodeGenerator.NextAsync(CancellationToken ct)` → `$"IT-{nextval('asset_code_seq'):D6}"`
  - `record CreateAssetRequest(Guid CategoryId, string Brand, string Model, string? Spec, string? SerialNumber, string? GovAssetNo, DateOnly? PurchaseDate, decimal? PurchasePrice, Guid? VendorId, Guid? ContractId, DateOnly? WarrantyStart, DateOnly? WarrantyEnd, string? LicenseKey, DateOnly? LicenseExpiry, Guid LocationId, Guid? DepartmentId, Guid? HolderUserId, AssetStatus Status, DateOnly? NextMaintenanceDate, string? QrRaw, string? Notes)`
  - `record UpdateAssetRequest(Guid CategoryId, string Brand, string Model, string? Spec, string? SerialNumber, string? GovAssetNo, DateOnly? PurchaseDate, decimal? PurchasePrice, Guid? VendorId, Guid? ContractId, DateOnly? WarrantyStart, DateOnly? WarrantyEnd, string? LicenseKey, DateOnly? LicenseExpiry, DateOnly? NextMaintenanceDate, string? QrRaw, string? Notes, uint RowVersion)`
  - `record AssetDetailDto(Guid Id, string AssetCode, string? GovAssetNo, Guid CategoryId, string CategoryName, CategoryKind CategoryKind, string Brand, string Model, string? Spec, string? SerialNumber, DateOnly? PurchaseDate, decimal? PurchasePrice, Guid? VendorId, string? VendorName, string? VendorServiceDeskPhone, Guid? ContractId, string? ContractNo, DateOnly? WarrantyStart, DateOnly? WarrantyEnd, string? LicenseKey, DateOnly? LicenseExpiry, Guid LocationId, string LocationName, Guid? DepartmentId, string? DepartmentName, Guid? HolderUserId, string? HolderName, AssetStatus Status, DateOnly? NextMaintenanceDate, string? QrRaw, string? Notes, uint RowVersion, DateTimeOffset CreatedAt, DateTimeOffset UpdatedAt)`
  - `record AssetListItemDto(Guid Id, string AssetCode, string? GovAssetNo, string CategoryName, string Brand, string Model, string? SerialNumber, AssetStatus Status, string LocationName, string? DepartmentName, string? HolderName, DateOnly? WarrantyEnd)`
  - `static string AssetsService.NormalizeSerial(string? s)` → trim + `ToUpperInvariant`, ค่าว่างเป็น null (Task 13 ใช้ตัวนี้)
  - Endpoints (Staff): `POST /assets` → 201, `GET /assets/{id}`, `GET /assets/by-code/{assetCode}`, `PUT /assets/{id}`
  - Endpoint (ผู้ล็อกอินทุกคน): `GET /me/assets?page=&pageSize=` → `PagedResult<AssetListItemDto>` เฉพาะที่ `HolderUserId == ฉัน` และไม่ใช่ DISPOSED
  - `TestData.CreateAssetAsync(Action<Asset>? customize = null)` — สร้างประเภท/สถานที่ default ถ้ายังไม่มี และใช้ `AssetCodeGenerator`
- กฎและข้อความ:
  - Serial ซ้ำ (ไม่นับตัวเอง) → 409 `Serial Number นี้มีอยู่ในระบบแล้ว ({assetCode})`; GovAssetNo (trim, ค่าว่างเป็น null) ซ้ำ → 409 `เลขครุภัณฑ์นี้มีอยู่ในระบบแล้ว ({assetCode})`
  - ตอนสร้าง `Status` ต้องเป็น IN_USE หรือ SPARE → ไม่เช่นนั้น `Errors["status"] = ["สถานะเริ่มต้นต้องเป็น ใช้งาน หรือ สำรอง"]`; SPARE ที่มีผู้ถือ → `Errors["holderUserId"] = ["ทรัพย์สินสำรองต้องไม่มีผู้ถือ"]`
  - ข้อมูลที่อ้างอิง: ประเภท/สถานที่/หน่วยงานต้องมีอยู่และ active, ผู้ขาย/สัญญาต้องมีอยู่, ผู้ถือต้องเป็นผู้ใช้ที่ active → `Errors["<field>"] = ["ไม่พบข้อมูลที่เลือกหรือถูกปิดใช้งาน"]`
  - มีสัญญาแต่ไม่ระบุผู้ขาย → ใช้ผู้ขายของสัญญา; ระบุทั้งคู่แต่ไม่ตรงกัน → `Errors["contractId"] = ["สัญญาไม่ตรงกับผู้ขายที่เลือก"]`
  - `WarrantyEnd < WarrantyStart` → `Errors["warrantyEnd"]`; `PurchasePrice < 0` → `Errors["purchasePrice"]`; Brand/Model จำเป็น ≤ 100; Serial ≤ 100; Spec ≤ 2000; QrRaw ≤ 4000; Notes ≤ 2000
  - แก้ไขทรัพย์สิน DISPOSED → 409 `Messages.AssetDisposedLocked`; `RowVersion` ไม่ตรง → 409 `Messages.ConcurrencyConflict` (ตั้ง `OriginalValue` ของ RowVersion เป็นค่าจาก request)

- [ ] **Step 1: เขียนเทสต์ที่ล้มเหลว**
```csharp
// AssetCreateUpdateTests
[Fact] Create_generates_sequential_codes()                     // "IT-000001", "IT-000002"
[Fact] Create_returns_detail_with_reference_names()            // CategoryName, LocationName, VendorServiceDeskPhone, ContractNo
[Fact] Serial_is_normalized_and_duplicates_detected()          // Review Focus #1
  // สร้าง "4CE509C1PX" → สร้าง " 4ce509c1px " → 409, Detail == "Serial Number นี้มีอยู่ในระบบแล้ว (IT-000001)"
  // ตัวแรกเก็บ SerialNumber == "4CE509C1PX"
[Fact] Duplicate_gov_asset_no_returns_409()
[Fact] Create_with_status_REPAIR_returns_400()
[Fact] Spare_with_holder_returns_400()
[Fact] Inactive_location_returns_400()                         // Errors ContainsKey "locationId"
[Fact] Contract_fills_vendor_and_mismatch_returns_400()
[Fact] Update_changes_editable_fields_and_ignores_status_and_location()
  // PUT JSON ที่แนบ "status":"DISPOSED","locationId":<อื่น> มาด้วย → 200, Status และ LocationId ไม่เปลี่ยน
[Fact] Update_with_stale_row_version_returns_409()
  // GET สองครั้งได้ rowVersion เดียวกัน → PUT ครั้งแรก 200 → PUT ครั้งสองด้วย rowVersion เดิม → 409 Messages.ConcurrencyConflict
[Fact] Update_disposed_asset_returns_409()                      // ตั้ง Status=Disposed ผ่าน DbContext → PUT → 409 Messages.AssetDisposedLocked
[Fact] Get_by_code_returns_asset_or_404()
[Fact] User_role_gets_403_on_asset_endpoints()
[Fact] Deleting_category_used_by_asset_returns_409()            // DELETE /categories/{id} → 409 Messages.InUse
[Fact] Update_audit_masks_license_key()                         // audit Update: Before/After "licenseKey":"***"
// MyAssetsTests
[Fact] Returns_only_my_assets_excluding_disposed()              // ของฉัน 2 (1 ชิ้น DISPOSED), ของคนอื่น 1 → Total 1
```

- [ ] **Step 2: รันให้เห็นว่าล้มเหลว** — Run: `dotnet test backend/ItAsset.slnx --filter "AssetCreateUpdateTests|MyAssetsTests"` → FAIL

- [ ] **Step 3: Implement** entity configuration, generator, service (ตรวจกฎทั้งหมดก่อน `SaveChanges`; unique violation 23505 → 409 `Messages.Duplicate` เป็นตัวสำรองกรณีบันทึกพร้อมกัน), endpoints, `/me/assets`

- [ ] **Step 4: Migration** — Run: `dotnet ef migrations add Assets ...`; ตรวจว่ามี `CREATE SEQUENCE asset_code_seq`, partial unique index 2 ตัว และไม่มีคอลัมน์ `xmin`/`row_version`

- [ ] **Step 5: รันให้ผ่าน** — Run: `dotnet test backend/ItAsset.slnx` → PASS

- [ ] **Step 6: Commit**
```bash
git add backend
git commit -m "feat(assets): asset registry create/read/update with integrity rules and concurrency"
```

### Task 11: รายการทรัพย์สิน ค้นหา/กรอง/เรียง + เสนอเลขครุภัณฑ์

**Files:**
- Create: `Modules/Assets/{AssetListQuery.cs, GovAssetNumber.cs}`
- Modify: `Modules/Assets/AssetsEndpoints.cs`, `AssetsService.cs`
- Test: `Assets/GovAssetNumberTests.cs` (unit), `Assets/AssetListTests.cs`, `Assets/GovAssetNoEndpointTests.cs`

**Interfaces:**
- Consumes: `AssetListItemDto`, `PageQuery`, `UpperSnake` (Task 2/10)
- Produces:
  - `GET /assets?q=&status=&categoryId=&locationId=&departmentId=&holderUserId=&warrantyBefore=&sort=&page=&pageSize=` (Staff) → `PagedResult<AssetListItemDto>`
    - `q`: trim; ค่าว่าง = ไม่กรอง; ILIKE `%q%` (escape `\`, `%`, `_`) กับ asset_code, gov_asset_no, serial_number, brand, model
    - `status`: `UpperSnake.TryParse<AssetStatus>`; parse ไม่ได้ → `Errors["status"]`
    - `warrantyBefore`: `warranty_end IS NOT NULL AND warranty_end <= ค่า`
    - `sort`: `assetCode | purchaseDate | warrantyEnd | createdAt` นำหน้าด้วย `-` ได้ ค่าเริ่ม `-createdAt` ตัดสินเสมอด้วย asset_code; ค่าอื่น → `Errors["sort"] = ["ค่าการเรียงลำดับไม่ถูกต้อง"]`
  - `static class GovAssetNumber { int FiscalYearBe(DateOnly d); string Format(string prefix, int running, int fiscalYearBe); bool TryParseRunning(string govAssetNo, string prefix, int fiscalYearBe, out int running); }` — ปีงบเริ่ม 1 ต.ค.; รูปแบบ `{prefix}-{running:D4}/{fiscalYearBe % 100:D2}`
  - `GET /assets/gov-asset-no/next?categoryId=&purchaseDate=` (Staff) → `record GovAssetNoProposal(string? Proposal)`; เลขลำดับ = ค่าสูงสุดของเลขที่มี prefix และปีงบเดียวกัน + 1 (ถ้าไม่มีเริ่มที่ 1); ไม่ระบุ purchaseDate ใช้ `BangkokTime.Today`; ประเภทไม่มี prefix → `Proposal = null`

- [ ] **Step 1: เขียนเทสต์ที่ล้มเหลว**
```csharp
// GovAssetNumberTests (unit)
FiscalYearBe(new(2025, 9, 30)) == 2568; FiscalYearBe(new(2025, 10, 1)) == 2569; FiscalYearBe(new(2026, 1, 15)) == 2569
Format("7440-001", 1, 2568) == "7440-001-0001/68"; Format("7440-001", 12345, 2600) == "7440-001-12345/00"
TryParseRunning("7440-001-0007/68", "7440-001", 2568, out r) → true, r == 7
TryParseRunning("7440-002-0007/68", "7440-001", 2568, out _) → false
TryParseRunning("7440-001-0007/69", "7440-001", 2568, out _) → false
// GovAssetNoEndpointTests
[Fact] Next_is_max_plus_one_within_prefix_and_fiscal_year()
  // มี 7440-001-0001/68, 7440-001-0003/68, 7440-001-0009/69 → purchaseDate 2025-05-01 → "7440-001-0004/68"
[Fact] Fiscal_year_boundary_changes_suffix()                   // Review Focus #5: 2025-09-30 → "7440-001-0001/68"; 2025-10-01 → "7440-001-0001/69"
[Fact] Null_when_category_has_no_prefix()
// AssetListTests
[Fact] Paginates_and_reports_total()                           // 25 ชิ้น, pageSize 10, page 3 → Items 5, Total 25
[Fact] Clamps_page_size()                                      // pageSize=10000 → PageSize 500
[Fact] Search_trims_and_ignores_case()                         // Review Focus #1: q "  4ce509 " เจอ serial "4CE509C1PX"
[Fact] Search_treats_wildcards_literally()                     // q "_" ไม่ได้ทุกแถว (Total 0 เมื่อไม่มีข้อมูลที่มี "_")
[Fact] Combined_filters_apply_together()                       // status=SPARE + categoryId + locationId → เฉพาะแถวที่ตรงทุกเงื่อนไข
[Fact] Warranty_before_filter()
[Fact] Sort_by_warranty_end_descending()                       // sort=-warrantyEnd
[Fact] Invalid_sort_or_status_returns_400()                    // sort=foo → Errors["sort"]; status=BROKEN → Errors["status"]
```

- [ ] **Step 2: รันให้เห็นว่าล้มเหลว** — Run: `dotnet test backend/ItAsset.slnx --filter "GovAssetNumber|AssetListTests|GovAssetNoEndpointTests"` → FAIL

- [ ] **Step 3: Implement** `GovAssetNumber`, `AssetListQuery` (class ที่มี property ตรงกับ query, ใช้กับ `[AsParameters]`), เมธอด query ใน service (projection เป็น `AssetListItemDto`), endpoint เสนอเลข (ใช้ `EF.Functions.Like(gov_asset_no, $"{prefix}-%/{yy}")` แล้วตามด้วย `TryParseRunning`)

- [ ] **Step 4: รันให้ผ่าน** — Run: `dotnet test backend/ItAsset.slnx` → PASS

- [ ] **Step 5: Commit**
```bash
git add backend
git commit -m "feat(assets): list search/filter/sort and government asset number proposal"
```

### Task 12: ตัวอ่านข้อความ QR (pure)

**Files:**
- Create: `Modules/Assets/Qr/{QrParseResult.cs, QrTextParser.cs, ThaiDateParser.cs}`
- Create test fixture: `backend/ItAsset.Api.Tests/Assets/Qr/Fixtures/mission-info-hp-prodesk.txt` (ข้อความตัวอย่างจาก spec §4.1 ทั้งก้อน; ตั้ง `CopyToOutputDirectory`)
- Test: `Assets/Qr/QrTextParserTests.cs`, `Assets/Qr/ThaiDateParserTests.cs`

**Interfaces:**
- Produces:
  - `record QrParseResult(string? SystemAssetCode, string? SerialNumber, string? Brand, string? Model, DateOnly? WarrantyStart, DateOnly? WarrantyEnd, string? ContractNo, string? VendorName, string? VendorCode, string? ServiceDeskPhone, string? DepartmentName, string? SpecExtras) { bool IsRecognized { get; } }` (`IsRecognized` = มีอย่างน้อยหนึ่งฟิลด์ที่ไม่เป็น null)
  - `static QrParseResult QrTextParser.Parse(string text)`
  - `static DateOnly? ThaiDateParser.ParseDate(string text)`; `static (DateOnly? Start, DateOnly? End) ThaiDateParser.ParseRange(string text)`
- อัลกอริทึม:
  1. Normalize: `\r\n`/`\r` → `\n`, `：` → `:`, trim ทุกบรรทัด, ตัดบรรทัดว่าง
  2. ถ้าข้อความทั้งก้อนตรงกับ `^(https?://\S+/a/)?(IT-\d{6})/?$` → คืนเฉพาะ `SystemAssetCode`
  3. บรรทัดรูปแบบ `label : value` (แยกที่ `:` ตัวแรก, label/value trim) แล้วจับคู่ label แบบไม่สนตัวพิมพ์เล็ก-ใหญ่:

     | label | ฟิลด์ |
     |---|---|
     | `หมายเลขเครื่อง`, `S/N`, `SN`, `Serial`, `Serial No`, `Serial Number` | `SerialNumber` (ตัวพิมพ์ใหญ่) |
     | `ผลิตภัณฑ์ยี่ห้อ/รุ่น`, `ยี่ห้อ/รุ่น`, `Brand/Model` | คำแรก = `Brand`, ที่เหลือ = `Model` |
     | `ยี่ห้อ`, `Brand` / `รุ่น`, `Model` | `Brand` / `Model` |
     | label ที่มีคำว่า `รับประกัน` หรือ `Warranty` | `ParseRange(value)` → `WarrantyStart/End` |
     | `สัญญาบริการ`, `สัญญาเลขที่`, `เลขที่สัญญา`, `Contract`, `Contract No` | `ContractNo` (`CollapseSpaces`) |
     | `ฝ่ายงาน/สาขา`, `ฝ่ายงาน`, `หน่วยงาน`, `Department` | `DepartmentName` |
     | label ที่มีคำว่า `Service Desk`, `Tel`, `โทร` | `ServiceDeskPhone` = value; value ว่าง → ใช้บรรทัดถัดไปที่ไม่ว่าง |
     | label อื่น | ต่อท้ายเป็น `"{label}: {value}"` ใน `SpecExtras` (คั่นด้วย `\n`) |
  4. บรรทัดแรกที่ขึ้นต้นด้วย `บริษัท` หรือมี `จำกัด` / `Co., Ltd` / `Co.,Ltd` → ถ้าลงท้ายด้วย `(XXX)` ที่ตรงกับ `[A-Za-z0-9-]+` → `VendorCode = XXX` และ `VendorName` = ส่วนที่เหลือ (trim)
  5. `ParseDate`: `d <เดือน> yyyy` (เดือนไทยแบบเต็ม/ย่อ — เทียบหลังตัด `.` และช่องว่าง เช่น `เม.ย`, `เมย` — และชื่อเดือนอังกฤษแบบเต็ม/ย่อ) หรือ `dd/MM/yyyy`; ปี ≥ 2400 → ลบ 543; วันที่ไม่มีจริง → null
  6. `ParseRange`: แยกที่ ` ถึง `, ` - `, ` – `, ` to ` (ต้องมีช่องว่างรอบตัวคั่น)

- [ ] **Step 1: เขียนเทสต์ที่ล้มเหลว**
```csharp
// QrTextParserTests
[Fact] Parses_mission_info_sample()
  // fixture → SerialNumber "4CE509C1PX", Brand "HP", Model "ProDesk 400 G9 Small Form Factor",
  // WarrantyStart 2025-04-01, WarrantyEnd 2028-03-31, ContractNo "จพ.(สบส.) 038/2568",
  // VendorName "บริษัท มิชชั่น อินโฟ เทคโนโลยี จำกัด", VendorCode "SO-SM0168002",
  // ServiceDeskPhone "Voice 1133/Tel.02-202-1133", DepartmentName "ฝ่ายพัฒนาระบบธุรกิจหลัก",
  // SpecExtras "ขนาดหน้าจอ: 23.8 นิ้ว (PC Type2)", SystemAssetCode null
[Fact] Same_result_for_crlf_fullwidth_colon_blank_lines_and_trailing_spaces()   // Review Focus #2
  // แปลง fixture: "\n"→"\r\n", ":" ตัวแรกของแต่ละบรรทัด→"：", เพิ่มบรรทัดว่าง 3 บรรทัด, ต่อท้ายบรรทัดด้วย "   " → ผล Equals ผลของ fixture เดิม
[Theory] System_url_returns_asset_code_only()
  // "https://itam.example.go.th/a/IT-000123", "http://localhost:5173/a/IT-000123/", "IT-000123" → SystemAssetCode "IT-000123", SerialNumber null
[Fact] English_labels()                                        // "S/N: abc123\nModel: Latitude 5440" → Serial "ABC123", Model "Latitude 5440", Brand null
[Fact] Brand_model_label_splits_first_word()                   // "ยี่ห้อ/รุ่น: Dell OptiPlex 7010" → "Dell" / "OptiPlex 7010"
[Fact] Separate_brand_and_model_labels()                       // "ยี่ห้อ: Lenovo\nรุ่น: ThinkPad E14"
[Fact] Service_desk_value_on_same_line()                       // "Service Desk : 02-123-4567" → "02-123-4567"
[Fact] Unrecognized_text()                                     // "hello world" → IsRecognized false
// ThaiDateParserTests
ParseDate("1 เมษายน 2568") == 2025-04-01; ParseDate("31 มี.ค. 2571") == 2028-03-31; ParseDate("1 เม.ย 2568") == 2025-04-01
ParseDate("01/04/2568") == 2025-04-01; ParseDate("01/04/2025") == 2025-04-01; ParseDate("1 April 2025") == 2025-04-01
ParseDate("31 กุมภาพันธ์ 2568") == null; ParseDate("abc") == null
ParseRange("1 เมษายน 2568 ถึง 31 มีนาคม 2571") == (2025-04-01, 2028-03-31); ParseRange("01/04/2568 - 31/03/2571") == (2025-04-01, 2028-03-31)
```

- [ ] **Step 2: รันให้เห็นว่าล้มเหลว** — Run: `dotnet test backend/ItAsset.slnx --filter "QrTextParserTests|ThaiDateParserTests"` → FAIL

- [ ] **Step 3: Implement** ตามอัลกอริทึมด้านบน (ไม่มี I/O, ไม่มี DB)

- [ ] **Step 4: รันให้ผ่าน** — Run: `dotnet test backend/ItAsset.slnx` → PASS

- [ ] **Step 5: Commit**
```bash
git add backend
git commit -m "feat(assets): flexible QR text parser with thai date support"
```

### Task 13: Endpoint parse-qr และการจับคู่ข้อมูล

**Files:**
- Create: `Modules/Assets/Qr/{QrMatchingService.cs, QrDtos.cs}`
- Modify: `Modules/Assets/AssetsEndpoints.cs`
- Test: `Assets/ParseQrEndpointTests.cs`

**Interfaces:**
- Consumes: `QrTextParser.Parse`, `QrParseResult` (Task 12); `AssetsService.NormalizeSerial` (Task 10); `TextNormalize.CollapseSpaces` (Task 9)
- Produces:
  - `record ParseQrRequest(string Text)` (จำเป็น, ≤ 4000)
  - `record ExistingAssetRef(Guid Id, string AssetCode)`
  - `record ParseQrResponse(QrParseResult Parsed, Guid? VendorId, Guid? ContractId, Guid? DepartmentId, ExistingAssetRef? ExistingAsset)`
  - `POST /assets/parse-qr` (Staff)
  - `Task<ParseQrResponse> QrMatchingService.MatchAsync(QrParseResult parsed, CancellationToken ct)` — Phase 5 (ตรวจนับ) จะเรียกใช้ซ้ำ
- การจับคู่: vendor ด้วย `VendorCode` (ไม่สนตัวพิมพ์) ถ้าไม่เจอใช้ `VendorName` (`CollapseSpaces` และไม่สนตัวพิมพ์); contract ด้วย `ContractNo` ตรงตัว; ถ้าเจอ contract แต่ไม่เจอ vendor → `VendorId = contract.VendorId`; department ด้วยชื่อตรงตัวและ active เท่านั้น; ทรัพย์สินเดิมด้วย `SystemAssetCode` หรือ serial ที่ normalize แล้ว

- [ ] **Step 1: เขียนเทสต์ที่ล้มเหลว**
```csharp
[Fact] Sample_matches_vendor_contract_department()
  // seed vendor (code SO-SM0168002), contract "จพ.(สบส.) 038/2568", department "ฝ่ายพัฒนาระบบธุรกิจหลัก" → ทั้ง 3 id ตรง, ExistingAsset null
[Fact] Unmatched_values_return_null_ids_but_keep_parsed()      // DB ว่าง → id ทั้งหมด null, Parsed.VendorCode == "SO-SM0168002"
[Fact] Contract_match_supplies_vendor_id()                     // vendor code ไม่ตรง แต่ contract ตรง → VendorId == contract.VendorId
[Fact] Existing_serial_returns_existing_asset()                // มีทรัพย์สิน serial 4CE509C1PX → ExistingAsset.AssetCode == "IT-000001"
[Fact] System_url_returns_existing_asset_by_code()
[Fact] Empty_text_returns_400()                                // Errors ContainsKey "text"
[Fact] User_role_gets_403()
```

- [ ] **Step 2: รันให้เห็นว่าล้มเหลว** — Run: `dotnet test backend/ItAsset.slnx --filter ParseQrEndpointTests` → FAIL

- [ ] **Step 3: Implement** service + endpoint

- [ ] **Step 4: รันให้ผ่าน** — Run: `dotnet test backend/ItAsset.slnx` → PASS

- [ ] **Step 5: Commit**
```bash
git add backend
git commit -m "feat(assets): parse-qr endpoint with vendor/contract/department matching"
```

### Task 14: ค้นหา Audit Log (Admin)

**Files:**
- Create: `Modules/Audit/{AuditEndpoints.cs, AuditDtos.cs}`
- Test: `Audit/AuditLogQueryTests.cs`

**Interfaces:**
- Consumes: `AuditLog`, `AuditAction` (Task 4)
- Produces:
  - `record AuditLogDto(long Id, DateTimeOffset At, Guid? UserId, string? UserFullName, AuditAction Action, string EntityType, string? EntityId, JsonElement? Before, JsonElement? After, string? Ip)`
  - `GET /audit-logs?entityType=&entityId=&userId=&action=&from=&to=&page=&pageSize=` (Admin) → `PagedResult<AuditLogDto>` เรียง `At` ใหม่ไปเก่า แล้วตาม `Id` ใหม่ไปเก่า; `from` รวมขอบ, `to` ไม่รวมขอบ; `action` ใช้ `UpperSnake.TryParse`

- [ ] **Step 1: เขียนเทสต์ที่ล้มเหลว**
```csharp
[Fact] Admin_sees_asset_history_newest_first()                 // สร้าง + แก้ asset → entityType=Asset&entityId={id} → [UPDATE, CREATE], UserFullName ไม่ว่าง
[Fact] Filter_by_action()                                      // action=LOGIN_FAILED → มีแต่ LOGIN_FAILED
[Fact] Date_range_filter()                                     // ใช้ Clock.Advance แยกช่วงเวลา
[Fact] Staff_gets_403()
```

- [ ] **Step 2: รันให้เห็นว่าล้มเหลว** — Run: `dotnet test backend/ItAsset.slnx --filter AuditLogQueryTests` → FAIL

- [ ] **Step 3: Implement** (left join users เพื่อเอา `UserFullName`; parse `Before/After` เป็น `JsonElement`)

- [ ] **Step 4: รันให้ผ่าน** — Run: `dotnet test backend/ItAsset.slnx` → PASS

- [ ] **Step 5: Commit**
```bash
git add backend
git commit -m "feat(audit): admin audit log query endpoint"
```

### Task 15: ข้อมูลตัวอย่างสำหรับพัฒนา (Dev seed)

**Files:**
- Create: `Infrastructure/Seeding/DevSeeder.cs`
- Modify: `Program.cs` (รันเมื่อ Environment = Development และ `Seed:DevData=true` และยังไม่มีผู้ใช้ — ทำหลัง migrate), `appsettings.Development.json` (`Seed:DevData: true`)
- Test: `Seeding/DevSeederTests.cs`

**Interfaces:**
- Consumes: entity ทั้งหมด, `AssetCodeGenerator`, `IPasswordHasher`, fixture QR (ฝังเป็น resource หรือคัดลอกข้อความเป็นค่าคงที่ใน seeder)
- Produces: `Task DevSeeder.SeedAsync(CancellationToken ct)` (idempotent — ถ้ามีผู้ใช้อยู่แล้วไม่ทำอะไร)
- เนื้อหา:
  - ผู้ใช้ `admin` / `staff` / `user` (ชื่อไทย) รหัส `P@ssw0rd!` (ใช้เฉพาะ dev), `MustChangePassword = false`
  - หน่วยงาน `IT` ฝ่ายเทคโนโลยีสารสนเทศ, `CORE` ฝ่ายพัฒนาระบบธุรกิจหลัก, `FIN` ฝ่ายการเงินและบัญชี, `HR` ฝ่ายทรัพยากรบุคคล
  - สถานที่ 4 แห่ง (อาคาร/ชั้น/ห้อง)
  - ประเภท (ค่าตัวอย่าง แก้ได้):

    | code | ชื่อ | kind | prefix | อายุ (ปี) | บำรุงรักษา (เดือน) |
    |---|---|---|---|---|---|
    | PC | เครื่องคอมพิวเตอร์ตั้งโต๊ะ | HARDWARE | 7440-001 | 3 | 12 |
    | NB | เครื่องคอมพิวเตอร์โน้ตบุ๊ก | HARDWARE | 7440-002 | 3 | 12 |
    | MON | จอภาพ | HARDWARE | 7440-003 | 3 | – |
    | PRN | เครื่องพิมพ์ | HARDWARE | 7440-004 | 3 | 6 |
    | NET | อุปกรณ์เครือข่าย | HARDWARE | 5820-001 | 5 | 12 |
    | SW | ซอฟต์แวร์ลิขสิทธิ์ | SOFTWARE | – | 3 | – |
  - ผู้ขาย `บริษัท มิชชั่น อินโฟ เทคโนโลยี จำกัด` (`SO-SM0168002`, `Voice 1133/Tel.02-202-1133`) + สัญญา `จพ.(สบส.) 038/2568` (2025-04-01 → 2028-03-31)
  - ทรัพย์สิน 50 ชิ้น: ชิ้นแรกคือ HP ProDesk 400 G9 SFF serial `4CE509C1PX` (IN_USE, ผู้ถือ `user`, หน่วยงาน CORE, `QrRaw` = ข้อความตัวอย่าง, สัญญาข้างต้น); อีก 49 ชิ้นสุ่มแบบกำหนดผลได้ (`new Random(42)`) กระจายตามประเภท สถานะ (IN_USE/SPARE/REPAIR) และวันหมดประกัน ตั้งแต่หมดไปแล้วจนถึงอีก 3 ปี (ให้เฟส 3 ใช้สาธิตการแจ้งเตือน)

- [ ] **Step 1: เขียนเทสต์ที่ล้มเหลว**
```csharp
[Fact] Seeds_expected_dataset()                                // Users 3, Categories 6, Assets 50; asset serial "4CE509C1PX" มี ContractNo "จพ.(สบส.) 038/2568"
[Fact] Second_run_does_not_duplicate()                         // เรียก SeedAsync ซ้ำ → Assets ยังเป็น 50
```

- [ ] **Step 2: รันให้เห็นว่าล้มเหลว** — Run: `dotnet test backend/ItAsset.slnx --filter DevSeederTests` → FAIL

- [ ] **Step 3: Implement**

- [ ] **Step 4: รันให้ผ่าน + ตรวจด้วยมือ** — Run: `dotnet test backend/ItAsset.slnx` → PASS; ล้าง DB dev (`docker compose down -v && docker compose up -d`) แล้ว `dotnet run --project backend/ItAsset.Api` → login `admin` / `P@ssw0rd!` ผ่าน Swagger สำเร็จ

- [ ] **Step 5: Commit**
```bash
git add backend
git commit -m "feat(seed): development seed data including sample QR asset"
```

### Task 16: Frontend — API client, auth, layout, guard

**Files:**
- Create: `src/types/api.ts`, `src/lib/api.ts`, `src/auth/{AuthProvider.tsx, useAuth.ts, RequireAuth.tsx, RequireRole.tsx}`, `src/layout/{AppLayout.tsx, nav.ts}`, `src/features/auth/{LoginPage.tsx, ChangePasswordPage.tsx}`, `src/components/{PageHeader.tsx, NotFoundPage.tsx, ForbiddenPage.tsx}`
- Modify: `src/App.tsx` (router), `src/main.tsx`
- Test: `src/lib/api.test.ts`, `src/layout/nav.test.ts`, `src/features/auth/LoginPage.test.tsx`, `src/auth/RequireAuth.test.tsx`

**Interfaces:**
- Consumes: `/auth/login`, `/auth/refresh`, `/auth/logout`, `/auth/change-password` (Task 5–6)
- Produces:
  - `types/api.ts`: `Role = 'ADMIN' | 'STAFF' | 'USER'`, `AuthUser`, `AuthResponse`, `Paged<T> = { items: T[]; page: number; pageSize: number; total: number }`, `ProblemDetails` และ DTO type อื่นตามที่ task ถัดไปเพิ่ม (ชื่อตรงกับ record ฝั่ง backend)
  - `api.ts`: `setAccessToken(token: string | null): void`; `setAuthFailureHandler(fn: () => void): void`; `refreshSession(): Promise<AuthResponse | null>` (single-flight); `apiFetch<T>(path: string, opts?: { method?: string; json?: unknown; signal?: AbortSignal }): Promise<T>` — เติม `/api/v1`, `credentials: 'include'`, Bearer; ได้ 401 จาก path ที่ไม่ใช่ `/auth/*` → `refreshSession()` แล้วลองใหม่ 1 ครั้ง; refresh ล้มเหลว → เรียก auth failure handler; ไม่ใช่ 2xx → throw `ApiError`; 204 → `undefined`
  - `class ApiError extends Error { constructor(init: { status: number; title?: string; detail?: string; errors?: Record<string, string[]>; traceId?: string; code?: string }); status: number; title?: string; detail?: string; errors?: Record<string, string[]>; traceId?: string; code?: string }` (`message` = `detail ?? title`)
  - `useAuth(): { status: 'loading' | 'authenticated' | 'anonymous'; user: AuthUser | null; login(username: string, password: string): Promise<void>; logout(): Promise<void>; changePassword(current: string, next: string): Promise<void> }` — ตอน mount เรียก `refreshSession()` เพื่อกู้เซสชัน
  - `nav.ts`: `type NavItem = { label: string; to: string; roles: Role[]; group?: string }`; `visibleNav(role: Role): NavItem[]`; `homePathFor(role: Role): string` (ADMIN/STAFF → `/assets`, USER → `/me`)
    - เมนู: ทรัพย์สิน `/assets` [ADMIN, STAFF]; ทรัพย์สินของฉัน `/me` [ทุกบทบาท]; กลุ่ม "ข้อมูลหลัก": หน่วยงาน `/master/departments`, สถานที่ `/master/locations`, ประเภททรัพย์สิน `/master/categories`, ผู้ขาย `/master/vendors`, สัญญา `/master/contracts` [ADMIN, STAFF]; ผู้ใช้งาน `/admin/users` [ADMIN]; ประวัติการใช้งานระบบ `/admin/audit` [ADMIN]
  - `RequireAuth`: loading → spinner; anonymous → `/login?next=...`; `mustChangePassword` → `/change-password`; `RequireRole roles={...}` → ไม่มีสิทธิ์แสดง `ForbiddenPage`
  - Routes: `/login`, `/change-password`, `/` → `homePathFor`, `/assets`, `/assets/new`, `/assets/:id`, `/assets/:id/edit`, `/a/:code`, `/me`, `/master/*`, `/admin/users`, `/admin/audit`, `*` → `NotFoundPage`; หน้าที่ยังไม่ทำให้ใช้ placeholder ไว้ก่อน; มี `errorElement` ทุก route

- [ ] **Step 1: เขียนเทสต์ที่ล้มเหลว**
```ts
// api.test.ts (mock global fetch)
it('retries once after refreshing on 401')            // Review Focus #3: GET /assets → 401; POST /auth/refresh → 200 {accessToken:'new',...}; GET /assets → 200
                                                      // → ได้ผลลัพธ์, request ที่สองมี Authorization 'Bearer new'
it('shares one refresh call across concurrent 401s')  // 3 request พร้อมกันได้ 401 → เรียก /auth/refresh 1 ครั้ง
it('calls the auth failure handler when refresh fails')
it('does not refresh for /auth/* calls')              // POST /auth/login → 401 → ไม่เรียก refresh, throw ApiError status 401
it('throws ApiError with field errors on 400')        // errors.code == ['รหัส ... มีอยู่แล้ว'], traceId ถูกส่งต่อ
// nav.test.ts
visibleNav('USER').map(i => i.to) toEqual ['/me']
visibleNav('STAFF') ไม่มี '/admin/users', '/admin/audit' แต่มี '/assets' และ '/master/vendors'
visibleNav('ADMIN') มีครบ 9 รายการ; homePathFor('USER') === '/me'
// LoginPage.test.tsx
it('shows the server message on 401')                // แสดง 'ชื่อผู้ใช้หรือรหัสผ่านไม่ถูกต้อง'
it('shows required messages when submitting empty')  // 'กรุณากรอกชื่อผู้ใช้', 'กรุณากรอกรหัสผ่าน'
// RequireAuth.test.tsx
it('redirects a user who must change password to /change-password')
```

- [ ] **Step 2: รันให้เห็นว่าล้มเหลว** — Run: `npm --prefix frontend run test -- --run` → FAIL

- [ ] **Step 3: Implement** api client, AuthProvider, guards, layout (sidebar ตาม `visibleNav` + แถบบนแสดงชื่อ บทบาท และปุ่มออกจากระบบ; บนมือถือ sidebar พับเก็บได้), หน้า login, หน้าเปลี่ยนรหัสผ่าน (รหัสใหม่ ≥ 8 ตัว และช่องยืนยันต้องตรงกัน)

- [ ] **Step 4: รันให้ผ่าน + ตรวจด้วยมือ** — Run: `npm --prefix frontend run test -- --run` → PASS; รัน API (dev seed) + `npm --prefix frontend run dev` → login admin ได้, reload แล้วยังอยู่ในระบบ, ออกจากระบบแล้วกลับไปหน้า login

- [ ] **Step 5: Commit**
```bash
git add frontend
git commit -m "feat(web): api client with token refresh, auth flow, role-based layout"
```

### Task 17: UI kit ที่ใช้ร่วม + หน้าข้อมูลหลัก

**Files:**
- Create: `src/components/{DataTable.tsx, Pagination.tsx, Modal.tsx, Field.tsx, ConfirmDialog.tsx, StatusBadge.tsx, SearchInput.tsx}`, `src/lib/{crud.ts, forms.ts}`
- Create: `src/features/masterdata/{CrudTablePage.tsx, DepartmentsPage.tsx, LocationsPage.tsx, CategoriesPage.tsx, VendorsPage.tsx, ContractsPage.tsx, schemas.ts}`
- Test: `src/lib/forms.test.ts`, `src/features/masterdata/DepartmentsPage.test.tsx`

**Interfaces:**
- Consumes: `apiFetch`, `ApiError`, `Paged<T>` (Task 16); endpoint ข้อมูลหลัก (Task 8–9)
- Produces:
  - `createCrudHooks<TItem extends { id: string }, TCreate, TUpdate = TCreate>(resource: string)` → `{ useList(params: Record<string, string | number | boolean | undefined>), useCreate() /* vars TCreate */, useUpdate() /* vars { id, body: TUpdate } */, useRemove() /* vars id */ }` (TanStack Query; query key `[resource, params]`; เมื่อ mutation สำเร็จให้ invalidate `[resource]`)
  - `applyServerErrors(setError: UseFormSetError<any>, err: unknown): boolean` — map `ApiError.errors` ไปยังฟิลด์ คืน true ถ้ามีฟิลด์ที่ map ได้
  - `Column<T> = { header: string; cell: (row: T) => ReactNode; className?: string }`
  - `CrudTablePage<TItem, TSave>` (ข้อมูลหลักใช้ request เดียวกันทั้งสร้างและแก้ไข) props `{ title: string; hooks: ReturnType<typeof createCrudHooks<TItem, TSave, TSave>>; columns: Column<TItem>[]; renderForm(p: { initial?: TItem; onSubmit(body: TSave): Promise<void>; onCancel(): void }): ReactNode; extraFilters?: ReactNode; showInactiveToggle?: boolean }` — มีช่องค้นหา, แบ่งหน้า, modal เพิ่ม/แก้ไข, ปุ่มลบพร้อมยืนยัน; ถ้าได้ 409 ให้ toast `detail`
  - `StatusBadge` แสดงสถานะทรัพย์สินด้วย `assetStatusLabel` (IN_USE เขียว, SPARE ฟ้า, REPAIR ส้ม, DISPOSED เทา)
  - ฟอร์มแต่ละหน้าใช้ zod schema ใน `schemas.ts` ที่ตรงกับกฎฝั่ง backend; ประเภท: select `kind`; สัญญา: select ผู้ขาย + วันเริ่ม/วันสิ้นสุด

- [ ] **Step 1: เขียนเทสต์ที่ล้มเหลว**
```ts
// forms.test.ts
applyServerErrors(setError, new ApiError({status:400, errors:{code:['รหัส \'IT\' มีอยู่แล้ว']}})) → true; setError เรียกด้วย ('code', {type:'server', message:"รหัส 'IT' มีอยู่แล้ว"})
applyServerErrors(setError, new Error('x')) → false
// DepartmentsPage.test.tsx
it('lists departments from the API')                  // mock GET → แสดงแถว 'IT' / 'ฝ่ายเทคโนโลยีสารสนเทศ'
it('shows server field error under the input')        // POST → 400 errors.code → ข้อความแสดงใต้ช่องรหัส
it('shows conflict toast when delete is refused')     // DELETE → 409 detail Messages.InUse → แสดง toast ข้อความนั้น
```

- [ ] **Step 2: รันให้เห็นว่าล้มเหลว** — Run: `npm --prefix frontend run test -- --run` → FAIL

- [ ] **Step 3: Implement** components, hooks, 5 หน้า

- [ ] **Step 4: รันให้ผ่าน + ตรวจด้วยมือ** — Run: เทสต์ → PASS; เพิ่ม/แก้ไข/ลบข้อมูลหลักครบทั้ง 5 หน้าใน browser; ลองลบประเภทที่มีทรัพย์สินใช้อยู่ → เห็น toast ข้อความ InUse

- [ ] **Step 5: Commit**
```bash
git add frontend
git commit -m "feat(web): shared table/form kit and master data pages"
```

### Task 18: หน้าผู้ใช้งาน (Admin) + หน้า Audit Log

**Files:**
- Create: `src/features/users/{UsersPage.tsx, UserForm.tsx, ResetPasswordDialog.tsx}`, `src/features/audit/{AuditLogPage.tsx, AuditDiff.tsx}`
- Test: `src/features/audit/AuditDiff.test.tsx`, `src/features/users/ResetPasswordDialog.test.tsx`

**Interfaces:**
- Consumes: `createCrudHooks<UserDto, CreateUserRequest, UpdateUserRequest>('users')`, `DataTable`, `Pagination`, `Modal`, `applyServerErrors` (Task 17 — หน้าผู้ใช้ไม่ใช้ `CrudTablePage` เพราะฟอร์มสร้าง/แก้ไขต่างกันและมีปุ่มรีเซ็ตรหัสผ่าน); `/users*` (Task 7), `/audit-logs` (Task 14)
- Produces:
  - `AuditDiff` props `{ before: Record<string, unknown> | null; after: Record<string, unknown> | null }` → ตารางคอลัมน์ ฟิลด์ / ก่อน / หลัง (union ของ key ทั้งสองฝั่ง)
  - UsersPage: ตาราง (ชื่อผู้ใช้, ชื่อ-สกุล, บทบาท, หน่วยงาน, สถานะ, ถูกล็อกถึง); ฟอร์มสร้างใช้ฟิลด์ตาม `CreateUserRequest` ฟอร์มแก้ไขตาม `UpdateUserRequest`; ปุ่ม "รีเซ็ตรหัสผ่าน"
  - AuditLogPage: ตัวกรอง action / entityType / ช่วงวันที่; แต่ละแถวกดขยายเพื่อดู `AuditDiff`

- [ ] **Step 1: เขียนเทสต์ที่ล้มเหลว**
```ts
// AuditDiff.test.tsx
it('renders one row per changed field')               // before {name:'ก'}, after {name:'ข'} → 1 แถว 'name' | 'ก' | 'ข'
it('renders create with empty before column')         // before null, after {code:'IT', name:'x'} → 2 แถว ช่อง "ก่อน" เป็น '-'
// ResetPasswordDialog.test.tsx
it('requires at least 8 characters')                  // '1234567' → 'รหัสผ่านต้องมีอย่างน้อย 8 ตัวอักษร'
```

- [ ] **Step 2: รันให้เห็นว่าล้มเหลว** — Run: `npm --prefix frontend run test -- --run` → FAIL

- [ ] **Step 3: Implement**

- [ ] **Step 4: รันให้ผ่าน + ตรวจด้วยมือ** — Run: เทสต์ → PASS; admin สร้างผู้ใช้ → login เป็นผู้ใช้นั้นแล้วถูกบังคับเปลี่ยนรหัส; หน้า Audit Log มีรายการ ROLE_CHANGE หลังเปลี่ยนบทบาท

- [ ] **Step 5: Commit**
```bash
git add frontend
git commit -m "feat(web): user administration and audit log pages"
```

### Task 19: หน้ารายการทรัพย์สิน

**Files:**
- Create: `src/features/assets/{api.ts, AssetsListPage.tsx, AssetFilters.tsx, warranty.ts}`
- Test: `src/features/assets/warranty.test.ts`, `src/features/assets/AssetsListPage.test.tsx`

**Interfaces:**
- Consumes: `GET /assets` (Task 11), ข้อมูลหลัก (Task 17 hooks), `StatusBadge`, `DataTable`, `Pagination`
- Produces:
  - `api.ts`: `useAssetList(params)`, `useAsset(id)`, `useCreateAsset()`, `useUpdateAsset()`, `useParseQr()`, `useNextGovAssetNo()`, `useAssetByCode(code)`, `useMyAssets(params)` (task ถัดไปใช้)
  - `warrantyTone(warrantyEnd: string | null, today: string): 'none' | 'expired' | 'soon' | 'ok'` (`soon` = เหลือ ≤ 30 วัน)
  - ตัวกรองผูกกับ URL search params (`q`, `status`, `categoryId`, `locationId`, `departmentId`, `warrantyBefore`, `sort`, `page`); พิมพ์ค้นหาแล้ว debounce 300 ms; dropdown "ประกันหมดภายใน" 30/90/365 วัน ใช้คำนวณ `warrantyBefore`
  - คอลัมน์: รหัส, เลขครุภัณฑ์, ประเภท, ยี่ห้อ/รุ่น, Serial, สถานะ, สถานที่, ผู้ถือ, หมดประกัน (วันที่ไทย; `expired` สีแดง, `soon` สีส้ม); คลิกแถว → `/assets/:id`; ปุ่ม "เพิ่มทรัพย์สิน" → `/assets/new`

- [ ] **Step 1: เขียนเทสต์ที่ล้มเหลว**
```ts
// warranty.test.ts
warrantyTone(null, '2026-11-18') === 'none'; ('2026-11-17', ...) === 'expired'; ('2026-12-18', ...) === 'soon'; ('2026-12-19', ...) === 'ok'
// AssetsListPage.test.tsx
it('sends filters from the URL to the API')           // เปิด '/assets?status=SPARE&q=hp' → fetch URL มี status=SPARE และ q=hp
it('navigates to detail on row click')
```

- [ ] **Step 2: รันให้เห็นว่าล้มเหลว** — Run: `npm --prefix frontend run test -- --run` → FAIL

- [ ] **Step 3: Implement**

- [ ] **Step 4: รันให้ผ่าน + ตรวจด้วยมือ** — Run: เทสต์ → PASS; ข้อมูล seed 50 ชิ้นแสดงครบ, ค้นหา `4ce509` เจอ, เปลี่ยนตัวกรองแล้ว URL เปลี่ยนตาม และปุ่ม Back ใช้ได้

- [ ] **Step 5: Commit**
```bash
git add frontend
git commit -m "feat(web): asset list with url-synced filters"
```

### Task 20: ฟอร์มทรัพย์สิน + สแกน QR

**Files:**
- Create: `src/features/assets/{AssetFormPage.tsx, assetSchema.ts, applyQrResult.ts, UserPicker.tsx}`, `src/components/QrScanDialog.tsx`
- Test: `src/features/assets/applyQrResult.test.ts`, `src/features/assets/AssetFormPage.test.tsx`
- Install: `npm --prefix frontend i html5-qrcode@2`

**Interfaces:**
- Consumes: `useCreateAsset`, `useUpdateAsset`, `useParseQr`, `useNextGovAssetNo` (Task 19); `GET /users/lookup` (Task 7); `POST /vendors`, `POST /contracts` (Task 9)
- Produces:
  - `type AssetFormValues` = ฟิลด์ของ `CreateAssetRequest` (วันที่เป็น string `yyyy-MM-dd`, ค่าว่างเป็น `''`) + `rowVersion?: number`
  - `type QrNotice = { kind: 'vendor-missing' | 'contract-missing' | 'department-missing' | 'existing-asset'; text: string; assetId?: string }`
  - `applyQrResult(res: ParseQrResponse, current: AssetFormValues, rawText: string): { values: AssetFormValues; notices: QrNotice[] }` — กรอกเฉพาะฟิลด์ที่ผลลัพธ์มีค่า; `specExtras` ต่อท้าย `spec` เดิม (ขึ้นบรรทัดใหม่); `qrRaw = rawText`; ได้ VendorId/ContractId/DepartmentId → ตั้งค่า ไม่ได้แต่มีชื่อ → สร้าง notice
  - `QrScanDialog` props `{ open: boolean; onClose(): void; onResult(text: string): void }` — แท็บ "กล้อง" (`Html5Qrcode`, `facingMode: 'environment'`, หยุดกล้องเมื่ออ่านได้ครั้งแรกและเมื่อปิด dialog) และแท็บ "วางข้อความ" (textarea + ปุ่ม "ใช้ข้อความนี้")
  - `UserPicker` props `{ value: string | ''; onChange(id: string | ''): void }` — ค้นหาแบบ debounce 300 ms ผ่าน `/users/lookup`
  - พฤติกรรมของฟอร์ม:
    - ปุ่ม "สแกน QR" → `onResult` → `useParseQr` → `applyQrResult` → แสดง notice
    - notice `vendor-missing` มีปุ่ม "สร้างผู้ขายจาก QR" (POST `/vendors` ด้วย name/code/phone แล้วตั้ง vendorId)
    - notice `contract-missing` มีปุ่ม "สร้างสัญญาจาก QR" (ต้องมี vendorId; วันเริ่ม/วันสิ้นสุดใช้วันประกันจาก QR; ถ้าไม่มีวันที่ให้ปิดปุ่มพร้อมคำอธิบาย)
    - notice `existing-asset` มีลิงก์ไปทรัพย์สินเดิม
    - ปุ่ม "เสนอเลขอัตโนมัติ" ข้างช่องเลขครุภัณฑ์
    - ช่อง license แสดงเฉพาะเมื่อประเภทที่เลือกเป็น SOFTWARE
    - โหมดแก้ไขไม่แสดงสถานะ/สถานที่/หน่วยงาน/ผู้ถือ และส่ง `rowVersion`; ได้ 409 → toast `detail` พร้อมปุ่ม "โหลดใหม่"
    - บันทึกสำเร็จ → ไปหน้ารายละเอียด; error ของฟิลด์จาก 400 แสดงใต้ช่องผ่าน `applyServerErrors`

- [ ] **Step 1: เขียนเทสต์ที่ล้มเหลว**
```ts
// applyQrResult.test.ts (ใช้ ParseQrResponse ของตัวอย่าง HP ProDesk ที่ match ครบ)
→ values.serialNumber '4CE509C1PX', brand 'HP', model 'ProDesk 400 G9 Small Form Factor', warrantyStart '2025-04-01', warrantyEnd '2028-03-31',
  vendorId/contractId/departmentId ตาม res, spec === 'เดิม\nขนาดหน้าจอ: 23.8 นิ้ว (PC Type2)' (เมื่อ spec เดิม = 'เดิม'), qrRaw === rawText, notices []
it('adds vendor-missing notice when vendor not matched')  // vendorId null, parsed.vendorName มีค่า → notice kind 'vendor-missing' ที่ text มีชื่อบริษัท
it('adds existing-asset notice')                          // existingAsset {id,'IT-000001'} → notice kind 'existing-asset', assetId
it('keeps current values for fields missing in result')   // parsed.brand null → brand เดิมคงอยู่
// AssetFormPage.test.tsx
it('shows license fields only for SOFTWARE categories')
it('edit mode hides status, location, department and holder')
```

- [ ] **Step 2: รันให้เห็นว่าล้มเหลว** — Run: `npm --prefix frontend run test -- --run` → FAIL

- [ ] **Step 3: Implement**

- [ ] **Step 4: รันให้ผ่าน + ตรวจด้วยมือ** — Run: เทสต์ → PASS; ใน browser กด "สแกน QR" → แท็บ "วางข้อความ" → วางข้อความตัวอย่าง (เปลี่ยน serial เป็นค่าใหม่) → ฟอร์มถูกกรอก → บันทึก → ไปหน้ารายละเอียด; ถ้ามีกล้อง (เช่นเว็บแคมบน localhost) ลองสแกน QR จริง

- [ ] **Step 5: Commit**
```bash
git add frontend
git commit -m "feat(web): asset form with qr scan/paste autofill and quick vendor/contract creation"
```

### Task 21: หน้ารายละเอียดทรัพย์สิน, `/a/:code`, ทรัพย์สินของฉัน

**Files:**
- Create: `src/features/assets/{AssetDetailPage.tsx, AssetByCodeRedirect.tsx}`, `src/features/me/MyAssetsPage.tsx`
- Test: `src/features/assets/AssetDetailPage.test.tsx`, `src/features/assets/AssetByCodeRedirect.test.tsx`
- Install: `npm --prefix frontend i qrcode.react@4`

**Interfaces:**
- Consumes: `useAsset`, `useAssetByCode`, `useMyAssets` (Task 19); `AuditDiff` (Task 18); `/audit-logs` (Task 14)
- Produces:
  - AssetDetailPage:
    - ส่วนหัวมีรหัส, `StatusBadge`, ปุ่ม "แก้ไข" (ซ่อนเมื่อ DISPOSED)
    - หมวดข้อมูล: ทั่วไป / จัดซื้อ-สัญญา (แสดงเบอร์ Service Desk ของผู้ขาย) / ประกัน-ไลเซนส์ / ที่ตั้ง-ผู้ถือ; วันที่ทั้งหมดใช้ `formatThaiDate`
    - QR ของระบบ: `QRCodeSVG` ค่า `${window.location.origin}/a/${assetCode}` ขนาด 160 พร้อมรหัสใต้ภาพ
    - แท็บ "ข้อมูล" และ "ประวัติการแก้ไข" (แท็บหลังแสดงเฉพาะ ADMIN เพราะ spec §6 ให้ Audit Log เป็นสิทธิ์ของผู้ดูแลระบบ — ใช้ `/audit-logs?entityType=Asset&entityId=`)
  - AssetByCodeRedirect (`/a/:code`): พบ → `navigate('/assets/:id', { replace: true })`; 404 → `ไม่พบทรัพย์สินรหัส {code}`; 403 → `ForbiddenPage`
  - MyAssetsPage: รายการแบบการ์ด (รหัส, ยี่ห้อ/รุ่น, Serial, สถานที่, วันหมดประกัน + `warrantyTone`); ไม่มีรายการ → `ยังไม่มีทรัพย์สินที่อยู่ในความครอบครองของคุณ`

- [ ] **Step 1: เขียนเทสต์ที่ล้มเหลว**
```ts
// AssetDetailPage.test.tsx
it('shows history tab for ADMIN only')                // STAFF ไม่มีแท็บ 'ประวัติการแก้ไข'; ADMIN มี
it('hides edit button for DISPOSED assets')
it('encodes origin + /a/ + code in the QR')           // QR value === `${location.origin}/a/IT-000001`
// AssetByCodeRedirect.test.tsx
it('redirects to the asset detail')                   // GET by-code → {id:'abc'} → อยู่ที่ /assets/abc
it('shows not-found message for unknown code')        // 404 → 'ไม่พบทรัพย์สินรหัส IT-999999'
```

- [ ] **Step 2: รันให้เห็นว่าล้มเหลว** — Run: `npm --prefix frontend run test -- --run` → FAIL

- [ ] **Step 3: Implement**

- [ ] **Step 4: รันให้ผ่าน + ตรวจด้วยมือ** — Run: เทสต์ → PASS; เปิด `http://localhost:5173/a/IT-000001` → ไปหน้ารายละเอียด; login เป็น `user` → เมนูมีแค่ "ทรัพย์สินของฉัน" และเห็น HP ProDesk

- [ ] **Step 5: Commit**
```bash
git add frontend
git commit -m "feat(web): asset detail with system qr, code redirect, my assets page"
```

### Task 22: Postman, README, ตรวจทั้งระบบ

**Files:**
- Create: `docs/postman/{openapi.json, itasset.postman_collection.json, itasset-dev.postman_environment.json}`, `scripts/postman-postprocess.mjs`
- Modify: `README.md`

**Interfaces:**
- Consumes: OpenAPI `/openapi/v1.json` (Task 2) และ tag ของทุกโมดูล
- Produces:
  - `scripts/postman-postprocess.mjs <collection.json>` (Node ล้วน ไม่มี dependency):
    - ตั้ง auth ระดับ collection เป็น bearer `{{accessToken}}`
    - เพิ่ม pre-request script ระดับ collection: ถ้า `accessToken` ว่างและ request ไม่ใช่ `/auth/` → `pm.sendRequest` ไป `{{baseUrl}}/api/v1/auth/login` ด้วย `{{username}}`/`{{password}}` แล้วเก็บ `accessToken` ลง environment
  - Environment: `baseUrl=http://localhost:5080`, `username=admin`, `password=P@ssw0rd!`, `accessToken=""`

- [ ] **Step 1: สร้าง collection**
```bash
dotnet run --project backend/ItAsset.Api   # อีกหน้าต่างหนึ่ง
curl -s http://localhost:5080/openapi/v1.json -o docs/postman/openapi.json
npx -y openapi-to-postmanv2@4 -s docs/postman/openapi.json -o docs/postman/itasset.postman_collection.json -p -O folderStrategy=Tags
node scripts/postman-postprocess.mjs docs/postman/itasset.postman_collection.json
```
Expected: collection มีโฟลเดอร์ Auth, Users, MasterData, Assets, Me, Audit, Health

- [ ] **Step 2: ตรวจใน Postman** — import collection + environment → เรียก `GET /api/v1/assets` โดยไม่ล็อกอินเอง → 200 (script login ให้อัตโนมัติ)

- [ ] **Step 3: เขียน README** — ใส่สิ่งที่ต้องติดตั้ง, วิธีเริ่มระบบ (`docker compose up -d` → `dotnet run --project backend/ItAsset.Api` ซึ่ง migrate และ seed ให้อัตโนมัติ → `npm --prefix frontend install` → `npm --prefix frontend run dev`), URL ต่าง ๆ (แอป `http://localhost:5173`, Swagger `http://localhost:5080/swagger`, Grafana `http://localhost:3000`), บัญชี dev, วิธีรันเทสต์ (`powershell -File scripts/test.ps1`), วิธี import Postman, การตั้งค่า production (`Jwt__SigningKey`, `Bootstrap__AdminUsername`/`Bootstrap__AdminPassword`, `ConnectionStrings__Default`)

- [ ] **Step 4: ตรวจทั้งระบบ end-to-end (ทำเองด้วยมือและจดผลไว้ใน PR/commit message)**
  1. `powershell -File scripts/test.ps1` → backend และ frontend ผ่านทั้งหมด
  2. login admin → สร้างหน่วยงาน สถานที่ ประเภท
  3. เพิ่มทรัพย์สินด้วยการวางข้อความ QR → ฟอร์มถูกกรอก → บันทึก → หน้ารายละเอียดแสดงรหัส `IT-0000xx` และ QR
  4. เปิดฟอร์มแก้ไขทรัพย์สินชิ้นเดียวกันสองแท็บ → แท็บที่บันทึกทีหลังได้ข้อความ "ข้อมูลถูกแก้ไขโดยผู้อื่น กรุณาโหลดใหม่"
  5. login `user` → เห็นเฉพาะ "ทรัพย์สินของฉัน"
  6. หน้า Audit Log (admin) มีรายการ CREATE/UPDATE ของทรัพย์สิน และ `licenseKey` แสดงเป็น `***`
  7. Grafana Explore query `{app="itasset-api"}` → เห็น request log; เปิด URL API ที่ไม่มีอยู่ นำ `traceId` จาก response ไปค้นใน Loki → เจอ

- [ ] **Step 5: Commit**
```bash
git add docs/postman scripts/postman-postprocess.mjs README.md
git commit -m "docs: postman collection, readme run guide"
```
