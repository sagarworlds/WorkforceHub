import { Routes } from '@angular/router';
import { LoginComponent } from './features/auth/login/login.component';
import { authGuard } from './core/guards/auth.guard';
import { adminGuard } from './core/guards/admin.guard';
import { reviewGuard } from './core/guards/review.guard';

export const routes: Routes = [
  { path: 'login', component: LoginComponent },
  {
    path: 'register',
    loadComponent: () => import('./features/auth/register/register.component').then(m => m.RegisterComponent)
  },
  {
    path: 'register-organization',
    loadComponent: () => import('./features/auth/register-organization/register-organization.component').then(m => m.RegisterOrganizationComponent)
  },
  {
    path: 'forgot-password',
    loadComponent: () => import('./features/auth/forgot-password/forgot-password.component').then(m => m.ForgotPasswordComponent)
  },
  {
    path: 'reset-password',
    loadComponent: () => import('./features/auth/reset-password/reset-password.component').then(m => m.ResetPasswordComponent)
  },
  {
    path: 'dashboard',
    loadComponent: () => import('./features/dashboard/dashboard.component').then(m => m.DashboardComponent),
    canActivate: [authGuard]
  },
  {
    path: 'employees',
    loadComponent: () => import('./features/employees/employee-list/employee-list.component').then(m => m.EmployeeListComponent),
    canActivate: [reviewGuard]
  },
  {
    path: 'employees/new',
    loadComponent: () => import('./features/employees/employee-form/employee-form.component').then(m => m.EmployeeFormComponent),
    canActivate: [adminGuard]
  },
  {
    path: 'employees/:id/edit',
    loadComponent: () => import('./features/employees/employee-form/employee-form.component').then(m => m.EmployeeFormComponent),
    canActivate: [adminGuard]
  },
  {
    path: 'my-profile',
    loadComponent: () => import('./features/employees/employee-profile/employee-profile.component').then(m => m.EmployeeProfileComponent),
    canActivate: [authGuard]
  },
  {
    path: 'departments',
    loadComponent: () => import('./features/departments/department-list/department-list.component').then(m => m.DepartmentListComponent),
    canActivate: [authGuard]
  },
  {
    path: 'departments/new',
    loadComponent: () => import('./features/departments/department-form/department-form.component').then(m => m.DepartmentFormComponent),
    canActivate: [adminGuard]
  },
  {
    path: 'departments/:id/edit',
    loadComponent: () => import('./features/departments/department-form/department-form.component').then(m => m.DepartmentFormComponent),
    canActivate: [adminGuard]
  },
  {
    path: 'designations',
    loadComponent: () => import('./features/designations/designation-list/designation-list.component').then(m => m.DesignationListComponent),
    canActivate: [authGuard]
  },
  {
    path: 'designations/new',
    loadComponent: () => import('./features/designations/designation-form/designation-form.component').then(m => m.DesignationFormComponent),
    canActivate: [adminGuard]
  },
  {
    path: 'designations/:id/edit',
    loadComponent: () => import('./features/designations/designation-form/designation-form.component').then(m => m.DesignationFormComponent),
    canActivate: [adminGuard]
  },
  {
    path: 'attendance',
    loadComponent: () => import('./features/attendance/attendance-list/attendance-list.component').then(m => m.AttendanceListComponent),
    canActivate: [authGuard]
  },
  {
    path: 'leave',
    loadComponent: () => import('./features/leave/leave-list/leave-list.component').then(m => m.LeaveListComponent),
    canActivate: [authGuard]
  },
  {
    path: 'leave-requests',
    redirectTo: 'leave',
    pathMatch: 'full'
  },
  {
    path: 'leave/new',
    loadComponent: () => import('./features/leave/leave-form/leave-form.component').then(m => m.LeaveFormComponent),
    canActivate: [authGuard]
  },
  {
    path: 'leave-calendar',
    loadComponent: () => import('./features/leave/leave-calendar/leave-calendar.component').then(m => m.LeaveCalendarComponent),
    canActivate: [authGuard]
  },
  {
    path: 'holidays',
    loadComponent: () => import('./features/holidays/holidays.component').then(m => m.HolidaysComponent),
    canActivate: [authGuard]
  },
  {
    path: 'users',
    loadComponent: () => import('./features/users/user-management/user-management.component').then(m => m.UserManagementComponent),
    canActivate: [adminGuard]
  },
  {
    path: 'audit-logs',
    loadComponent: () => import('./features/audit-logs/audit-log-list/audit-log-list.component').then(m => m.AuditLogListComponent),
    canActivate: [adminGuard]
  },
  {
    path: 'change-password',
    loadComponent: () => import('./features/auth/change-password/change-password.component').then(m => m.ChangePasswordComponent),
    canActivate: [authGuard]
  },
  { path: '', redirectTo: '/dashboard', pathMatch: 'full' },
  { path: '**', redirectTo: '/dashboard' }
];
