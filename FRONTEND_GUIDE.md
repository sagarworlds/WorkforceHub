# Frontend Implementation Guide

## Angular Architecture
The frontend uses Angular **Standalone Components** organized by `core`, `layout`, and `features` under `src/frontend/ems-ui/src/app`.

### Core Services, Guards, & Interceptors
- **`ApiService`**: Central HTTP wrapper around `HttpClient` using `environment.apiUrl` (relative `/api` via `proxy.conf.json` in dev/e2e and reverse proxy in production).
- **`AuthService`**: Manages cookie-backed login (`?useCookie=true` plus two-step `/verify-2fa`), `/register` (with optional `inviteCode`), `/forgot-password` + `/reset-password`, self-service `/2fa/setup|enable|disable`, `GET /api/Auth/session` hydration via `provideAppInitializer`, silent `/api/Auth/refresh` rotation, `/api/Auth/logout`, and an in-memory Angular `signal` session (no JWTs in `localStorage`).
- **`authGuard` / `adminGuard`**: Protect authenticated routes and admin-only management routes (`/employees*`, `/departments/new|edit`, `/designations/new|edit`, `/users`, `/audit-logs`).
- **`authInterceptor`**: Attaches `withCredentials: true` (alongside `withXsrfConfiguration` for `X-XSRF-TOKEN`) and clears session to `/login` on `401 Unauthorized`.

### Feature Structure
Each module lives under `src/app/features/<feature-name>` with a dedicated service and standalone components:
- `auth`: `LoginComponent` (with 2-step MFA), `RegisterComponent`, `ForgotPasswordComponent`, `ResetPasswordComponent`, `ChangePasswordComponent` (`Account Security`: password + TOTP MFA)
- `users`: `UserManagementComponent` + `UserService` (`/users`)
- `audit-logs`: `AuditLogListComponent` + `AuditLogService` (`/audit-logs`)
- `dashboard`: `DashboardComponent` + `DashboardService` (`GET /api/Dashboard/summary`)
- `employees`: `EmployeeListComponent`, `EmployeeFormComponent`, `EmployeeProfileComponent`
- `departments`: `DepartmentListComponent`, `DepartmentFormComponent`
- `designations`: `DesignationListComponent`, `DesignationFormComponent`
- `attendance`: `AttendanceListComponent`
- `leave`: `LeaveListComponent`, `LeaveFormComponent`

## Styling Guidelines
- **Shared UI**: `ToastService` + `ToastContainerComponent`, `ConfirmDialogComponent`, and `PaginationComponent`.
- **Styling System**: Vanilla SCSS using CSS custom properties (`--primary`, `--surface`, `--border`, etc.) and shared table, form, badge, modal, toast, pagination, and spinner utilities in `src/styles.scss`.
- **Forms**: Reactive forms (`ReactiveFormsModule`) with inline validation messages and disabled default `<select>` placeholders.
