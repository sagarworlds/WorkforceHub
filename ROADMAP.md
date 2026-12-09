# Project Roadmap & Status

This document tracks implementation status across WorkforceHub (EMS).

## Completed
- [x] **Backend: Core Infrastructure & Security**
  - [x] Clean Architecture solution (`Domain`, `Application`, `Infrastructure`, `API`, `Tests`).
  - [x] EF Core SQLite `ApplicationDbContext`, migrations, and `GenericRepository<T>`.
  - [x] PBKDF2-SHA256 password hashing and JWT authentication (no plaintext passwords or open role escalation).
  - [x] Role-based (`Admin` / `Employee`) and resource-ownership authorization across all controllers.
  - [x] Global FluentValidation (`ValidationFilter`), `ProblemDetails` exception handling, and populated `AuditLogs`.
- [x] **Backend: Feature Modules**
  - [x] Consolidated `EmployeesController` (`/api/Employees` + `/me`) with N+1-free lookups and duplicate/FK checks.
  - [x] `DepartmentsController` & `DesignationsController` with referential delete protection.
  - [x] `AttendanceController` with single daily check-in enforcement and check-out validation.
  - [x] `LeaveRequestsController` with overlap checks, server-computed `TotalDays`, and JWT-derived approver ID.
  - [x] `DashboardController` (`/api/Dashboard/summary`) for live role-specific counts.
- [x] **Frontend: Layout, Auth, & Feature UIs**
  - [x] Standalone Angular architecture with `SidebarComponent` and responsive SCSS design system (`styles.scss`).
  - [x] `LoginComponent`, `RegisterComponent`, `authGuard`, `adminGuard`, JWT expiry check, and `401` interceptor handling.
  - [x] Live `DashboardComponent` powered by `/api/Dashboard/summary`.
  - [x] Full Employee, Department, Designation, My Profile, Attendance, and Leave UIs.
- [x] **Automated Testing**
  - [x] `EMS.Tests` (`xUnit` unit + `WebApplicationFactory` integration tests).
  - [x] Frontend `Vitest` specs (`App`, `AuthService`, `authGuard` / `adminGuard`, `DashboardComponent`).

- [x] **UX & Workflow Enhancements**
  - [x] Explicit static `EntityMappings` replacing `AutoMapper` (zero security advisories).
  - [x] Admin User Management (`/users`) and self-service Change Password (`/change-password`).
  - [x] Login-account link visibility on Employee Directory and company-wide Pending Leave Queue + Admin self-service tabs.
  - [x] In-app `ToastContainerComponent`, `ConfirmDialogComponent`, and search/filtering + pagination across tables.
  - [x] Admin Audit Log Viewer (`/audit-logs`), annual Leave Balances (`Casual`, `Sick`, `Earned`, `Maternity`, `Unpaid`), and CSV report exports.
  - [x] Playwright End-to-End browser tests (`e2e/workforcehub.spec.ts`).

## Future Enhancements
- [ ] Server-side cursor/offset pagination for very large datasets.
- [ ] Refresh token rotation and email-based forgot-password flow.
