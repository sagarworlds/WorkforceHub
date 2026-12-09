# WorkforceHub (EMS)

A full-stack Employee Management System built with a **Clean Architecture** ASP.NET Core Web API backend and a **Standalone Component** Angular frontend.

---

## Tech Stack

### Backend (ASP.NET Core `.NET 10`)
* **Architecture**: Clean Architecture (`EMS.Domain`, `EMS.Application`, `EMS.Infrastructure`, `EMS.API`, `EMS.Tests`)
* **Database**: Entity Framework Core with SQLite (`EMS.db`)
* **Authentication & Security**: JWT Bearer auth, PBKDF2-SHA256 salted password hashing (`Pbkdf2PasswordHasher`), role-based & ownership authorization, and global `ProblemDetails` exception handling
* **Validation & Mapping**: FluentValidation (`ValidationFilter`) and explicit static entity mapping extensions (`EntityMappings`)
* **Logging & Auditing**: Serilog file/console logging plus automated `AuditLogs` tracking (`UserId`, `RecordId`, `OldValue`, `NewValue`, `IpAddress` with sensitive fields redacted)

### Frontend (Angular 21)
* **Architecture**: Standalone Components, lazy-loaded routes, and service-based observables
* **Routing & Auth**: `authGuard`, `adminGuard`, JWT expiration validation, and HTTP `401` interceptor handling
* **Styling**: Vanilla SCSS with centralized CSS variables and shared utilities in `src/styles.scss`
* **Testing**: Vitest via `@angular/build:unit-test` (and backend `xUnit` + `WebApplicationFactory` integration tests)

---

## Key Features

* **Authentication & Self-Registration**: Login (`/login`) and employee self-registration (`/register`) with automatic email matching to existing unlinked employee profiles.
* **Admin Panel & User Management**: Employee CRUD with login-account link visibility, User Account provisioning/activation (`/users`), Department & Designation management, company-wide Pending Leave Queue + full leave history, attendance administration, and an **Audit Log Viewer** (`/audit-logs`) with actor/payload inspection.
* **Self Service (Available to both Employees and Admins)**: Personal profile (`/my-profile`), daily Clock-In/Clock-Out (`/attendance`), leave requests (`/leave`, `/leave/new`) with annual leave balance tracking, CSV report exports, change password (`/change-password`), and live role-specific dashboard metrics.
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

### 1. Configure Secrets (Production vs Development)
* **Development**: `src/backend/EMS.API/appsettings.Development.json` provides a development-only `Jwt:Key` and local CORS origins (`http://localhost:4200`, `https://localhost:4200`).
* **Production**: `appsettings.json` intentionally leaves `Jwt:Key` empty. Provide a signing key (>= 32 characters) and allowed CORS origins via environment variables or .NET User Secrets:
  ```powershell
  cd src/backend/EMS.API
  dotnet user-secrets set "Jwt:Key" "your-production-secret-key-at-least-32-chars"
  ```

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

## Seeded Test Accounts

| Username | Password | Role | Notes |
|---|---|---|---|
| `admin` | `Admin123!` | **Admin** | System administrator (`admin@ems.com`). |
| `user1` | `User123!` | **Employee** | Sample user (`user1@ems.com`). |
| `user2` | `User123!` | **Employee** | Sample user (`user2@ems.com`). |

> **First-Time Setup**: Create departments and designations as `admin`, then add employee records matching `admin@ems.com`, `user1@ems.com`, or `user2@ems.com` (or register new users with matching emails). Linking happens automatically by email.
