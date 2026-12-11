# System Architecture

## Backend Design (Clean Architecture)

The backend is structured into four production layers plus a test suite:

### 1. Domain Layer (`EMS.Domain`)
Contains core business entities with zero external dependencies:
- `Organization`, `CompanyHoliday`, `Employee`, `Department`, `Designation`, `Attendance`, `LeaveRequest`, `ApplicationUser`, `ApplicationRole`, `RefreshToken`, `AuditLog` (`ITenantScoped` entities enforce `OrganizationId` isolation)

### 2. Application Layer (`EMS.Application`)
Contains business logic, contracts, DTOs, mappings, and validation rules:
- **DTOs**: Request/response models (`EmployeeDto`, `DepartmentDto`, `DesignationDto`, `AttendanceDto`, `LeaveRequestDto`, `AuthDto`, `DashboardSummaryDto`)
- **Interfaces**: `IGenericRepository<T>`, `IPasswordHasher`, `ITokenService`, `ICurrentUserService`, and service interfaces (`IEmployeeService`, `IDepartmentService`, `IDesignationService`, `IAttendanceService`, `ILeaveService`, `IDashboardService`, `IAuditLogService`)
- **Services**: Business rule enforcement, email auto-linking, overlap/duplicate checks, and bulk lookup mapping
- **Validations**: `FluentValidation` validators executed globally by `ValidationFilter`
- **Mappings**: Explicit compile-time mapping extensions (`EntityMappings`)

### 3. Infrastructure Layer (`EMS.Infrastructure`)
Handles persistence, migrations, security primitives, and JWT generation:
- **Persistence**: `ApplicationDbContext` (SQLite default + optional PostgreSQL via `Npgsql.EntityFrameworkCore.PostgreSQL`; populated `AuditLogs` redacting `PasswordHash`, `InviteTokenHash`, `ResetTokenHash`, `TotpSecret`, `PendingTotpSecret`, `RecoveryCodesHashesJson`, `MfaChallengeTokenHash`, and `Salary`) and `DatabaseInitializer` (SQLite migrations / PostgreSQL schema creation, password hash upgrades, Development-only demo seeding, and `BootstrapAdmin` non-Development initialization)
- **Repositories**: `GenericRepository<T>` with SQL-pushed `QueryAsync`
- **Security & Tokens**: `Pbkdf2PasswordHasher` (PBKDF2-SHA256), `AesGcmSecretProtector` (HKDF + AES-256-GCM encryption for TOTP secrets), `TotpHelper` (RFC 6238 TOTP + backup recovery codes), `TokenService` (with `ver` `TokenVersion`), `SmtpEmailSender`, `RealtimeNotificationService` (SSE channel hub), and `SecurityAuditLogger`

### 4. API Layer (`EMS.API`)
- **Controllers**: `AuthController` (including `AuthController.Oidc.cs`), `EmployeesController`, `DepartmentsController`, `DesignationsController`, `AttendanceController`, `LeaveRequestsController`, `HolidaysController`, `DashboardController`, `AuditLogsController`, `NotificationsController`
- **Cross-Cutting**: `ValidationFilter`, `ExceptionHandlingMiddleware` (`ProblemDetails`), `SecurityHeadersMiddleware`, `CsrfProtectionMiddleware`, `CurrentUserService` (`Admin` / `Manager` / `Employee` + `OrganizationId`), `ApiMetricsService` (`/metrics`), Serilog, CORS (`AllowedFrontend`), rate limiting (`auth`), HSTS, `/health` + `/health/live` + `/health/ready` checks (`DatabaseReadinessHealthCheck`), JWT auth (`HttpOnly` cookie + `Bearer` fallback) with `OnTokenValidated` revocation and tenant checks, and Development Swagger

## Authentication & Authorization Flow
1. User logs in via `POST /api/Auth/login` (`?useCookie=true` for SPA) or registers via `POST /api/Auth/register` (requiring an Admin-generated single-use `InviteCode` to link to an unlinked employee profile). If 2FA is enabled, `/login` returns a short-lived single-use challenge token completed at `POST /api/Auth/verify-2fa` via TOTP or backup recovery code.
2. `Pbkdf2PasswordHasher` verifies the salted hash (with 5-attempt lockout & rate limiting); `TokenService` issues a signed JWT containing `TokenVersion` (`ver`).
3. Browser SPA stores zero tokens in `localStorage`: `AuthController` issues `HttpOnly; SameSite=Strict` `ems_token` and readable `XSRF-TOKEN` cookies, while Angular hydrates an in-memory signal via `GET /api/Auth/session`, sends credentials + `X-XSRF-TOKEN`, and redirects on `401`.
4. Backend validates JWT signatures + per-request `IsActive` & `TokenVersion` in `OnTokenValidated`, checks `X-XSRF-TOKEN` in `CsrfProtectionMiddleware` for cookie-authenticated writes, and enforces `[Authorize]`, `Admin`, department-scoped `Manager` (with non-self leave approval guards), and employee-ownership checks.
