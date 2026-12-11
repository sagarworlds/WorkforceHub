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

- [x] **UX, Security Hardening, & Workflow Enhancements**
  - [x] Explicit static `EntityMappings` replacing `AutoMapper` (zero security advisories).
  - [x] Admin User Management (`/users`) and self-service Change Password (`/change-password`).
  - [x] Login-account link visibility on Employee Directory and company-wide Pending Leave Queue + Admin self-service tabs.
  - [x] In-app `ToastContainerComponent`, `ConfirmDialogComponent`, and search/filtering + pagination across tables.
  - [x] Admin Audit Log Viewer (`/audit-logs`), annual Leave Balances (`Casual`, `Sick`, `Earned`, `Maternity`, `Unpaid`), and CSV report exports with leading-whitespace formula-injection defense.
  - [x] OWASP Top 10:2021 hardening: invite-code onboarding, environment-scoped seeding (`BootstrapAdmin`), 12-char password complexity, 5-attempt lockout, auth rate limiting, per-request `TokenVersion` revocation, security headers/HSTS/tight CORS, SQL-side audit filtering with `Salary` masking, local fonts, and `HttpOnly; SameSite=Strict` cookies + CSRF validation.
  - [x] Playwright End-to-End browser tests (`e2e/workforcehub.spec.ts`) and GitHub Actions CI pipeline (`.github/workflows/ci.yml`).
  - [x] Server-side SQL pagination & filtering across Employees, Leave Requests, Attendance, User Accounts, and Audit Logs.
  - [x] Short-lived access JWTs with rotating SHA-256 refresh tokens (reuse detection + silent client refresh), configurable SMTP forgot/reset-password + invite emails, forced password-change guard, Admin lockout/unlock UX, and multi-stage non-root Docker + Nginx deployment.
  - [x] RFC 6238 MFA / TOTP two-factor authentication (AES-256-GCM encrypted secrets, local SVG QR setup, 8 single-use recovery codes + regeneration, Admin `Reset 2FA`) and optional PostgreSQL provider profile (`Database:Provider=PostgreSQL`, Docker `postgres` profile, and CI `postgres:17-alpine` verification).
  - [x] Leave approval/rejection email notifications, RFC 5545 `.ics` calendar export for approved leave, and `/health`, `/health/live`, `/health/ready` readiness probes.
  - [x] Real-time Server-Sent Events (`NotificationsController` + Angular `NotificationService` & Bell History Drawer), privacy-safe monthly **Team Leave Calendar** (`/leave-calendar`) with company holiday badges, Department `Manager` role hierarchy (`Admin` / `Manager` / `Employee` with self-approval separation of duties), and CI DevSecOps gates (strict `-p:TreatWarningsAsErrors=true`, .NET analyzers, `tsc --noEmit`, Prettier checks, `postgres:17-alpine`, and containerized `docker-smoke` verification for SQLite & PostgreSQL).
  - [x] **Company Holidays, Working-Day Leave Calculation, & Monthly Attendance Timesheets**: `HolidaysController` + `/holidays` UI (`HolidayService`), Mon–Fri working-day leave duration calculation excluding weekends & company holidays (`WorkingDaysHelper`), and `GET /api/Attendance/timesheet-export` CSV reporting.
  - [x] **Multi-Tenant Organization Isolation (`OrganizationId`)**: `Organization` + `ITenantScoped` entities, EF Core global query filters (`HasQueryFilter`), JWT `org` claim verification, self-service `/register-organization` workspace onboarding, and cross-tenant isolation.
  - [x] **Config-Driven Enterprise SSO (OIDC / OAuth2 + PKCE S256)**: `GET /api/Auth/sso/config|login|callback` with `ISecretProtector` state cookie, JWKS `id_token` validation, optional auto-provisioning, 2FA challenge handoff, and `/login` SSO integration.
  - [x] **Ops Maintenance & Observability**: Cross-platform `scripts/backup-ems.sh`, `scripts/backup-ems.ps1`, and `scripts/restore-ems.sh` database utilities plus Admin-protected Prometheus `/metrics` endpoint (`ApiMetricsService`).

## Future Enhancements
- [ ] Custom domain mapping per tenant organization and SCIM directory sync.
