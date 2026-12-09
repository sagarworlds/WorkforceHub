# WorkforceHub - Project Guide

WorkforceHub (EMS) is a full-stack employee management application covering employees, departments, designations, attendance, and leave requests.

## Tech Stack
- **Backend**: .NET 10, Entity Framework Core, SQLite (`EMS.db`), FluentValidation, explicit `EntityMappings`, Serilog, PBKDF2-SHA256 password hashing, JWT Bearer auth.
- **Frontend**: Angular 21 (Standalone Components), Vanilla SCSS with CSS custom properties (`src/styles.scss`), Vitest.
- **Architecture**: Clean Architecture (`Domain` → `Application` → `Infrastructure` → `API` + `Tests`).

## Quick Start

### Backend
1. Navigate to `src/backend/EMS.API`
2. Run `dotnet run` (uses `appsettings.Development.json` in Development; configure `Jwt:Key` >= 32 chars in Production)
3. Migrations and startup checks run automatically (`EMS.db`). Ports are configured in `launchSettings.json` (`https://localhost:7013`, `http://localhost:5281`).

### Frontend
1. Navigate to `src/frontend/ems-ui`
2. Run `npm install` (first time)
3. Run `npm start` (`http://localhost:4200`)

## Testing
- Backend (`xUnit` unit + integration tests): `dotnet test EMS.slnx`
- Frontend (`Vitest`): `cd src/frontend/ems-ui; npm test -- --watch=false`

## Key Patterns
- **Backend**:
  - Controllers derive from `ApiControllerBase` for ownership validation (`CanAccessEmployeeAsync`) and rely on `ValidationFilter` + `ExceptionHandlingMiddleware`.
  - Business rules live in `EMS.Application/Services`.
- **Frontend**:
  - `ApiService` & `AuthService` handle HTTP communication and JWT lifecycle (`exp` validation + `401` interceptor logout).
  - Route access uses `authGuard` and `adminGuard`.
