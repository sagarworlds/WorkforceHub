# WorkforceHub (EMS)

A full-stack Employee Management System built with a **Clean Architecture** ASP.NET Core Web API backend and a **Standalone Component** Angular frontend.

---

## Tech Stack

### Backend (ASP.NET Core `.NET 10`)
* **Architecture**: Clean Architecture (`EMS.Domain`, `EMS.Application`, `EMS.Infrastructure`, `EMS.API`, `EMS.Tests`)
* **Database**: Entity Framework Core with SQLite (`EMS.db`) by default, plus optional PostgreSQL (`Npgsql.EntityFrameworkCore.PostgreSQL`) via `Database:Provider`
* **Authentication & Security**: Short-lived 15-minute access JWTs + rotating 7-day SHA-256 refresh tokens (with reuse detection) delivered via `HttpOnly; SameSite=Strict` cookies (plus `Bearer` API client support), RFC 6238 **TOTP Two-Factor Authentication** with HKDF + AES-256-GCM encrypted secrets (`Security:EncryptionKey`) and 8 single-use recovery codes, `XSRF-TOKEN` double-submit CSRF protection, per-request token-version revocation (`TokenVersion`), PBKDF2-SHA256 salted password hashing (`Pbkdf2PasswordHasher`), 12-character strong password validation, 5-attempt account lockout (with Admin unlock UX), fixed-window auth rate limiting, security headers + HSTS, three-tier RBAC (`Admin`, department-scoped `Manager` with separation of duties, and self-service `Employee`), and global `ProblemDetails` exception handling
* **Real-Time Alerts, Holidays, & Timesheets**: Server-Sent Events (`GET /api/Notifications/stream` + `/recent`) wired to an in-shell Notification Bell & unread history drawer (`NotificationBellComponent`), company holidays (`HolidaysController`, `/holidays`) excluded automatically from Mon–Fri leave working-day calculations (`WorkingDaysHelper`), monthly **Team Leave Calendar** (`/leave-calendar`) with holiday markers, and monthly attendance timesheet CSV export (`GET /api/Attendance/timesheet-export`)
* **Multi-Tenant Isolation & Enterprise OIDC SSO**: `Organization` + `ITenantScoped` entities enforced via EF Core global query filters and JWT `org` claims, public workspace provisioning (`POST /api/Auth/register-organization`, `/register-organization`), and config-driven OIDC/OAuth2 Authorization Code + PKCE (`S256`) login (`GET /api/Auth/sso/config|login|callback`) with JWKS `id_token` verification and `ISecretProtector` state cookies
* **Health Probes & Observability**: Anonymous `/health`, `/health/live`, and DB-verified `/health/ready` (`CanConnectAsync`) endpoints plus Prometheus text metrics at `/metrics` (`ApiMetricsService`, Admin-restricted by default)
* **Email Workflows**: Configurable SMTP delivery (`SmtpEmailSender`) for onboarding invitation codes, leave approval/rejection decision notifications, and self-service `/forgot-password` -> `/reset-password` recovery (with generic non-enumerating responses)
* **Pagination & Performance**: SQL-side `GetPagedAsync` filtering, sorting, and counting across Employees, Leave Requests, Attendance, User Accounts, and Audit Logs
* **Validation & Mapping**: FluentValidation (`ValidationFilter`) and explicit static entity mapping extensions (`EntityMappings`)
* **Logging & Auditing**: Serilog file/console logging plus automated `AuditLogs` tracking (`UserId`, `RecordId`, `OldValue`, `NewValue`, `IpAddress` with `PasswordHash`, `InviteTokenHash`, and `Salary` redacted) and security event logging (`LoginSuccess`, `LoginFailed`, `AccountLocked`, `AccessDenied`, `CsvExported`, `InviteGenerated`)

### Frontend (Angular 21)
* **Architecture**: Standalone Components, lazy-loaded routes, and service-based observables using same-origin `/api` proxy configs (`proxy.conf.json`)
* **Routing & Auth**: `authGuard`, `adminGuard`, `reviewGuard`, live SSE `NotificationService`, in-memory `signal` session hydrated via `provideAppInitializer` + `GET /api/Auth/session`, `withCredentials: true` + `withXsrfConfiguration`, and `401` interceptor handling (zero JWTs stored in `localStorage`)
* **Styling**: Vanilla SCSS with centralized CSS variables and shared utilities in `src/styles.scss`
* **Testing**: Vitest via `@angular/build:unit-test` (and backend `xUnit` + `WebApplicationFactory` integration tests)

---

## Key Features

* **Authentication, MFA, & Invite-Gated Onboarding**: Login (`/login`) with two-step TOTP/recovery-code verification, 5-attempt lockout/rate-limiting, self-service `/forgot-password` -> `/reset-password` recovery, strong 12-character password rules, and self-registration (`/register`) requiring an Admin-issued single-use **Invitation Code** (`POST /api/Employees/{id}/invite`) to link to an existing unlinked employee profile.
* **Admin & Department Manager Hierarchy**: Admin-only User Accounts + inline Role Assignment (`Admin` / `Manager` / `Employee`), `2FA`/`Locked` badges, `Unlock`, and `Reset 2FA` (`/users`), Employee CRUD & Invites, Department & Designation management, **Audit Log Viewer** (`/audit-logs`), plus department-scoped `Manager` read/review access (approving team leaves without self-approval).
* **Self Service & Team Collaboration**: Personal profile (`/my-profile`), daily Clock-In/Clock-Out (`/attendance`), leave requests (`/leave`, `/leave/new`) with annual leave balances, CSV & approved-leave `.ics` exports, monthly **Team Leave Calendar** (`/leave-calendar`), live SSE leave notifications, **Account Security** (`/change-password` with scannable QR TOTP setup & recovery code regeneration), and live role-specific dashboard metrics.
* **Server-Enforced Business Rules**:
  * Duplicate email/department/designation checks (`409 Conflict`)
  * Referential protection preventing deleting departments/designations with assigned employees
  * Single daily attendance record per employee, server-side check-in/out validation, and `CheckOutTime >= CheckInTime` enforcement
  * Server-calculated leave duration, annual leave balance quotas (`Casual`, `Sick`, `Earned`, `Maternity`, unlimited `Unpaid`), overlapping leave rejection, and `Pending`-only approval transitions
  * RFC 4180 CSV attendance and leave exports with formula-injection protection

---

## Project Structure

```text
src/
├── backend/
│   ├── EMS.Domain/         # Core domain entities
│   ├── EMS.Application/    # DTOs, interfaces, services, validators, explicit mappings
│   ├── EMS.Infrastructure/ # EF Core SQLite DbContext, migrations, password hasher, JWT service
│   ├── EMS.API/            # Controllers, validation filter, exception middleware, Program.cs
│   └── EMS.Tests/          # Unit tests and WebApplicationFactory integration tests
└── frontend/
    └── ems-ui/             # Angular standalone SPA
```

---

## Getting Started

### 1. Configure Secrets & Environment (Production vs Development)
* **Development**: `src/backend/EMS.API/appsettings.Development.json` provides a development-only `Jwt:Key` (`>= 32` chars) and local CORS origins (`http://localhost:4200`, `https://localhost:4200`). Demo accounts (`admin`, `user1`, `user2`) are seeded **only** in `Development`.
* **Production**: `appsettings.json` leaves `Jwt:Key` empty and constrains `AllowedHosts` (`localhost;127.0.0.1`). Provide secrets, hostnames, CORS origins, and the initial admin account via environment variables or .NET User Secrets:
  ```powershell
  cd src/backend/EMS.API
  dotnet user-secrets set "Jwt:Key" "your-production-secret-key-at-least-32-chars"
  dotnet user-secrets set "BootstrapAdmin:Username" "admin"
  dotnet user-secrets set "BootstrapAdmin:Email" "admin@yourcompany.com"
  dotnet user-secrets set "BootstrapAdmin:Password" "StrongInitialAdminPass#2026"
  ```
  * **Production Docker Deployment**
  ```powershell
  $env:JWT_KEY="your-production-secret-key-at-least-32-chars"
  $env:BOOTSTRAP_ADMIN_PASSWORD="StrongInitialAdminPass#2026"
  docker compose up --build -d
  ```
  * Serves the Angular SPA + `/api` reverse proxy at `http://localhost:8080` via non-root containers (`nginxinc/nginx-unprivileged` + `aspnet:10.0`). Set `Email__SmtpHost` / `SMTP_*` env vars to enable outbound invite & password-reset emails, `SECURITY_ENCRYPTION_KEY` (`>= 32` chars) to separate TOTP encryption keys from `JWT_KEY`, and run with `--profile postgres` (`DATABASE_PROVIDER=PostgreSQL` and `CONNECTION_STRING=...`) to use PostgreSQL instead of SQLite.
  * **Production TLS & Database Backups**: Terminate HTTPS at an upstream reverse proxy (Caddy/Traefik/Cloudflare/ALB) forwarding `X-Forwarded-Proto: https` with `ForwardedHeaders__Enabled=true`, `ALLOWED_HOSTS` set to your domain, and `HTTPS_REDIRECTION_ENABLED=false` behind TLS termination. Use `./scripts/backup-ems.sh` (`./scripts/backup-ems.ps1` on Windows) and `./scripts/restore-ems.sh` to create/restore SHA-256-verified SQLite or PostgreSQL Compose backups.

### 2. Run the Backend API
Migrations and initial seeding run automatically on startup via `DatabaseInitializer.InitializeAsync`:
```powershell
cd src/backend/EMS.API
dotnet run
```
* **HTTPS**: `https://localhost:7013` (Swagger UI: `https://localhost:7013/swagger`)
* **HTTP**: `http://localhost:5281`

### 3. Run the Frontend Angular App
```powershell
cd src/frontend/ems-ui
npm install
npm start
```
* Open `http://localhost:4200`

---

## Running Tests

### Backend Tests (`xUnit`)
```powershell
dotnet test EMS.slnx
```

### Frontend Tests (`Vitest`)
```powershell
cd src/frontend/ems-ui
npm test -- --watch=false
```

### End-to-End Browser Tests (`Playwright`)
Uses local Chrome against an isolated temporary SQLite database and Angular `e2e` dev configuration:
```powershell
cd src/frontend/ems-ui
npm run test:e2e
```

### Frontend Production Build
```powershell
cd src/frontend/ems-ui
npm run build
```

---

## Development Test Accounts (`Development` Environment Only)

| Username | Password | Role | Notes |
|---|---|---|---|
| `admin` | `Admin123!` | **Admin** | Development-only seeded administrator (`admin@ems.com`). |
| `user1` | `User123!` | **Employee** | Development-only sample user (`user1@ems.com`). |
| `user2` | `User123!` | **Employee** | Development-only sample user (`user2@ems.com`). |

> **First-Time Setup & Onboarding**: In `Development`, create departments and designations as `admin`, then add employees matching `admin@ems.com`, `user1@ems.com`, or `user2@ems.com` (verified accounts link automatically), or generate a single-use **Invite** code on an unlinked employee row in `/employees` so a new hire can link during `/register`.
