🌐 [English](../README.md) | **Deutsch**

# User Management API (ASP.NET Core 10 + Angular 22)

Ein sauber strukturiertes, sicheres und gut testbares User-Management-MVP auf Basis von **C# / ASP.NET Core 10**, **EF Core 10 (SQLite)**, **JWT-Bearer-Authentifizierung**, **Swagger / OpenAPI** sowie einem schlanken **Angular-22**-Standalone-Frontend.

---

## Projektstruktur

```text
.
├── README.md                  # Hauptdokumentation (Englisch)
├── .github/workflows/ci.yml   # GitHub Actions CI (Backend .NET 10 + Frontend Angular 22 + Einzeltest-Übersicht)
├── backend/                   # ASP.NET Core 10 API, EF-Core-SQLite-Migrationen, xUnit-Tests, swagger.json
├── frontend/                  # Minimaler Angular-22-Standalone-Client + Dev-Proxy
├── devops/                    # Dockerfiles (API + Angular/Nginx), docker-compose.yml, CI-Summary- & ZIP-Skripte
└── readme/                    # Übersetzte Dokumentation (README.de.md) & manueller curl-Demo-Leitfaden (CURL_DEMO.md)
```

---

## Schnellstart

### Voraussetzungen
- [.NET 10 SDK](https://dotnet.microsoft.com/) (`net10.0`)
- [Node.js `22.22.3+` (oder `24.15+`)](https://nodejs.org/) & npm (nur erforderlich, falls das Angular-22-Frontend lokal gestartet werden soll)
- Optional: Docker / Docker Compose

### 1. Backend-API starten (ohne externe Abhängigkeiten)

```bash
dotnet run --project backend/src/UserManagement.Api
```

Beim Start im `Development`-Modus führt die API automatisch folgende Schritte aus:
1. Wendet die EF-Core-SQLite-Migrationen an (`App_Data/usermanagement.db`).
2. Legt idempotent zwei Demo-Konten an, sodass alle Funktionen sofort getestet werden können.
3. Stellt API und Swagger UI unter **`http://localhost:5080`** bereit:
   - **Swagger UI:** `http://localhost:5080/swagger`
   - **OpenAPI-JSON:** `http://localhost:5080/swagger/v1/swagger.json` (zusätzlich statisch im Repo unter [`backend/swagger.json`](../backend/swagger.json))
   - **Health Check:** `http://localhost:5080/health`

#### Vorbefüllte Demo-Konten (`Development`)

| Rolle | E-Mail | Passwort |
|---|---|---|
| **Admin** | `admin@medifox.local` | `Admin!Medifox2026#` |
| **Regulärer Benutzer** | `user@medifox.local` | `User!Medifox2026#` |

> **Geschützte Endpunkte in Swagger UI testen:**
> 1. `POST /api/auth/login` mit einem der obigen Demo-Konten ausführen.
> 2. Den Wert von `accessToken` aus der Antwort kopieren.
> 3. In Swagger UI oben rechts auf **Authorize** klicken und das Token einfügen (ohne das Präfix `Bearer `).

### 2. Automatisierte Tests ausführen

```bash
dotnet test backend/UserManagement.sln
```

Führt 48 automatisierte Unit- und `WebApplicationFactory`-Integrationstestfälle aus (Passwort-Hashing inkl. `SuccessRehashNeeded`-Upgrade, JWT-Claim-Hygiene, `HmacSha256`-Algorithmus-Pinning & negative JWT-Fälle `expired`/`wrong_signature`/`wrong_issuer`/`wrong_audience`/`alg: none`/`unknown_sub`, sofortige JWT-Revokation bei Deaktivierung/Passwortwechsel/-Reset sowie Abweisung gefälschter Rollen über `SecurityStamp` + DB-`Role`-Prüfung, Rate Limiting `429` + `Retry-After`, RBAC `401`/`403`, Admin-vs-Admin- & Letzter-Admin-Schutz, Anti-Enumeration `202`, SQL-Injection-Sicherheit bei Sonderzeichen im Passwort, strikte Enum-Validierung, Profil-Updates & Passwortwechsel, überlaufsichere Paginierung inkl. `page=2`/literale Suche, Soft Delete, Validierung mit RFC-9457-`ProblemDetails`, Production-Smoke-Checks, konfigurierbare API-Meldungen, Verifizierung des optionalen SQL-Seeds und OpenAPI-Generierung).

### 3. Minimales Angular-Frontend starten (optional)

In einem zweiten Terminal (während die API auf Port `5080` läuft):

```bash
npm --prefix frontend install
npm --prefix frontend start
```

Anschließend **`http://localhost:4200`** öffnen. Der Entwicklungsserver leitet `/api/*` über [`frontend/proxy.conf.json`](../frontend/proxy.conf.json) direkt an `http://localhost:5080` weiter (keine CORS-Probleme; zusätzlich ist CORS für `http://localhost:4200` im `Development`-Modus aktiviert).

### 4. Start via Docker Compose (optional — Einzeiler)

`devops/docker-compose.yml` startet die API im **`Production`**-Modus ohne eingecheckten Signaturschlüssel (`JWT_SIGNING_KEY` wird beim Start zwingend verlangt) sowie mit expliziten Evaluations-Flags (`EnableSwagger`/`SeedDemoUsers`):

```bash
JWT_SIGNING_KEY="$(openssl rand -base64 48)" docker compose -f devops/docker-compose.yml up --build
```

*(Alternativ [`devops/.env.example`](../devops/.env.example) nach `devops/.env` kopieren.)*

Startet sowohl **API & Swagger UI** unter **`http://localhost:5080/swagger`** (mit persistentem SQLite-Volume `usermanagement_data`) als auch das **Angular-Frontend** (über Nginx mit `/api`-Proxy und `CSP`/`nosniff`/`X-Frame-Options`-Headern) unter **`http://localhost:4200`**.

### 5. 50 Dummy-Benutzer für Suche & Paginierung einspielen (optional)

Ein optionales Entwicklungs-Seed-Skript ([`backend/seeds/SeedDummyUsers.sql`](../backend/seeds/SeedDummyUsers.sql) – bewusst getrennt von den EF-Schema-Migrationen in `backend/migrations/`) legt **50 realistische Dummy-Benutzer** an (`*@demo.medifox.local` – 5 `Admin` / 45 `User`, 40 aktiv / 10 deaktiviert, gemeinsames Testpasswort **`Dummy!Medifox2026#`**), ohne automatisierte Tests oder Produktionsmigrationen zu beeinflussen.

1. **API einmalig starten** (damit die EF-Migrationen die SQLite-Datenbank und die 2 Demo-Konten anlegen):
   ```bash
   dotnet run --project backend/src/UserManagement.Api
   ```
2. **50-Benutzer-Seed-Skript anwenden** (idempotent – mehrfach ausführbar):
   ```bash
   sqlite3 backend/src/UserManagement.Api/App_Data/usermanagement.db < backend/seeds/SeedDummyUsers.sql
   ```
3. **Anzahl prüfen** (`52` Benutzer insgesamt = 2 Demo + 50 Dummy):
   ```bash
   sqlite3 backend/src/UserManagement.Api/App_Data/usermanagement.db \
     "SELECT Role, IsActive, COUNT(*) FROM Users GROUP BY Role, IsActive;"
   ```
4. **Paginierung, Suche & Filter testen** in Angular (`http://localhost:4200`) oder Swagger (`http://localhost:5080/swagger`):
   - `GET /api/users?page=1&pageSize=10` → 6 Seiten (`totalCount: 52`)
   - `GET /api/users?search=mueller` → Treffer über Vorname, Nachname und E-Mail
   - `GET /api/users?role=Admin&isActive=true` → nur aktive Admins
   - `GET /api/users?isActive=false` → 10 deaktivierte Dummy-Konten
5. **Bei Bedarf sauber zurückrollen** (entfernt ausschließlich `@demo.medifox.local`-Konten):
   ```bash
   sqlite3 backend/src/UserManagement.Api/App_Data/usermanagement.db < backend/seeds/SeedDummyUsers.down.sql
   ```

### 6. Sauberes Abgabe-ZIP erstellen

```bash
./devops/package-zip.sh
```

Erzeugt `dist/UserManagement-Submission.zip` ohne `bin/`, `obj/`, `node_modules/`, `dist/`, `.git/` oder lokale `.db`-Dateien.

---

## API-Übersicht & Sicherheitsmatrix

Basis-URL: `http://localhost:5080` · Fehlerformat: RFC 9457 `application/problem+json` (`ProblemDetails` / `ValidationProblemDetails`).

| Methode & Route | Berechtigung | Verhalten & Statuscodes |
|---|---|---|
| `POST /api/auth/login` | Anonym | Prüft Zugangsdaten und Aktiv-Status. Rate-Limiting pro IP (`RateLimiting:AuthPermitLimit`, Standard `10`/Min. → `429 Too Many Requests` + `Retry-After`). Liefert `200 OK` (`AuthResponse`) oder eine identische generische `401 Unauthorized`-Antwort (mit Dummy-PBKDF2-Prüfung zur Laufzeitangleichung). |
| `POST /api/users` | Anonym (nur `User`) oder `Admin` (beliebige Rolle) | Rate-Limiting pro IP (`10`/Min. → `429` + `Retry-After`).<br>**Anonym:** Liefert stets `202 Accepted` mit generischer Meldung, sodass die Registrierungsantwort selbst keine Existenz preisgibt (vollständiger Schutz gegen Enumeration & Squatting erfordert die unter „Ausgelassene Punkte“ beschriebene E-Mail-Verifizierung). Anforderung der Rolle `Admin` liefert `403 Forbidden`.<br>**Admin:** Liefert `201 Created` (inkl. `Location`-Header) bzw. `409 Conflict` bei doppelter E-Mail.<br>**Angemeldeter regulärer `User`:** `403 Forbidden`. |
| `GET /api/users/{id}` | Authentifiziert (`Admin` oder `sub == id`) | Liefert `200 OK` (`UserResponse`). Reguläre Benutzer erhalten bei fremden IDs **und** bei nicht existierenden GUIDs bereits *vor* der Datenbankabfrage `403 Forbidden` (verhindert IDOR und GUID-Enumeration). Admins erhalten `404 Not Found` für unbekannte IDs. |
| `GET /api/users` | Nur `Admin` | Paginierte Benutzerliste (`1 <= page <= 10000`, `1 <= pageSize <= 100`, überlaufsicherer `long`-Offset-Kurzschluss) mit optionalen Filtern `search` (Vorname, Nachname, E-Mail), `role` und `isActive`. Deterministisch sortiert nach `CreatedAtUtc` absteigend. Liefert `401` (anonym), `403` (regulärer Benutzer) bzw. `400` bei ungültigen Paginierungsparametern. |
| `PUT /api/users/{id}` | Authentifiziert (`Admin` oder `sub == id`) | Aktualisiert `firstName` und `lastName` (schmales DTO verhindert Over-Posting von `role`/`isActive`). Liefert `200 OK` (`UserResponse`), `400`, `401`, `403` (vor DB-Abfrage für Nicht-Admins) oder `404`. |
| `PUT /api/users/{id}/password` | Authentifiziert (`Admin` oder `sub == id`) | Rate-Limiting pro IP (`10`/Min. → `429` + `Retry-After`). Ändert bzw. setzt das Passwort neu (inkl. 16–128-Zeichen-Komplexitätsprüfung) und rotiert `SecurityStamp`, sodass bisherige JWTs sofort ungültig werden. Beim eigenen Passwortwechsel muss `currentPassword` verifiziert und ein abweichendes neues Passwort gewählt werden; Admins können Passwörter regulärer Benutzer neu setzen, jedoch nicht das Passwort eines anderen Admins (`403 Forbidden`). Liefert `204 No Content`, `400`, `401`, `403`, `404` oder `429`. |
| `DELETE /api/users/{id}` | Authentifiziert (`Admin` oder regulärer `User` für `sub == id`) | Soft Delete / Deaktivierung (`IsActive = false`, `DeactivatedAtUtc = UtcNow`, Rotation von `SecurityStamp`, Antwort `204 No Content`). Deaktivierte Konten können sich nicht mehr anmelden und bereits ausgestellte JWTs werden bei Folgeaufrufen sofort abgelehnt (`401`). Reguläre Benutzer können sich selbst deaktivieren (`403` bei fremden IDs). Admins erhalten `409 Conflict` beim Versuch, sich selbst oder den letzten aktiven Administrator zu deaktivieren. |

### Passwortrichtlinie, SQL-Injection-Schutz & Transportsicherheit
- Passwörter müssen **16–128 Zeichen** lang sein und mindestens einen Großbuchstaben, einen Kleinbuchstaben, eine Ziffer sowie ein nicht-alphanumerisches Zeichen (`!char.IsLetterOrDigit(c)`, Unicode-fähig) enthalten.
- Alle Datenbankabfragen sind über EF Core vollständig parametrisiert; Klartextpasswörter werden ausschließlich an `PasswordHasher<User>` (PBKDF2-HMAC-SHA512, 128-Bit-Salt, 100.000 Iterationen) übergeben. Sonderzeichen wie `'`, `;` oder `--` werden sicher verarbeitet, ohne Risiko einer SQL-Injection.
- **Transportsicherheit:** Die lokale Entwicklung läuft für einen reibungslosen Start ohne selbstsignierte Zertifikate über HTTP (`http://localhost:5080`). Im Produktivbetrieb erfolgt die TLS-Terminierung am Reverse Proxy / Ingress (kombiniert mit `UseForwardedHeaders()` für Rate-Limiting pro realer Client-IP); ASP.NET Core aktiviert außerhalb von `Development` `UseHsts()`, und `devops/nginx.conf` setzt `Content-Security-Policy`, `X-Content-Type-Options: nosniff`, `X-Frame-Options: DENY` und `Referrer-Policy: no-referrer`.

### Datensparsames JWT-Design (keine PII) & aktive Sitzungsprüfung
- Signiert mit HMAC-SHA256 (`Jwt:SigningKey` >= 32 Bytes beim Start validiert, `ValidAlgorithms` auf `HS256` fixiert).
- Enthält ausschließlich nicht-personenbezogene Claims: `sub` (Benutzer-`Guid`), `role` (`Admin` / `User`), `sstamp` (`SecurityStamp`-`Guid`), `jti`, `iss`, `aud`, `exp`.
- E-Mail-Adresse und Name werden bewusst **nicht** im JWT abgelegt, sondern beim Login über `AuthResponse.user` bzw. beim Neuladen über `GET /api/users/{sub}` bezogen.
- `JwtBearerEvents.OnTokenValidated` prüft `IsActive`, `SecurityStamp` und `Role` in einer einzigen indizierten Primärschlüsselabfrage gegen die Datenbank – damit werden Tokens bei Deaktivierung, Passwortwechsel, Admin-Reset oder Rollenabweichung sofort abgewiesen.

---

## Architekturentscheidungen & Abwägungen

1. **Feature-orientierte 2-Projekt-Lösung (`backend/src/UserManagement.Api` + `backend/tests/UserManagement.Api.Tests`)**
   - *Entscheidung:* Klare interne Schichtentrennung (`Controllers/` -> `Services/` -> `Data/` + `Domain/` + `Contracts/` + `Extensions/`) innerhalb eines API-Projekts statt einer 4-Projekt-Onion-Architektur mit MediatR und AutoMapper.
   - *Begründung:* Für ein fokussiertes MVP mit einem Aggregat (`User`) erzeugen zusätzliche Assemblies und Mediator-Boilerplate unnötige Indirektion ohne funktionalen Mehrwert. Geschäftslogik und gebündelte RBAC-Guards liegen sauber in testbaren Services (`AuthService`, `UserService`), die DI-Registrierung in `ServiceCollectionExtensions` (sodass `Program.cs` kompakt bei ~55 Zeilen bleibt) und Controller bleiben über `ServiceResultActionExtensions` schlanke 2-Zeilen-HTTP-Adapter. Bei weiterem Wachstum lassen sich die bestehenden Namespaces nahtlos in separate Projekte aufteilen.

2. **EF Core 10 + SQLite + exportierte Schema-DDL**
   - *Entscheidung:* SQLite (`Microsoft.EntityFrameworkCore.Sqlite`) mit eingecheckten EF-Core-Migrationen (`backend/src/UserManagement.Api/Data/Migrations/`) sowie reinen DDL-Skripten (`backend/migrations/001_InitialCreate.sql`, `002_AddSecurityStamp.sql`); optionale Entwicklungs-Seeds liegen getrennt in `backend/seeds/`.
   - *Begründung:* Im Gegensatz zum EF-InMemory-Provider erzwingt SQLite echte relationale Constraints (Unique-Index `IX_Users_Email`) und führt echtes SQL aus, benötigt jedoch keinerlei lokale Datenbank-Installation für Reviewer. `DateTimeOffset`-Spalten nutzen einen ISO-8601-UTC-`ValueConverter`, sodass `ORDER BY CreatedAtUtc DESC` zuverlässig in SQLite übersetzt wird.

3. **Defense-in-Depth für RBAC, aktive Sitzungsprüfung & Anti-Enumeration**
   - *Entscheidung:* Rollen- und Besitzprüfungen greifen sowohl über `[Authorize]`-Attribute als auch explizit im `UserService` (via `CallerContext`) *vor* Datenbankabfragen; `IsActive`, `SecurityStamp` und `Role` werden bei jedem authentifizierten Request geprüft; anonyme Registrierungen liefern stets `202 Accepted`; JWTs bleiben frei von PII; sicherheitsrelevante Aktionen werden strukturiert ohne PII über `ILogger` protokolliert.
   - *Begründung:* Schützt wirksam gegen IDOR, GUID-Probing, gültige Alt-Tokens nach Passwortwechsel, gefälschte Rollen-Claims und PII-Offenlegung im Token – bei minimaler Komplexität.

4. **Integriertes .NET-10-OpenAPI + Swagger UI**
   - *Entscheidung:* Kombination aus `Microsoft.AspNetCore.OpenApi` (mit eigenem Bearer-`IOpenApiDocumentTransformer` und XML-Kommentaren) und `Swashbuckle.AspNetCore.SwaggerUI`.
   - *Begründung:* Vermeidet `Microsoft.OpenApi`-v1/v2-Konflikte unter .NET 10 und bietet gleichzeitig die gewohnte interaktive Swagger UI inklusive Bearer-Authorize-Button und statischer [`backend/swagger.json`](../backend/swagger.json).

5. **Schlankes Angular-22-Standalone-Frontend**
   - *Entscheidung:* Standalone-Komponenten, Angular Signals, funktionale `HttpInterceptorFn` & Route-Guards, keine externen UI-Frameworks und lokale Entwicklung über [`frontend/proxy.conf.json`](../frontend/proxy.conf.json).
   - *Begründung:* Demonstriert den vollständigen End-to-End-Fluss (Login, Registrierung, eigenes Profil inkl. Selbst-Deaktivierung, Admin-Übersicht mit Paginierung/Filtern/Anlage/Deaktivierung) bei minimalem Footprint (~90 kB gzipped).

---

## Umfang & Bewertung optionaler Erweiterungen

| Optionale Erweiterung aus der Aufgabe | Status | Einordnung |
|---|---|---|
| **Suche & Filterung** (`search`, `role`, `isActive`) | **Umgesetzt** | Kompakt und parametrisiert über `IQueryable<User>` in `GET /api/users`. |
| **Soft Delete / Konto deaktivieren** (`DELETE /api/users/{id}`) | **Umgesetzt** | Bewahrt Nachvollziehbarkeit (`IsActive`, `DeactivatedAtUtc`), sperrt deaktivierte Logins, erlaubt Selbst-Deaktivierung für reguläre Benutzer und verhindert Admin-Selbst-Aussperrung. |
| **Benutzerdaten aktualisieren & Passwort neu setzen** (`PUT /api/users/{id}`, `PUT /api/users/{id}/password`) | **Umgesetzt** | Schmales Profil-DTO (`firstName`, `lastName`) verhindert Rollen-Over-Posting; eigener Passwortwechsel prüft `currentPassword`; Admins können Passwörter anderer Benutzer neu setzen; direkt auf der Angular-Seite **My Profile** nutzbar. |

---

## Ideen für zukünftige Erweiterungen

- **Refresh-Tokens & Redis-Caching für Revokation:** Kurzlebige Access-Tokens (5–10 Min.) kombiniert mit gehashten, rotierenden Refresh-Tokens sowie Redis-Caching für `IsActive`/`SecurityStamp`/`Role` (mit ereignisgesteuerter Invalidierung), um die DB-Abfrage pro Request bei hoher Last zu vermeiden.
- **Verteiltes Rate Limiting & progressiver Konto-Lockout:** Eingebaute ASP.NET Core `AddRateLimiter`-Policies schützen `/api/auth/login`, `/api/users` und `/api/users/{id}/password` bereits pro Instanz; im Multi-Instanz-Betrieb empfiehlt sich eine zentrale Durchsetzung via Redis / API-Gateway (inkl. `UseForwardedHeaders()`) ergänzt um DB-gestützten exponentiellen Konto-Backoff.
- **Persistenter Audit-Trail & Konto-Reaktivierung:** Ergänzung der strukturierten `ILogger`-Sicherheitsereignisse um eine Append-only-Tabelle `AuditEvents` sowie einen Admin-Endpunkt `POST /api/users/{id}/reactivate`.
- **Produktions-Datenbank, Unicode-Suche & Browser-Auth-Härtung:** Wechsel des EF-Providers auf PostgreSQL (`pg_trgm`-GIN / `ILIKE` + Keyset-Paginierung), Verwaltung von Signaturschlüsseln in einem Secret Manager (Azure Key Vault / AWS Secrets Manager) inklusive Key-Rotation (`kid`) sowie BFF-Pattern mit `HttpOnly; Secure; SameSite=Strict`-Cookies statt `sessionStorage`.
- **Observability:** OpenTelemetry-Tracing/-Metriken und strukturiertes JSON-Logging mit strikter Redaktion sensibler Daten.

---

## Bewusst ausgelassene Punkte aufgrund der Zeitbegrenzung

- **„Passwort vergessen“-E-Mail-Reset-Flow (Out-of-Band-Token-Versand):** Authentifizierte Passwortwechsel (mit Prüfung von `currentPassword`) sowie Passwort-Resets durch Admins für reguläre Benutzer sind umgesetzt; ein unauthentifizierter „Passwort vergessen“-Prozess mit zeitlich begrenzten, einmalig verwendbaren kryptografischen Reset-Tokens per E-Mail/SMTP wurde als zukünftige Erweiterung zurückgestellt.
- **E-Mail-Verifizierungsfluss:** Eine anonyme Registrierung via `POST /api/users` gibt `202 Accepted` zurück, sodass die Registrierungsantwort selbst keine Kontoexistenz verrät; das vollständige Schließen des Register-then-Login-Orakels sowie der Schutz gegen E-Mail-Squatting erfordern eine Freischaltung per signiertem Bestätigungslink via E-Mail.
- **Automatisierte Frontend-E2E-Tests (Playwright/Cypress):** Der Fokus der Testabdeckung liegt auf umfassenden Backend-Unit- und HTTP-Integrationstests; Browser-E2E-Tests wurden im Rahmen des MVP-Umfangs zurückgestellt.

---

## Hinweis zu Umfang & eingesetzten Werkzeugen

- **Kern-API vs. Extras:** Das ASP.NET-Core-10-Backend, das Sicherheitsmodell, die EF-Core-Migrationen und die automatisierten Tests bilden das Kern-Deliverable (~4–5 Std. Zielumfang). Das minimale Angular-22-Frontend, Docker Compose, GitHub Actions CI, zweisprachige READMEs und der `curl`-Leitfaden wurden als optionale Reviewer-Hilfen ergänzt.
- **KI-Unterstützung:** KI-gestützte Entwicklung wurde planbasiert eingesetzt, um Boilerplate, wiederkehrende Testfälle, Angular-Templates und Übersetzungen zu beschleunigen. Sämtliche Architekturentscheidungen, Sicherheitsinvarianten (PII-freie JWTs, `SecurityStamp` + DB-`Role`-Prüfung, Pre-Lookup-`403`, Rate Limiting, Admin-Governance-Regeln), Code-Review-Refactorings und End-to-End-Verifikationen wurden eigenständig gesteuert, geprüft und verifiziert.
