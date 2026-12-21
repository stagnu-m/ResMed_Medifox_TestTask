🌐 **English** | [Deutsch](readme/README.de.md)

# User Management API (ASP.NET Core 10 + Angular 22)

A clean, secure, testable User Management MVP built with **C# / ASP.NET Core 10**, **EF Core 10 (SQLite)**, **JWT Bearer authentication**, **Swagger / OpenAPI**, and a minimal **Angular 22** standalone frontend.

---

## Repository Structure

```text
.
├── README.md                  # Main documentation (English)
├── .github/workflows/ci.yml   # GitHub Actions CI (Backend .NET 10 + Frontend Angular 22 + per-test summary)
├── backend/                   # ASP.NET Core 10 API, EF Core SQLite migrations, xUnit tests, swagger.json
├── frontend/                  # Minimal Angular 22 standalone client + dev proxy
├── devops/                    # Dockerfiles (API + Angular/Nginx), docker-compose.yml, CI summary & ZIP scripts
└── readme/                    # Translated documentation (README.de.md) & manual curl demo guide (CURL_DEMO.md)
```

---

## Quick Start

### Prerequisites
- [.NET 10 SDK](https://dotnet.microsoft.com/) (`net10.0`)
- [Node.js 22+](https://nodejs.org/) & npm (only required for running the Angular frontend)
- Optional: Docker / Docker Compose

### 1. Run the Backend API (Zero External Setup)

```bash
dotnet run --project backend/src/UserManagement.Api
```

On startup in `Development` mode, the API automatically:
1. Applies EF Core SQLite migrations (`App_Data/usermanagement.db`).
2. Idempotently seeds two demo accounts so you can test immediately.
3. Serves the API and Swagger UI on **`http://localhost:5080`**:
   - **Swagger UI:** `http://localhost:5080/swagger`
   - **OpenAPI JSON:** `http://localhost:5080/swagger/v1/swagger.json` (also committed statically as [`backend/swagger.json`](backend/swagger.json))
   - **Health Check:** `http://localhost:5080/health`

#### Seeded Demo Accounts (`Development`)

| Role | Email | Password |
|---|---|---|
| **Admin** | `admin@medifox.local` | `Admin!Medifox2026#` |
| **Regular User** | `user@medifox.local` | `User!Medifox2026#` |

> **Testing protected endpoints in Swagger UI:**
> 1. Execute `POST /api/auth/login` with one of the accounts above.
> 2. Copy the `accessToken` value from the response.
> 3. Click the green **Authorize** button in Swagger UI and paste the token (without the `Bearer ` prefix).

### 2. Run the Automated Tests

```bash
dotnet test backend/UserManagement.sln
```

Runs 37 automated unit and `WebApplicationFactory` integration tests covering password hashing, JWT claim hygiene, immediate JWT revocation on deactivation, rate limiting (`429` + `Retry-After`), RBAC (`401`/`403`), anti-enumeration (`202`), SQL-injection-safe password handling, strict enum validation, profile updates & password changes, overflow-safe pagination/filtering, soft delete, validation (`400` ProblemDetails), configurable API messages, opt-in SQL seed verification, and OpenAPI generation.

### 3. Run the Minimal Angular Frontend (Optional)

In a second terminal (while the API is running on port `5080`):

```bash
npm --prefix frontend install
npm --prefix frontend start
```

Open **`http://localhost:4200`**. The dev server uses [`frontend/proxy.conf.json`](frontend/proxy.conf.json) to proxy `/api/*` directly to `http://localhost:5080` (no CORS friction; `Development` CORS for `http://localhost:4200` is also enabled as a fallback).

### 4. Run via Docker Compose (Optional)

```bash
docker compose -f devops/docker-compose.yml up --build
```

Exposes both the **API & Swagger UI** at **`http://localhost:5080/swagger`** (with a persisted SQLite volume `usermanagement_data`) and the **Angular UI** (served via Nginx with `/api` proxying) at **`http://localhost:4200`**.

### 5. Seed 50 Dummy Users for Search & Pagination Testing (Optional)

An opt-in SQL migration ([`backend/migrations/002_SeedDummyUsers.sql`](backend/migrations/002_SeedDummyUsers.sql)) seeds **50 realistic dummy users** (`*@demo.medifox.local` — 5 `Admin` / 45 `User`, 40 active / 10 deactivated, shared test password **`Dummy!Medifox2026#`**) without polluting automated tests or production databases.

1. **Start the API once** (so `InitialCreate` creates the SQLite DB and seeds the 2 demo accounts):
   ```bash
   dotnet run --project backend/src/UserManagement.Api
   ```
2. **Apply the 50-user seed script** (idempotent — safe to re-run):
   ```bash
   sqlite3 backend/src/UserManagement.Api/App_Data/usermanagement.db < backend/migrations/002_SeedDummyUsers.sql
   ```
3. **Verify the seeded counts** (`52` total users = 2 demo + 50 dummy):
   ```bash
   sqlite3 backend/src/UserManagement.Api/App_Data/usermanagement.db \
     "SELECT Role, IsActive, COUNT(*) FROM Users GROUP BY Role, IsActive;"
   ```
4. **Test pagination, search & filters** in Angular (`http://localhost:4200`) or Swagger (`http://localhost:5080/swagger`):
   - `GET /api/users?page=1&pageSize=10` → 6 pages (`totalCount: 52`)
   - `GET /api/users?search=mueller` → matches across first name, last name, and email
   - `GET /api/users?role=Admin&isActive=true` → active admins only
   - `GET /api/users?isActive=false` → 10 deactivated dummy accounts
5. **Roll back when finished** (removes only `@demo.medifox.local` accounts):
   ```bash
   sqlite3 backend/src/UserManagement.Api/App_Data/usermanagement.db < backend/migrations/002_SeedDummyUsers.down.sql
   ```

### 6. Build a Clean Submission ZIP

```bash
./devops/package-zip.sh
```

Generates `dist/UserManagement-Submission.zip` excluding `bin/`, `obj/`, `node_modules/`, `dist/`, `.git/`, and local `.db` files.

---

## API Overview & Security Matrix

Base URL: `http://localhost:5080` · Error format: RFC 9457 `application/problem+json` (`ProblemDetails` / `ValidationProblemDetails`).

| Method & Route | Authorization | Behavior & Status Codes |
|---|---|---|
| `POST /api/auth/login` | Anonymous | Validates credentials and active status. Rate-limited per IP (`RateLimiting:AuthPermitLimit`, default `10`/min → `429 Too Many Requests` + `Retry-After`). Returns `200 OK` (`AuthResponse`) or identical generic `401 Unauthorized` (with dummy PBKDF2 verification to equalize timing). |
| `POST /api/users` | Anonymous (`User` only) or `Admin` (any role) | Rate-limited per IP (`10`/min → `429` + `Retry-After`).<br>**Anonymous:** Always returns `202 Accepted` with a generic message for both new and already-registered emails (prevents email enumeration); requesting `Admin` role returns `403 Forbidden`.<br>**Admin:** Returns `201 Created` (+ `Location` header) or `409 Conflict` on duplicate email.<br>**Authenticated regular `User`:** `403 Forbidden`. |
| `GET /api/users/{id}` | Authenticated (`Admin` or `sub == id`) | Returns `200 OK` (`UserResponse`). Regular users requesting another existing ID **or** a random non-existent GUID receive `403 Forbidden` *before* querying the database (prevents IDOR and GUID enumeration). Admins receive `404 Not Found` for unknown IDs. |
| `GET /api/users` | `Admin` only | Paginated user list (`1 <= page <= 10000`, `1 <= pageSize <= 100`, overflow-safe `long` offset short-circuit) with optional `search` (first name, last name, email), `role`, and `isActive` filters. Ordered deterministically by `CreatedAtUtc` descending. Returns `401` if anonymous, `403` if regular user, `400` if pagination bounds are violated. |
| `PUT /api/users/{id}` | Authenticated (`Admin` or `sub == id`) | Updates `firstName` and `lastName` (narrow DTO prevents `role`/`isActive` over-posting). Returns `200 OK` (`UserResponse`), `400`, `401`, `403` (checked before DB lookup for non-admins), or `404`. |
| `PUT /api/users/{id}/password` | Authenticated (`Admin` or `sub == id`) | Changes/sets a user's password (enforces 16–128 char complexity policy). Changing your own password requires verifying `currentPassword` and choosing a different password; Admins may set a new password for another user without `currentPassword`. Returns `204 No Content`, `400`, `401`, `403`, or `404`. |
| `DELETE /api/users/{id}` | Authenticated (`Admin` or regular `User` deleting `sub == id`) | Soft-deletes (deactivates) the user (`IsActive = false`, `DeactivatedAtUtc = UtcNow`, returns `204 No Content`). Deactivated users can no longer log in and any previously issued JWT is rejected immediately (`401`) on subsequent API calls. Regular users can deactivate themselves (`403` for other IDs). Admins receive `409 Conflict` if attempting to deactivate themselves to prevent lockout. |

### Password Policy & Input Safety
- Passwords must be **16–128 characters** and include at least one uppercase letter, lowercase letter, digit, and special character (`[^a-zA-Z0-9]`).
- All SQL queries are strictly parameterized by EF Core, and raw passwords are only passed to `PasswordHasher<User>` (PBKDF2-HMAC-SHA512, 128-bit salt, 100,000 iterations) — special characters such as `'`, `;`, or `--` are safely accepted without SQL injection risk.

### Minimal-Claim JWT Design (No PII)
- Signed with HMAC-SHA256 (`Jwt:SigningKey` >= 32 bytes validated at startup).
- Contains only non-PII claims: `sub` (User `Guid`), `role` (`Admin` / `User`), `jti`, `iss`, `aud`, `exp`.
- Email and display names are intentionally omitted from the JWT payload and served via `AuthResponse.user` on login or `GET /api/users/{sub}` on reload.

---

## Architectural Decisions & Trade-offs

1. **Feature-Organized 2-Project Solution (`backend/src/UserManagement.Api` + `backend/tests/UserManagement.Api.Tests`)**
   - *Decision:* Keep clean internal boundaries (`Controllers/` -> `Services/` -> `Data/` + `Domain/` + `Contracts/` + `Extensions/`) inside a single API project rather than splitting into a 4-project Clean/Onion architecture with MediatR and AutoMapper.
   - *Rationale:* For a focused 1-aggregate MVP, extra assemblies and mediator glue add indirection without clarity. Business rules and centralized RBAC guards live in testable services (`AuthService`, `UserService`), DI wiring lives in `ServiceCollectionExtensions` (keeping `Program.cs` concise at ~55 lines), and controllers remain thin 2-line HTTP adapters via `ServiceResultActionExtensions`. Existing namespaces split cleanly into separate projects if the domain expands later.

2. **EF Core 10 + SQLite + Committed SQL Script**
   - *Decision:* Use SQLite (`Microsoft.EntityFrameworkCore.Sqlite`) with committed EF Core migrations (`backend/src/UserManagement.Api/Data/Migrations/`) and an exported DDL script ([`backend/migrations/001_InitialCreate.sql`](backend/migrations/001_InitialCreate.sql)).
   - *Rationale:* Unlike EF InMemory, SQLite enforces real relational constraints (`IX_Users_Email` unique index) and executes real SQL queries while requiring zero external database setup for reviewers. `DateTimeOffset` properties use an ISO-8601 UTC `ValueConverter` so `ORDER BY CreatedAtUtc DESC` translates cleanly in SQLite.

3. **Defense-in-Depth RBAC & Anti-Enumeration**
   - *Decision:* Enforce role/ownership rules in **both** ASP.NET Core `[Authorize]` attributes and `UserService` (via `CallerContext`) *before* any database lookup; return `202 Accepted` on anonymous `POST /api/users`; keep JWT claims PII-free.
   - *Rationale:* Prevents IDOR, GUID probing, email enumeration, and JWT payload PII exposure without adding infrastructure complexity.

4. **Built-in .NET 10 OpenAPI + Swagger UI**
   - *Decision:* Pair `Microsoft.AspNetCore.OpenApi` (with a custom Bearer `IOpenApiDocumentTransformer` and XML docs) with `Swashbuckle.AspNetCore.SwaggerUI`.
   - *Rationale:* Avoids `Microsoft.OpenApi` v1/v2 conflicts on .NET 10 while giving reviewers interactive Swagger UI testing with JWT Bearer authorization and a committed [`backend/swagger.json`](backend/swagger.json).

5. **Minimal Angular 22 Standalone Frontend**
   - *Decision:* Standalone components, Angular Signals, functional `HttpInterceptorFn` & route guards, zero UI library dependencies, and [`frontend/proxy.conf.json`](frontend/proxy.conf.json).
   - *Rationale:* Demonstrates full end-to-end API consumption (Login, Registration, Self Profile + Self-Deactivate, Admin Paginated/Filtered Directory + Create + Deactivate) while staying lightweight (~90 kB gzipped).

---

## Scope & Optional Extensions Evaluation

| Extension from Spec | Status | Notes |
|---|---|---|
| **Search & Filtering** (`search`, `role`, `isActive`) | **Implemented** | Composed cleanly on `IQueryable<User>` in `GET /api/users`. |
| **Soft Delete / Deactivate Account** (`DELETE /api/users/{id}`) | **Implemented** | Preserves auditability (`IsActive`, `DeactivatedAtUtc`), blocks deactivated logins, supports regular user self-delete, and blocks Admin self-lockout. |
| **Update User Data & Password Change/Reset** (`PUT /api/users/{id}`, `PUT /api/users/{id}/password`) | **Implemented** | Narrow profile DTO (`firstName`, `lastName`) prevents role over-posting; self password change requires `currentPassword`; Admin can reset another user's password; editable directly on the Angular **My Profile** page. |

---

## Ideas for Future Extensions

- **Refresh Tokens & Per-Session Revocation:** Short-lived access tokens (5–10 min) paired with hashed rotating refresh tokens and a per-user security stamp so password changes or explicit "log out everywhere" actions also revoke active sessions immediately (deactivated accounts are already revoked immediately via `JwtBearerEvents.OnTokenValidated`).
- **Distributed Rate Limiting & Progressive Account Lockout:** Single-instance ASP.NET Core `AddRateLimiter` fixed-window policies are already enabled on `/api/auth/login` and `/api/users`; for multi-replica deployments, back rate limiting with Redis / API Gateway enforcement and add DB-backed per-account exponential lockout (`FailedLoginCount`, `LockoutEndUtc`).
- **Audit Logging:** Append-only `AuditEvents` table recording logins, role assignments, creations, and account deactivations with actor ID, target ID, timestamp, and correlation ID.
- **Production Database & Browser Auth Hardening:** Swap EF provider to PostgreSQL for multi-instance deployments, move JWT signing keys to a secret manager (Azure Key Vault / AWS Secrets Manager) with key rotation (`kid`), and use a Backend-for-Frontend (BFF) with `HttpOnly; Secure; SameSite=Strict` cookies instead of browser `sessionStorage`.
- **Observability:** OpenTelemetry tracing/metrics and structured JSON logging (Serilog / `Microsoft.Extensions.Logging`) with strict PII redaction.

---

## Intentionally Omitted Due to Time Constraints

- **Forgot-Password Email Reset Flow (Out-of-Band Token Delivery):** Authenticated password changes (with `currentPassword` verification) and Admin password resets are implemented; unauthenticated "Forgot Password" email links backed by time-limited, single-use cryptographic reset tokens delivered via SMTP/email with anti-enumeration responses are deferred as a future extension.
- **Email Verification Workflow:** Anonymous `POST /api/users` currently activates the account immediately while returning `202 Accepted` to prevent email enumeration; in production, activation would be gated on clicking a signed verification link sent via email.
- **Frontend E2E Tests (Playwright/Cypress):** Backend unit and HTTP integration tests provide comprehensive automated coverage; frontend automated browser tests were deferred to stay within the 4–5 hour MVP scope.
