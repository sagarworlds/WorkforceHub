# Frontend Implementation Guide

## Angular Architecture
The frontend uses Angular **Standalone Components** organized by `core`, `layout`, and `features` under `src/frontend/ems-ui/src/app`.

### Core Services, Guards, & Interceptors
- **`ApiService`**: Central HTTP wrapper around `HttpClient` using `environment.apiUrl`.
- **`AuthService`**: Handles `/login`, `/register`, token storage, JWT claim decoding, and `exp` expiration checking.
- **`authGuard` / `adminGuard`**: Protect authenticated routes and admin-only management routes (`/employees*`, `/departments/new|edit`, `/designations/new|edit`).
- **`authInterceptor`**: Attaches `Authorization: Bearer <token>` and logs out to `/login` on `401 Unauthorized`.

### Feature Structure
Each module lives under `src/app/features/<feature-name>` with a dedicated service and standalone components:
- `auth`: `LoginComponent`, `RegisterComponent`, `ChangePasswordComponent`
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
