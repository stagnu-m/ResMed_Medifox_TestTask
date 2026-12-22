# Manual API Walkthrough (`curl` Demo Guide)

Copy-pasteable `curl` commands covering all core, security, and edge-case flows against `http://localhost:5080`.

> **Prerequisite:** Start the API (`dotnet run --project backend/src/UserManagement.Api` or `JWT_SIGNING_KEY="$(openssl rand -base64 48)" docker compose -f devops/docker-compose.yml up --build`).
> Optional: Seed 50 extra users first via `sqlite3 backend/src/UserManagement.Api/App_Data/usermanagement.db < backend/seeds/SeedDummyUsers.sql` for rich pagination/search results.

---

## 1. Health & OpenAPI Spec

```bash
# Health check -> 200 OK {"status":"ok"}
curl -i http://localhost:5080/health

# OpenAPI 3.1 JSON (with Bearer security scheme) -> 200 OK
curl -s http://localhost:5080/swagger/v1/swagger.json | head -n 25
```

---

## 2. Login & Inspect Minimal Non-PII JWT

```bash
# Login as seeded Admin -> 200 OK
ADMIN_LOGIN=$(curl -s -X POST http://localhost:5080/api/auth/login \
  -H "Content-Type: application/json" \
  -d '{"email":"admin@medifox.local","password":"Admin!Medifox2026#"}')
echo "$ADMIN_LOGIN"

# Extract token & ID (requires jq, or copy manually from the JSON above)
ADMIN_TOKEN=$(echo "$ADMIN_LOGIN" | jq -r '.accessToken')
ADMIN_ID=$(echo "$ADMIN_LOGIN" | jq -r '.user.id')

# Decode JWT payload -> contains ONLY sub, role, sstamp, jti, nbf, exp, iss, aud (NO email/name PII!)
echo "$ADMIN_TOKEN" | cut -d. -f2 | tr '_-' '/+' | base64 -d 2>/dev/null; echo

# Login as seeded Regular User -> 200 OK
USER_LOGIN=$(curl -s -X POST http://localhost:5080/api/auth/login \
  -H "Content-Type: application/json" \
  -d '{"email":"user@medifox.local","password":"User!Medifox2026#"}')
USER_TOKEN=$(echo "$USER_LOGIN" | jq -r '.accessToken')
USER_ID=$(echo "$USER_LOGIN" | jq -r '.user.id')

# Wrong password OR unknown email -> identical 401 Unauthorized (with PBKDF2 timing guard)
curl -i -X POST http://localhost:5080/api/auth/login \
  -H "Content-Type: application/json" \
  -d '{"email":"nobody@medifox.local","password":"Wrong!Password2026#"}'
```

---

## 3. Anonymous Registration, Anti-Enumeration & Privilege-Escalation Defense

```bash
# Register a new regular user (anonymous) -> 202 Accepted
curl -i -X POST http://localhost:5080/api/users \
  -H "Content-Type: application/json" \
  -d '{"email":"jane.demo@example.com","password":"Strong!Password2026#","firstName":"Jane","lastName":"Demo"}'

# Re-register the EXACT SAME email (anonymous) -> IDENTICAL 202 Accepted (prevents email enumeration!)
curl -i -X POST http://localhost:5080/api/users \
  -H "Content-Type: application/json" \
  -d '{"email":"jane.demo@example.com","password":"Strong!Password2026#","firstName":"Jane","lastName":"Demo"}'

# Anonymous privilege-escalation attempt ("role": "Admin") -> 403 Forbidden
curl -i -X POST http://localhost:5080/api/users \
  -H "Content-Type: application/json" \
  -d '{"email":"attacker@example.com","password":"Strong!Password2026#","firstName":"Evil","lastName":"Admin","role":"Admin"}'

# Authenticated Regular User attempting to create another user -> 403 Forbidden
curl -i -X POST http://localhost:5080/api/users \
  -H "Authorization: Bearer $USER_TOKEN" \
  -H "Content-Type: application/json" \
  -d '{"email":"friend@example.com","password":"Strong!Password2026#","firstName":"Friend","lastName":"User"}'
```

---

## 4. Password Policy, SQL-Injection Safety & Strict Enum Validation

```bash
# Weak password (< 16 chars) -> 400 Bad Request (application/problem+json)
curl -i -X POST http://localhost:5080/api/users \
  -H "Content-Type: application/json" \
  -d '{"email":"weak@example.com","password":"Short1!","firstName":"Weak","lastName":"Pass"}'

# Password containing SQL-injection payload -> 202 Accepted (parameterized EF Core + PBKDF2)
curl -i -X POST http://localhost:5080/api/users \
  -H "Content-Type: application/json" \
  -d "{\"email\":\"sqli@example.com\",\"password\":\"P@ssw0rd123456'; DROP TABLE Users;--\",\"firstName\":\"Sql\",\"lastName\":\"Safe\"}"

# Login with the SQL-injection password -> 200 OK (Users table remains intact)
curl -i -X POST http://localhost:5080/api/auth/login \
  -H "Content-Type: application/json" \
  -d "{\"email\":\"sqli@example.com\",\"password\":\"P@ssw0rd123456'; DROP TABLE Users;--\"}"

# Out-of-range numeric role ("role": 99) -> 400 Bad Request (StrictJsonStringEnumConverter)
curl -i -X POST http://localhost:5080/api/users \
  -H "Authorization: Bearer $ADMIN_TOKEN" \
  -H "Content-Type: application/json" \
  -d '{"email":"badrole@example.com","password":"Strong!Password2026#","firstName":"Bad","lastName":"Role","role":99}'
```

---

## 5. Strict RBAC & Anti-GUID-Enumeration

```bash
# Unauthenticated request -> 401 Unauthorized
curl -i http://localhost:5080/api/users

# Regular User listing all users -> 403 Forbidden
curl -i -H "Authorization: Bearer $USER_TOKEN" http://localhost:5080/api/users

# Regular User viewing OWN profile -> 200 OK (never contains passwordHash)
curl -i -H "Authorization: Bearer $USER_TOKEN" "http://localhost:5080/api/users/$USER_ID"

# Regular User viewing Admin's profile -> 403 Forbidden
curl -i -H "Authorization: Bearer $USER_TOKEN" "http://localhost:5080/api/users/$ADMIN_ID"

# Regular User probing a random non-existent GUID -> 403 Forbidden (checked BEFORE DB lookup!)
curl -i -H "Authorization: Bearer $USER_TOKEN" \
  "http://localhost:5080/api/users/00000000-0000-0000-0000-000000000999"

# Admin querying a non-existent GUID -> 404 Not Found
curl -i -H "Authorization: Bearer $ADMIN_TOKEN" \
  "http://localhost:5080/api/users/00000000-0000-0000-0000-000000000999"
```

---

## 6. Admin User Creation, Pagination, Search & Filters

```bash
# Admin creates a new user -> 201 Created (+ Location header)
CREATED_USER=$(curl -s -i -X POST http://localhost:5080/api/users \
  -H "Authorization: Bearer $ADMIN_TOKEN" \
  -H "Content-Type: application/json" \
  -d '{"email":"created.by.admin@example.com","password":"Strong!Password2026#","firstName":"Clara","lastName":"AdminCreated","role":"User"}')
echo "$CREATED_USER"

# Admin creates duplicate email -> 409 Conflict (application/problem+json)
curl -i -X POST http://localhost:5080/api/users \
  -H "Authorization: Bearer $ADMIN_TOKEN" \
  -H "Content-Type: application/json" \
  -d '{"email":"created.by.admin@example.com","password":"Strong!Password2026#","firstName":"Clara","lastName":"Dup","role":"User"}'

# Paginated Admin list -> 200 OK with page, pageSize, totalCount, totalPages
curl -s -H "Authorization: Bearer $ADMIN_TOKEN" \
  "http://localhost:5080/api/users?page=1&pageSize=5" | jq .

# Search + Role + Active filter (try after seeding backend/seeds/SeedDummyUsers.sql)
curl -s -H "Authorization: Bearer $ADMIN_TOKEN" \
  "http://localhost:5080/api/users?page=1&pageSize=10&search=mueller&role=User&isActive=true" | jq .

# Invalid pagination bounds or enum query -> 400 Bad Request (ValidationProblemDetails)
curl -i -H "Authorization: Bearer $ADMIN_TOKEN" \
  "http://localhost:5080/api/users?page=0&pageSize=101"
curl -i -H "Authorization: Bearer $ADMIN_TOKEN" \
  "http://localhost:5080/api/users?role=99"
```

---

## 7. Update Profile Name & Change / Reset Password

```bash
# Regular User updates OWN name -> 200 OK
curl -i -X PUT "http://localhost:5080/api/users/$USER_ID" \
  -H "Authorization: Bearer $USER_TOKEN" \
  -H "Content-Type: application/json" \
  -d '{"firstName":"Updated","lastName":"User"}'

# Regular User attempting to update Admin's name -> 403 Forbidden
curl -i -X PUT "http://localhost:5080/api/users/$ADMIN_ID" \
  -H "Authorization: Bearer $USER_TOKEN" \
  -H "Content-Type: application/json" \
  -d '{"firstName":"Hacked","lastName":"Admin"}'

# Self password change with wrong currentPassword -> 400 Bad Request (keeps JWT session intact)
curl -i -X PUT "http://localhost:5080/api/users/$USER_ID/password" \
  -H "Authorization: Bearer $USER_TOKEN" \
  -H "Content-Type: application/json" \
  -d '{"currentPassword":"Wrong!Password2026#","newPassword":"BrandNew!Password2026#"}'

# Self password change reusing the exact same password -> 400 Bad Request
curl -i -X PUT "http://localhost:5080/api/users/$USER_ID/password" \
  -H "Authorization: Bearer $USER_TOKEN" \
  -H "Content-Type: application/json" \
  -d '{"currentPassword":"User!Medifox2026#","newPassword":"User!Medifox2026#"}'

# Self password change with valid currentPassword -> 204 No Content (rotates SecurityStamp!)
curl -i -X PUT "http://localhost:5080/api/users/$USER_ID/password" \
  -H "Authorization: Bearer $USER_TOKEN" \
  -H "Content-Type: application/json" \
  -d '{"currentPassword":"User!Medifox2026#","newPassword":"BrandNew!Password2026#"}'

# Old $USER_TOKEN is IMMEDIATELY revoked after password change -> 401 Unauthorized (SecurityStamp check!)
curl -i -H "Authorization: Bearer $USER_TOKEN" "http://localhost:5080/api/users/$USER_ID"

# Admin resets another user's password WITHOUT knowing their currentPassword -> 204 No Content
curl -i -X PUT "http://localhost:5080/api/users/$USER_ID/password" \
  -H "Authorization: Bearer $ADMIN_TOKEN" \
  -H "Content-Type: application/json" \
  -d '{"newPassword":"User!Medifox2026#"}'

# Re-login as Regular User to get a fresh JWT with the rotated SecurityStamp for Section 8
USER_TOKEN=$(curl -s -X POST http://localhost:5080/api/auth/login \
  -H "Content-Type: application/json" \
  -d '{"email":"user@medifox.local","password":"User!Medifox2026#"}' | jq -r '.accessToken')
```

---

## 8. Soft Delete & Immediate JWT Revocation

```bash
# Admin attempting to deactivate themselves -> 409 Conflict (prevents admin lockout)
curl -i -X DELETE "http://localhost:5080/api/users/$ADMIN_ID" \
  -H "Authorization: Bearer $ADMIN_TOKEN"

# Regular User attempting to deactivate another user -> 403 Forbidden
curl -i -X DELETE "http://localhost:5080/api/users/$ADMIN_ID" \
  -H "Authorization: Bearer $USER_TOKEN"

# Login as our demo registered user (jane.demo@example.com) and self-deactivate
JANE_LOGIN=$(curl -s -X POST http://localhost:5080/api/auth/login \
  -H "Content-Type: application/json" \
  -d '{"email":"jane.demo@example.com","password":"Strong!Password2026#"}')
JANE_TOKEN=$(echo "$JANE_LOGIN" | jq -r '.accessToken')
JANE_ID=$(echo "$JANE_LOGIN" | jq -r '.user.id')

# Regular User self-deactivates -> 204 No Content
curl -i -X DELETE "http://localhost:5080/api/users/$JANE_ID" \
  -H "Authorization: Bearer $JANE_TOKEN"

# Previously valid JWT is IMMEDIATELY rejected on next call -> 401 Unauthorized (OnTokenValidated check!)
curl -i -H "Authorization: Bearer $JANE_TOKEN" "http://localhost:5080/api/users/$JANE_ID"

# Deactivated user cannot log in again -> 401 Unauthorized
curl -i -X POST http://localhost:5080/api/auth/login \
  -H "Content-Type: application/json" \
  -d '{"email":"jane.demo@example.com","password":"Strong!Password2026#"}'
```
