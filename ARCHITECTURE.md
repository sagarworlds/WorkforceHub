# System Architecture

## Backend Design (Clean Architecture)

The backend is structured into four production layers plus a test suite:

### 1. Domain Layer (`EMS.Domain`)
Contains core business entities with zero external dependencies:
- `Employee`, `Department`, `Designation`, `Attendance`, `LeaveRequest`, `ApplicationUser`, `ApplicationRole`, `AuditLog`

### 2. Application Layer (`EMS.Application`)
Contains business logic, contracts, DTOs, mappings, and validation rules:
- **DTOs**: Request/response models (`EmployeeDto`, `DepartmentDto`, `DesignationDto`, `AttendanceDto`, `LeaveRequestDto`, `AuthDto`, `DashboardSummaryDto`)
- **Interfaces**: `IGenericRepository<T>`, `IPasswordHasher`, `ITokenService`, `ICurrentUserService`, and service interfaces (`IEmployeeService`, `IDepartmentService`, `IDesignationService`, `IAttendanceService`, `ILeaveService`, `IDashboardService`, `IAuditLogService`)
- **Services**: Business rule enforcement, email auto-linking, overlap/duplicate checks, and bulk lookup mapping
- **Validations**: `FluentValidation` validators executed globally by `ValidationFilter`
- **Mappings**: Explicit compile-time mapping extensions (`EntityMappings`)

### 3. Infrastructure Layer (`EMS.Infrastructure`)
Handles persistence, migrations, security primitives, and JWT generation:
- **Persistence**: `ApplicationDbContext` (SQLite + populated `AuditLogs` with password redaction) and `DatabaseInitializer` (auto-migrations, password hash upgrades, email linking backfill)
- **Repositories**: `GenericRepository<T>`
- **Security & Tokens**: `Pbkdf2PasswordHasher` (PBKDF2-SHA256) and `TokenService`

### 4. API Layer (`EMS.API`)
- **Controllers**: `AuthController`, `EmployeesController`, `DepartmentsController`, `DesignationsController`, `AttendanceController`, `LeaveRequestsController`, `DashboardController`, `AuditLogsController`
- **Cross-Cutting**: `ValidationFilter`, `ExceptionHandlingMiddleware` (`ProblemDetails`), `CurrentUserService`, Serilog, CORS (`AllowedFrontend`), JWT Bearer auth, and Swagger

## Authentication & Authorization Flow
1. User logs in via `POST /api/Auth/login` or registers as an `Employee` via `POST /api/Auth/register`.
2. `Pbkdf2PasswordHasher` verifies the salted hash; `TokenService` issues a signed JWT.
3. Angular stores the token, validates expiration (`exp`) on client checks, attaches `Authorization: Bearer <token>` via `authInterceptor`, and redirects on `401`.
4. Backend `JwtBearer` middleware validates the token; controllers enforce `[Authorize]`, `[Authorize(Roles = "Admin")]`, and employee-ownership checks.
