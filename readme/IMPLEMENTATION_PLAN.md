# User Management API — Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use `superpowers:subagent-driven-development` or `superpowers:executing-plans` to implement this plan task-by-task once approved. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Build a clean, secure, testable C# / ASP.NET Core 10 User Management MVP API with Swagger/OpenAPI (JWT-enabled + static `swagger.json`), a minimal Angular standalone frontend, EF Core SQLite migrations + seed data, Docker support, and a submission-ready `README.md`.

**Architecture:** Pragmatic 2-project .NET 10 solution (`src/UserManagement.Api` + `tests/UserManagement.Api.Tests`) organized by feature/responsibility (thin `[ApiController]` HTTP boundary, explicit application services for auth/RBAC/business rules, EF Core `AppDbContext` over SQLite) paired with a lightweight Angular 22 standalone client (`client/`). Zero enterprise ceremony (no MediatR, no AutoMapper, no generic repository wrapper over `DbContext`).

**Tech Stack:**
- **Backend:** C# 14 / .NET 10 (`net10.0`, installed SDK `10.0.402`), ASP.NET Core Web API, EF Core 10 (`Microsoft.EntityFrameworkCore.Sqlite`), `Microsoft.AspNetCore.Authentication.JwtBearer`, `PasswordHasher<User>` (PBKDF2-HMAC-SHA512), `Microsoft.AspNetCore.OpenApi` + `Swashbuckle.AspNetCore.SwaggerUI`, RFC 9457 `ProblemDetails`.
- **Testing:** xUnit, `Microsoft.AspNetCore.Mvc.Testing` (`WebApplicationFactory<Program>`), isolated per-test SQLite databases.
- **Frontend:** Angular 22 standalone components (Node `v22.23.5`, `@angular/cli` v22.3.2), Signals, functional `HttpInterceptorFn` & route guards, dev proxy (`proxy.conf.json`).
- **Packaging:** Committed EF Core Migrations + raw SQL script (`migrations/001_InitialCreate.sql`), multi-stage `Dockerfile` + `docker-compose.yml`, clean ZIP packaging script.

**Spec:** [Probeaufgabe – Backend C#.pdf](file:///Users/miha/Projects/ResMed_Medifox_TestTask/Probeaufgabe%20%E2%80%93%20Backend%20C%23.pdf)

## Global Constraints
- **Time-boxed MVP discipline (`ponytail`):** Every abstraction must earn its keep in a 4–5 hour assessment scope. Prioritize clarity, security invariants, and high-value tests over framework ceremony.
- **Strict RBAC & anti-enumeration:** `Admin` sees all users; regular `User` sees **only** their own profile (`403 Forbidden` on `GET /api/users` and on `GET /api/users/{otherId}` — checked *before* database lookup so non-admins cannot probe whether other GUIDs exist).
- **Zero secret leakage:** `PasswordHash` never leaves the domain/persistence boundary; passwords and tokens are never logged; all error responses use standard `application/problem+json` (`ProblemDetails` / `ValidationProblemDetails`) with no stack traces outside `Development`.
- **Zero-friction reviewer startup:** Cloning/unzipping and running `dotnet run --project src/UserManagement.Api` (or `docker compose up --build`) automatically applies EF migrations, seeds a ready-to-use `Admin` and `User`, and serves Swagger UI at `http://localhost:5080/swagger`.

## Review Focus (Top 5 Failure Modes Pinned by Tests)
1. **Privilege escalation & email enumeration on `POST /api/users`:** An anonymous caller attempts `{ "role": "Admin" }` during registration, or an authenticated regular `User` calls `POST /api/users` -> must return `403 Forbidden`. Furthermore, an anonymous registration with an *already-existing* email must NOT return `409 Conflict` (which leaks account existence); instead, all valid anonymous registrations return `202 Accepted` with a generic message (and perform dummy password hashing on duplicate emails to equalize timing), whereas only authenticated `Admin` callers receive `201 Created` / `409 Conflict`.
2. **IDOR & GUID enumeration on `GET /api/users/{id}` and `DELETE /api/users/{id}`:** Authenticated regular `User` requests or attempts to delete another existing user's GUID *or* a random non-existent GUID -> must return `403 Forbidden` in both cases without querying the database first.
3. **Password policy & SQL injection safety:** Passwords `< 16` chars or missing upper/lower/digit/special char -> rejected with `400 Bad Request` (`ValidationProblemDetails`); passwords containing SQL-special characters (e.g., `'; DROP TABLE Users;--`) -> safely parameterized via EF Core and hashed via PBKDF2 without error or injection.
4. **Deactivated account authentication & self-delete rules:** A soft-deleted (`IsActive = false`) user attempting `POST /api/auth/login` -> rejected with `401 Unauthorized`. A regular `User` calling `DELETE /api/users/{ownId}` -> succeeds (`204 No Content`), whereas an `Admin` attempting `DELETE /api/users/{ownId}` -> rejected with `409 Conflict` so admins cannot lock themselves out.
5. **Unbounded pagination queries:** `GET /api/users?page=0&pageSize=10000` -> rejected with `400 Bad Request` (`ValidationProblemDetails` enforcing `page >= 1` and `1 <= pageSize <= 100`).

---

## 1. Architectural Decisions & Rationale (ADR)

### ADR-1: Solution Structure — Feature-Organized Single API Project vs. Multi-Project Onion
- **Options Considered:**
  1. *4-Project Clean/Onion (`Domain`, `Application`, `Infrastructure`, `Api`) + MediatR + AutoMapper:* High boilerplate; for 1 aggregate (`User`) and 5 endpoints, most files are pass-through glue.
  2. *Raw Minimal APIs injecting `AppDbContext` directly in `Program.cs`:* Fast to type, slower to unit-test business rules in isolation, weaker extension seams.
  3. **Chosen — 2-Project Solution (`UserManagement.Api` + `UserManagement.Api.Tests`) with Internal Feature/Layer Boundaries:** Thin `[ApiController]` controllers (`Controllers/`), business & authorization logic in focused services (`Services/`), explicit immutable C# `record` DTOs (`Contracts/`), domain entity/enums (`Domain/`), and EF Core persistence (`Data/`).
- **Why:** Gives reviewers clean separation of HTTP, domain rules, and data access without multi-assembly ceremony. If the service grows into a larger platform later, `Domain`, `Services`, and `Data` split cleanly along existing namespaces.

### ADR-2: Persistence, Migrations & Seed Data — EF Core 10 + SQLite
- **Options Considered:**
  1. *EF Core InMemory:* Cannot verify real SQL queries, relational constraints/unique indexes, or EF migrations.
  2. *PostgreSQL / SQL Server required via Docker:* Adds startup friction if a reviewer opens the `.sln` in Visual Studio / Rider and presses `F5` without Docker running.
  3. **Chosen — EF Core 10 + SQLite (`Data Source=App_Data/usermanagement.db`):** Real relational engine, enforces unique email index, supports real EF Core migrations, zero external setup.
- **Migrations & Seeding Strategy:**
  - Commit EF Core code migrations under `src/UserManagement.Api/Data/Migrations/` **and** generate a readable SQL script at `migrations/001_InitialCreate.sql` (directly satisfying *"ggf. Datenbank-Migrationsskripten"*).
  - On startup, `DbInitializer` runs `await db.Database.MigrateAsync()` and idempotently seeds two demo accounts (in `Development` / when `SeedDemoUsers = true`) using passwords that satisfy the >= 16-char policy:
    - **Admin:** `admin@medifox.local` / `Admin!Medifox2026#` (`Role = Admin`)
    - **Regular User:** `user@medifox.local` / `User!Medifox2026#` (`Role = User`)

### ADR-3: Security Design — Hashing, JWT, RBAC & Error Handling
- **Password Hashing & Policy:** `IPasswordHasher<User>` / `PasswordHasher<User>` from `Microsoft.AspNetCore.Identity` (built into the ASP.NET Core shared framework — PBKDF2 with HMAC-SHA512, 128-bit random salt, 100,000 iterations, constant-time verification). Passwords must be `16–128` characters with at least one uppercase, lowercase, digit, and special character (`[^a-zA-Z0-9]`). Because EF Core parameterizes all queries and passwords are only ever passed to PBKDF2 (never raw SQL), SQL-like characters (`'`, `;`, `--`, etc.) are safely accepted without injection risk.
- **JWT Bearer Authentication (Minimal Claims — No PII):**
  - `HMAC-SHA256` signed tokens via `JwtOptions` (`Issuer`, `Audience`, `SigningKey` >= 32 bytes validated at startup, `ExpirationMinutes = 60`).
  - Minimal non-PII JWT claims: `sub` (User `Guid`), `role` (`"Admin"` or `"User"`), `jti`. **No `email` or name PII in the JWT payload** — the login response (`AuthResponse.user`) returns profile details for the immediate UI, and `GET /api/users/{sub}` fetches them on reload.
  - Configure `JwtBearerOptions.MapInboundClaims = false` with `TokenValidationParameters.NameClaimType = "sub"` and `RoleClaimType = "role"` so claims are identical in C# `ClaimsPrincipal` and in the Angular client.
- **Creation, Anti-Enumeration & RBAC Policy Matrix:**
  - `POST /api/users` supports **both** anonymous self-registration (always `Role = User`) and Admin user creation (`Role = User | Admin`):
    - Anonymous + `Role == User` (or omitted) -> **Always returns `202 Accepted`** with a generic message (`{ "message": "If the provided email is eligible, the account has been registered." }`) whether the email is new or already exists (running dummy `HashPassword` on duplicates to prevent timing/enumeration leaks).
    - Anonymous + `Role == Admin` -> `403 Forbidden` (blocks privilege escalation).
    - Authenticated `Admin` -> `201 Created` (`User` or `Admin`, with `UserResponse` + `Location` header), or `409 Conflict` on duplicate email (safe because Admins already have full user visibility).
    - Authenticated regular `User` -> `403 Forbidden` (account management belongs to Admins).
  - `GET /api/users` -> `[Authorize(Roles = "Admin")]` (`401` anonymous, `403` regular user).
  - `GET /api/users/{id:guid}` -> `[Authorize]`; service checks `caller.IsAdmin || caller.UserId == id` **before** querying EF Core, returning `403 Forbidden` immediately for any other ID.
  - `DELETE /api/users/{id:guid}` -> `[Authorize]`; service checks `caller.IsAdmin || caller.UserId == id` **before** querying EF Core (`403 Forbidden` for any other ID). Soft-deactivates the account (`IsActive = false`, `DeactivatedAtUtc = UtcNow`, returning `204 No Content`). Regular users **can** deactivate themselves; an `Admin` attempting to deactivate themselves is rejected with `409 Conflict` to prevent accidental admin lockout.
- **Validation & ProblemDetails:**
  - DTO validation attributes + `IValidatableObject` (email format, non-empty names, password `16–128` chars with upper, lower, digit, and special character) return standard `400` `ValidationProblemDetails`.
  - `AddProblemDetails()` + `GlobalExceptionHandler : IExceptionHandler` maps domain results and unexpected exceptions to RFC 9457 `ProblemDetails` (`400`, `401`, `403`, `404`, `409`, `500`).

### ADR-4: Swagger / OpenAPI Setup (.NET 10)
- Use .NET 10's built-in `Microsoft.AspNetCore.OpenApi` (`AddOpenApi` with a Bearer `IOpenApiDocumentTransformer` and XML doc comments enabled via `<GenerateDocumentationFile>true</GenerateDocumentationFile>`) mapped to `/swagger/v1/swagger.json`, paired with `Swashbuckle.AspNetCore.SwaggerUI` at `/swagger` (`http://localhost:5080/swagger`).
  - *Why this pairing:* Avoids `Microsoft.OpenApi` v1/v2 assembly conflicts on .NET 10 while giving reviewers the familiar Swagger UI with the green **Authorize (Bearer JWT)** button so every protected endpoint can be tested interactively in the browser.
- Export static `swagger.json` to the repository root automatically via an integration test / verification step so the committed spec never drifts from the code.

### ADR-5: Minimal Angular Frontend Architecture
- **App (`client/`):** Angular 22 standalone application (`--minimal --standalone --routing --style=css --ssr=false`), zero third-party UI framework bloat, clean responsive CSS (~150 lines).
- **Dev Proxy (`client/proxy.conf.json`):** Forwards `/api/**` to `http://localhost:5080`, eliminating CORS issues during `npm start` (API also enables `Development` CORS for `http://localhost:4200` as a fallback).
- **3 Focused Views + 3 Core Utilities:**
  - `auth.service.ts` (Signal-backed session state in `sessionStorage`, JWT payload decode for `sub`/`role` — no email PII in token), `auth.interceptor.ts` (attaches `Authorization: Bearer <token>`), `auth.guards.ts` (`authGuard`, `adminGuard`).
  - `login.component.ts` — Login form + 1-click "Demo Admin" / "Demo User" credential fill buttons + toggleable "Register New Account" mode.
  - `profile.component.ts` — Regular User (and Admin) view calling `GET /api/users/{myId}` to display own profile data, plus a "Deactivate My Account" button for regular users (`DELETE /api/users/{myId}` -> logout).
  - `users-admin.component.ts` — Admin dashboard calling `GET /api/users` (pagination controls + search/role/status filters), `POST /api/users` (create user/admin modal/panel), and `DELETE /api/users/{id}` (soft deactivate).

---

## 2. API Contract Draft

Base URL (local): `http://localhost:5080` · Content-Type: `application/json` · Error Format: `application/problem+json`

| Method & Route | Auth Requirement | Purpose | Success | Error Codes |
|---|---|---|---|---|
| `POST /api/auth/login` | Anonymous | Authenticate with email & password, receive JWT | `200 OK` | `400` invalid payload, `401` wrong credentials or deactivated user |
| `POST /api/users` | Anonymous (`User` role only) **or** `Admin` (any role) | Register / create a new user account | `202 Accepted` (anonymous) / `201 Created` (Admin) | `400` validation error, `403` non-admin assigning `Admin` or logged-in `User` creating account, `409` email already exists (Admin only) |
| `GET /api/users/{id:guid}` | Authenticated (`Admin` **or** `sub == id`) | Fetch a single user by ID | `200 OK` | `401` missing/invalid JWT, `403` regular user accessing other ID, `404` not found (Admin/self only) |
| `GET /api/users` | `Admin` only | Paginated user list with optional search/filters | `200 OK` | `400` invalid `page`/`pageSize`, `401` unauthenticated, `403` regular user |
| `DELETE /api/users/{id:guid}` | Authenticated (`Admin` **or** regular `User` deleting `sub == id`) | Soft-delete (deactivate) a user account | `204 No Content` | `401` unauthenticated, `403` regular user targeting other ID, `404` user not found, `409` admin deactivating self |

### Request & Response Shapes

```json
// POST /api/auth/login — Request
{ "email": "admin@medifox.local", "password": "Admin!Medifox2026#" }

// POST /api/auth/login — 200 OK Response (AuthResponse)
{
  "accessToken": "eyJhbGciOiJIUzI1NiIs...",
  "expiresAtUtc": "2026-12-18T12:45:00Z",
  "user": {
    "id": "b7c9e2f0-4a1d-4e8b-9c3a-1f2e3d4c5b6a",
    "email": "admin@medifox.local",
    "firstName": "System",
    "lastName": "Admin",
    "role": "Admin",
    "isActive": true,
    "createdAtUtc": "2026-12-18T11:45:00Z"
  }
}

// POST /api/users — Request (CreateUserRequest)
{
  "email": "jane.doe@example.com",
  "password": "Strong!Password2026",
  "firstName": "Jane",
  "lastName": "Doe",
  "role": "User" // Optional; defaults to "User". Setting "Admin" requires Admin JWT.
}
// -> Anonymous: 202 Accepted { "message": "If the provided email is eligible, the account has been registered." }
// -> Admin:     201 Created returns UserResponse + Location: /api/users/{id}

// GET /api/users?page=1&pageSize=10&search=jane&role=User&isActive=true — 200 OK (PagedResponse<UserResponse>)
{
  "items": [ /* UserResponse[] */ ],
  "page": 1,
  "pageSize": 10,
  "totalCount": 1,
  "totalPages": 1
}
```

---

## 3. Testing Strategy

All backend tests live in `tests/UserManagement.Api.Tests` and run in < 5 seconds via `dotnet test`:

1. **Unit Tests (`Unit/`):**
   - `PasswordSecurityTests`: Verifies PBKDF2 hashing produces unique salted hashes and validates correct/incorrect passwords.
   - `JwtTokenServiceTests`: Verifies signed JWT contains expected `sub`, `role`, `jti`, `iss`, `aud`, and `exp` claims — and **does not** contain `email` PII.
   - `UserServiceTests` (against isolated SQLite in-memory connection so real SQL constraints execute):
     - Email normalization (`Trim` + lowercase), Admin duplicate email -> `Conflict`, and Anonymous duplicate email -> generic `Accepted` (anti-enumeration).
     - Privilege-escalation prevention (`Anonymous` + `Admin` role -> `Forbidden`; logged-in `User` -> `Forbidden`).
     - Self-vs-Admin RBAC on `GetByIdAsync` (`User` requesting another GUID -> `Forbidden` before lookup).
     - Pagination math (`page`, `pageSize`, `totalCount`, `totalPages`) + `search` / `role` / `isActive` filtering.
     - Soft delete sets `IsActive = false`, allows regular `User` self-delete, blocks `User` deleting other IDs (`Forbidden`), blocks `Admin` self-deactivation (`Conflict`), and blocks deactivated login.
2. **HTTP Integration Tests (`Integration/UsersApiIntegrationTests.cs` via `WebApplicationFactory<Program>`):**
   - End-to-end HTTP tests exercising real middleware, model validation, JWT Bearer authentication, `[Authorize(Roles = "Admin")]`, and `ProblemDetails` responses:
     - Seeded Admin login -> `200 OK` + valid JWT -> `GET /api/users?page=1&pageSize=2` -> `200 OK` with metadata.
     - Anonymous self-registration (`POST /api/users`) -> `202 Accepted` (both new and duplicate email return identical `202` anti-enumeration response) -> login -> `GET /api/users/{ownId}` -> `200 OK`.
     - Password with SQL-injection payload (`P@ssw0rd123456'; DROP TABLE Users;--`) -> registers, logs in, and `Users` table remains intact.
     - Regular User calling `GET /api/users` -> `403 Forbidden`.
     - Regular User calling `GET /api/users/{adminId}` and `GET /api/users/{randomGuid}` -> `403 Forbidden` (both!).
     - Regular User calling `DELETE /api/users/{ownId}` -> `204 No Content` (subsequent login -> `401 Unauthorized`); calling `DELETE /api/users/{otherId}` -> `403 Forbidden`.
     - Anonymous calling `POST /api/users` with `"role": "Admin"` -> `403 Forbidden`.
     - Unauthenticated calling `GET /api/users` -> `401 Unauthorized`.
     - Invalid payload (`page=0`, `< 16`-char or missing-special-char password, bad email) -> `400 Bad Request` (`ValidationProblemDetails`).
     - `GET /swagger/v1/swagger.json` returns `200 OK` valid OpenAPI JSON with `Bearer` security scheme (and writes/verifies root `swagger.json`).

---

## 4. Scope & Trade-offs Table (MVP vs. Future Extensions for `README.md`)

| Capability | Source | Decision | Rationale (`ponytail` / 4–5h MVP Trade-off) |
|---|---|---|---|
| Create User, Get Single User, Paginated List, Login (JWT), Admin vs. Self RBAC (`403`) | Spec Must-Have | **Build in MVP** | Core assessment deliverables; 100% covered by unit + integration tests. |
| **Search & Filtering** (`search` name/email, `role`, `isActive`) | Optional Extension #3 | **Build in MVP** | ~15 lines of `IQueryable` composition on `GET /api/users`; high practical value, zero structural bloat. |
| **Soft Delete / Deactivate Account** (`IsActive`, `DELETE /api/users/{id}`) | Optional Extension #2 | **Build in MVP** | ~20 lines of code; demonstrates non-destructive lifecycle management and blocks deactivated logins cleanly. |
| Localhost Swagger UI (with JWT Authorize) + exported `swagger.json` | Project Requirement | **Build in MVP** | Fast interactive verification for reviewers without needing Postman. |
| Minimal Angular UI (Login, Self Profile, Admin List/Filter/Create/Deactivate) | Project Requirement | **Build in MVP** | Demonstrates full-stack integration using standalone components + dev proxy. |
| EF Migrations + `migrations/001_InitialCreate.sql` + `Dockerfile` / `docker-compose.yml` | Spec Packaging | **Build in MVP** | Reviewers can inspect raw SQL, run natively via `dotnet run`, or run via Docker. |
| **Update User Data & Password Reset** | Optional Extension #1 | **Defer -> Document in `README.md`** | A secure password reset requires time-limited one-time reset tokens, out-of-band email delivery, and separate self-change (`currentPassword`) vs. admin-update DTOs (to prevent role self-elevation). Shipping a naive unverified password overwrite endpoint would be a security anti-pattern. |
| **Refresh Tokens & Immediate Token Revocation** | Production Hardening | **Defer -> Document in `README.md`** | MVP uses short-lived stateless access tokens (60 min) + login block on deactivated users. Production would add rotating refresh tokens + short (5–10 min) access tokens or a revocation/session version check. |
| **Rate Limiting, Lockout & Audit Trail** | Production Hardening | **Defer -> Document in `README.md`** | Production login/registration endpoints should add ASP.NET Core `RateLimiter` per IP/account, failed-login backoff, and an append-only `AuditEvents` table for admin actions. |
| **PostgreSQL + `HttpOnly` Cookie BFF Auth** | Production Hardening | **Defer -> Document in `README.md`** | SQLite + `sessionStorage` Bearer token keeps local review frictionless; production multi-instance deployment swaps EF provider to PostgreSQL and moves browser token storage to `SameSite=Strict; HttpOnly; Secure` cookies via a BFF. |

---

## 5. Planned File Structure & Step-by-Step TDD Implementation Checklist

### Planned Repository Layout

```text
ResMed_Medifox_TestTask/
├── .gitignore
├── UserManagement.sln
├── IMPLEMENTATION_PLAN.md
├── README.md
├── swagger.json                          # Exported OpenAPI 3.x spec from running API
├── Dockerfile                            # Multi-stage .NET 10 API image
├── docker-compose.yml                    # One-command API (+ Swagger) container startup
├── migrations/
│   └── 001_InitialCreate.sql             # Generated idempotent SQL migration script
├── scripts/
│   └── package-zip.sh                    # Clean submission ZIP builder (excludes bin/obj/node_modules/.git)
├── src/
│   └── UserManagement.Api/
│       ├── UserManagement.Api.csproj
│       ├── Program.cs
│       ├── appsettings.json
│       ├── appsettings.Development.json
│       ├── Common/
│       │   ├── ServiceResult.cs          # Lightweight result/error union (NotFound, Forbidden, Conflict, Unauthorized)
│       │   ├── ClaimsPrincipalExtensions.cs
│       │   └── GlobalExceptionHandler.cs
│       ├── Domain/
│       │   ├── User.cs
│       │   └── UserRole.cs
│       ├── Contracts/
│       │   ├── AuthContracts.cs          # LoginRequest, AuthResponse
│       │   └── UserContracts.cs          # CreateUserRequest, UserQueryParameters, UserResponse, PagedResponse<T>
│       ├── Data/
│       │   ├── AppDbContext.cs
│       │   ├── DbInitializer.cs          # Auto-migrate + deterministic Admin/User seeding
│       │   └── Migrations/
│       ├── Services/
│       │   ├── JwtOptions.cs
│       │   ├── IJwtTokenService.cs
│       │   ├── JwtTokenService.cs
│       │   ├── IAuthService.cs
│       │   ├── AuthService.cs
│       │   ├── IUserService.cs
│       │   └── UserService.cs
│       └── Controllers/
│           ├── AuthController.cs
│           └── UsersController.cs
├── tests/
│   └── UserManagement.Api.Tests/
│       ├── UserManagement.Api.Tests.csproj
│       ├── Unit/
│       │   ├── JwtTokenServiceTests.cs
│       │   └── UserServiceTests.cs
│       └── Integration/
│           ├── ApiWebApplicationFactory.cs
│           └── UsersApiIntegrationTests.cs
└── client/                               # Minimal Angular 22 standalone frontend
    ├── package.json
    ├── angular.json
    ├── proxy.conf.json
    └── src/
        ├── styles.css
        └── app/
            ├── app.config.ts
            ├── app.routes.ts
            ├── app.component.ts
            ├── core/
            │   ├── models.ts
            │   ├── auth.service.ts
            │   ├── auth.interceptor.ts
            │   └── auth.guards.ts
            └── pages/
                ├── login.component.ts
                ├── profile.component.ts
                └── users-admin.component.ts
```

> **Environment Notes Discovered During Recon:**
> - Installed .NET SDK is **`.NET 10.0.402`** (`net10.0`). In restricted sandboxes where `$HOME` is unset, prefix `dotnet` CLI commands with `DOTNET_CLI_HOME=/tmp/dotnet-home`.
> - Global `ng` binary is `@angular/cli` v22.3.2 on Node `v22.23.5`. Scaffold and run Angular via `ng` / `npm run` scripts inside `client/`.

---

### Task 1: Solution Scaffolding, Domain Model, EF Core SQLite & Migrations

**Files:**
- Create: `.gitignore`, `UserManagement.sln`, `.config/dotnet-tools.json`
- Create: `src/UserManagement.Api/UserManagement.Api.csproj`, `src/UserManagement.Api/Domain/UserRole.cs`, `src/UserManagement.Api/Domain/User.cs`, `src/UserManagement.Api/Data/AppDbContext.cs`, `src/UserManagement.Api/Data/Migrations/*`, `migrations/001_InitialCreate.sql`
- Create: `tests/UserManagement.Api.Tests/UserManagement.Api.Tests.csproj`, `tests/UserManagement.Api.Tests/Unit/AppDbContextTests.cs`

**Interfaces:**
- Produces:
  - `public enum UserRole { User = 0, Admin = 1 }`
  - `public sealed class User` (`Guid Id`, `string Email`, `string FirstName`, `string LastName`, `string PasswordHash`, `UserRole Role`, `bool IsActive = true`, `DateTimeOffset CreatedAtUtc`, `DateTimeOffset? DeactivatedAtUtc`)
  - `public sealed class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options)` with `DbSet<User> Users` and unique index `IX_Users_Email` on `Email`.

- [ ] **Step 1: Initialize git repo, `.gitignore`, `.NET 10` solution, and project files** (`UserManagement.Api` referencing `Microsoft.EntityFrameworkCore.Sqlite`, `Microsoft.EntityFrameworkCore.Design`, `Microsoft.AspNetCore.Authentication.JwtBearer`, `Microsoft.AspNetCore.OpenApi`, `Swashbuckle.AspNetCore.SwaggerUI`; `UserManagement.Api.Tests` referencing `xunit`, `Microsoft.NET.Test.Sdk`, `xunit.runner.visualstudio`, `Microsoft.AspNetCore.Mvc.Testing`).
- [ ] **Step 2: Write failing `AppDbContextTests`** asserting SQLite migration creation and `DbUpdateException` when inserting two `User` rows with duplicate `Email`.
- [ ] **Step 3: Run `dotnet test` to verify failure**, then implement `UserRole`, `User`, `AppDbContext`, generate `InitialCreate` EF migration, and export `migrations/001_InitialCreate.sql`.
- [ ] **Step 4: Re-run `dotnet test` to verify PASS**, then commit (`chore: scaffold solution and EF Core SQLite user schema`).

---

### Task 2: Password Hashing, JWT Token Service & Login Service (TDD)

**Files:**
- Create: `src/UserManagement.Api/Common/ServiceResult.cs`
- Create: `src/UserManagement.Api/Contracts/AuthContracts.cs`, `src/UserManagement.Api/Contracts/UserContracts.cs`
- Create: `src/UserManagement.Api/Services/JwtOptions.cs`, `src/UserManagement.Api/Services/IJwtTokenService.cs`, `src/UserManagement.Api/Services/JwtTokenService.cs`, `src/UserManagement.Api/Services/IAuthService.cs`, `src/UserManagement.Api/Services/AuthService.cs`
- Test: `tests/UserManagement.Api.Tests/Unit/JwtTokenServiceTests.cs`, `tests/UserManagement.Api.Tests/Unit/AuthServiceTests.cs`

**Interfaces:**
- Consumes: `User`, `UserRole`, `AppDbContext`
- Produces:
  - `ServiceErrorKind { Validation, Unauthorized, Forbidden, NotFound, Conflict }` and `ServiceResult<T>`
  - `(string Token, DateTimeOffset ExpiresAtUtc) IJwtTokenService.CreateToken(User user)`
  - `Task<ServiceResult<AuthResponse>> IAuthService.LoginAsync(LoginRequest request, CancellationToken ct = default)`

- [ ] **Step 1: Write failing unit tests in `JwtTokenServiceTests` & `AuthServiceTests`** covering: valid login returns signed JWT with `sub`, `role`, `jti` claims (and NO `email` claim); wrong password returns `Unauthorized`; unknown email returns identical `Unauthorized` message; deactivated user (`IsActive = false`) returns `Unauthorized`; uppercase/padded email logs in cleanly.
- [ ] **Step 2: Run `dotnet test` to verify failure.**
- [ ] **Step 3: Implement DTO contracts, `ServiceResult<T>`, `JwtOptions` (fail-fast validation for `< 32`-byte key), `JwtTokenService`, and `AuthService` using `IPasswordHasher<User>`.**
- [ ] **Step 4: Run `dotnet test` to verify PASS**, then commit (`feat: implement JWT token generation and login service`).

---

### Task 3: User Management Service — Create, Self/Admin Get, Paginated/Filtered List & Soft Delete (TDD)

**Files:**
- Create: `src/UserManagement.Api/Services/CallerContext.cs`, `src/UserManagement.Api/Services/IUserService.cs`, `src/UserManagement.Api/Services/UserService.cs`, `src/UserManagement.Api/Data/DbInitializer.cs`
- Test: `tests/UserManagement.Api.Tests/Unit/UserServiceTests.cs`

**Interfaces:**
- Consumes: `AppDbContext`, `IPasswordHasher<User>`, `ServiceResult<T>`, `UserContracts`
- Produces:
  - `public readonly record struct CallerContext(Guid? UserId, UserRole? Role) { public bool IsAuthenticated => UserId.HasValue; public bool IsAdmin => Role == UserRole.Admin; }`
  - `IUserService`:
    - `Task<ServiceResult<CreateUserOutcome>> CreateAsync(CreateUserRequest request, CallerContext caller, CancellationToken ct = default)`
    - `Task<ServiceResult<UserResponse>> GetByIdAsync(Guid id, CallerContext caller, CancellationToken ct = default)`
    - `Task<ServiceResult<PagedResponse<UserResponse>>> ListAsync(UserQueryParameters query, CallerContext caller, CancellationToken ct = default)`
    - `Task<ServiceResult<bool>> DeactivateAsync(Guid id, CallerContext caller, CancellationToken ct = default)`

- [ ] **Step 1: Write failing unit tests in `UserServiceTests`** pinning all must-have & Review Focus invariants:
  - Anonymous creates `User` -> succeeds (`Accepted` outcome) with hashed password & normalized email; anonymous duplicate email -> still returns `Accepted` (anti-enumeration); Admin duplicate email -> `Conflict`.
  - Anonymous requests `Role = Admin` -> `Forbidden`; authenticated `User` calls `CreateAsync` -> `Forbidden`; authenticated `Admin` creates `Admin` -> succeeds (`Created` outcome).
  - `GetByIdAsync`: `User` fetching own ID -> succeeds; `User` fetching other user's ID or non-existent ID -> `Forbidden` (without leaking `NotFound`); `Admin` fetching existing/missing ID -> `Success` / `NotFound`.
  - `ListAsync`: `User` -> `Forbidden`; `Admin` -> accurate `Page`, `PageSize`, `TotalCount`, `TotalPages`, ordered deterministically by `CreatedAtUtc` descending, plus `Search` (matches `FirstName`, `LastName`, `Email`), `Role`, and `IsActive` filters.
  - `DeactivateAsync`: `User` deactivating own ID -> sets `IsActive = false` & `DeactivatedAtUtc`; `User` deactivating other/non-existent ID -> `Forbidden`; `Admin` deactivating another user -> sets `IsActive = false` & `DeactivatedAtUtc`; `Admin` deactivating self -> `Conflict`; `DbInitializer` idempotently seeds `admin@medifox.local` and `user@medifox.local`.
- [ ] **Step 2: Run `dotnet test` to verify failure.**
- [ ] **Step 3: Implement `CallerContext`, `UserService`, and `DbInitializer`.**
- [ ] **Step 4: Run `dotnet test` to verify PASS**, then commit (`feat: implement user service with RBAC, pagination, filters, and soft delete`).

---

### Task 4: Web API Controllers, JWT Pipeline, ProblemDetails, Swagger UI & End-to-End Integration Tests (TDD)

**Files:**
- Create: `src/UserManagement.Api/Common/ClaimsPrincipalExtensions.cs`, `src/UserManagement.Api/Common/GlobalExceptionHandler.cs`, `src/UserManagement.Api/Common/ServiceResultActionExtensions.cs`
- Create: `src/UserManagement.Api/Controllers/AuthController.cs`, `src/UserManagement.Api/Controllers/UsersController.cs`
- Modify: `src/UserManagement.Api/Program.cs`, `src/UserManagement.Api/appsettings.json`, `src/UserManagement.Api/appsettings.Development.json`, `src/UserManagement.Api/Properties/launchSettings.json`
- Create: `tests/UserManagement.Api.Tests/Integration/ApiWebApplicationFactory.cs`, `tests/UserManagement.Api.Tests/Integration/UsersApiIntegrationTests.cs`, `swagger.json`

**Interfaces:**
- Consumes: `IAuthService`, `IUserService`, `DbInitializer`, `JwtOptions`
- Produces: HTTP endpoints `/api/auth/login`, `/api/users`, `/api/users/{id:guid}`, OpenAPI spec at `/swagger/v1/swagger.json`, Swagger UI at `/swagger`, and exported `swagger.json` in repo root.

- [ ] **Step 1: Write failing `UsersApiIntegrationTests` using `ApiWebApplicationFactory`** (per-test temporary SQLite file) testing the full HTTP matrix (`200`, `201`, `204`, `400` `ValidationProblemDetails` including `page=0` & `pageSize=101` & weak password, `401`, `403` RBAC checks, `404`, `409`) plus fetching `/swagger/v1/swagger.json` and asserting the `Bearer` security scheme exists.
- [ ] **Step 2: Run `dotnet test` to verify failure.**
- [ ] **Step 3: Wire `Program.cs`** (`JsonStringEnumConverter`, `AddProblemDetails` + `GlobalExceptionHandler`, `AddAuthentication().AddJwtBearer` with `MapInboundClaims = false`, `AddAuthorization`, `AddOpenApi` with Bearer security scheme transformer + XML comments, `UseSwaggerUI` pointing to `/swagger/v1/swagger.json`, fixed local port `http://localhost:5080`, startup migration + seed) and implement `AuthController` + `UsersController`.
- [ ] **Step 4: Run `dotnet test` to verify all unit + integration tests PASS, export `swagger.json` to project root**, and commit (`feat: wire API controllers, JWT auth, ProblemDetails, Swagger UI, and integration tests`).

---

### Task 5: Minimal Angular Standalone Frontend (`client/`)

**Files:**
- Create: `client/*` (via `ng new client --minimal --standalone --routing --style=css --skip-git --ssr=false`)
- Create: `client/proxy.conf.json`, `client/src/app/core/models.ts`, `client/src/app/core/auth.service.ts`, `client/src/app/core/auth.interceptor.ts`, `client/src/app/core/auth.guards.ts`
- Create: `client/src/app/pages/login.component.ts`, `client/src/app/pages/profile.component.ts`, `client/src/app/pages/users-admin.component.ts`
- Modify: `client/package.json` (`start` script uses `--proxy-config proxy.conf.json`), `client/src/app/app.config.ts`, `client/src/app/app.routes.ts`, `client/src/app/app.component.ts`, `client/src/styles.css`

**Interfaces:**
- Consumes: REST API at `/api/auth/login` and `/api/users` via Angular dev proxy (`http://localhost:4200` -> `http://localhost:5080`).
- Produces: Working browser UI demonstrating Login (with 1-click demo Admin/User fill), Self-Registration, Regular User own-profile view, and Admin paginated/filterable user table + user creation + soft deactivation.

- [ ] **Step 1: Scaffold `client/` with `ng new client` (Angular 22) and configure `proxy.conf.json`** (`/api` -> `http://localhost:5080`).
- [ ] **Step 2: Implement `models.ts`, `auth.service.ts` (signals + JWT claim decode), `auth.interceptor.ts`, and `auth.guards.ts` (`authGuard`, `adminGuard`).**
- [ ] **Step 3: Implement `login.component.ts`, `profile.component.ts`, `users-admin.component.ts`, top nav shell in `app.component.ts`, and clean minimal CSS.**
- [ ] **Step 4: Verify production build (`npm --prefix client run build`) compiles with zero errors and smoke-test against running API**, then commit (`feat: add minimal Angular standalone client for login, profile, and admin user management`).

---

### Task 6: Docker Setup, Comprehensive `README.md` & Clean Submission Packaging

**Files:**
- Create: `Dockerfile`, `.dockerignore`, `docker-compose.yml`
- Create: `README.md`, `scripts/package-zip.sh`

- [ ] **Step 1: Add multi-stage `Dockerfile`, `.dockerignore`, and `docker-compose.yml`** exposing the API + Swagger UI on `http://localhost:5080/swagger` with a persisted SQLite volume and demo seeding enabled.
- [ ] **Step 2: Write `README.md`** covering:
  1. Quick Start (1-command `dotnet run`, Angular `npm start`, Docker Compose, Swagger URL, and seeded Admin/User credentials).
  2. Architectural Decisions & Security Design (directly addressing the PDF's required section).
  3. Ideas for Future Extensions (Refresh tokens, audit log, rate limiting, PostgreSQL, BFF HttpOnly cookies).
  4. Intentional Time-Boxed Omissions (why Update User / Password Reset was deferred rather than shipped without out-of-band token verification).
- [ ] **Step 3: Add `scripts/package-zip.sh`**, run full verification (`dotnet test`, `npm --prefix client run build`, `swagger.json` check, ZIP dry-run verifying no `bin/`, `obj/`, `node_modules/`, `.git/`, or `.db` artifacts leak into the archive), and commit (`docs: add Dockerfile, README, and submission packaging script`).
