import { TestBed } from '@angular/core/testing';
import { provideRouter, Router, UrlTree } from '@angular/router';
import { ActivatedRouteSnapshot, RouterStateSnapshot } from '@angular/router';
import { provideHttpClient } from '@angular/common/http';
import { authGuard } from './auth.guard';
import { adminGuard } from './admin.guard';
import { reviewGuard } from './review.guard';
import { AuthService } from '../services/auth.service';

describe('Route Guards', () => {
  let router: Router;
  let authService: AuthService;
  const dummyRoute = {} as ActivatedRouteSnapshot;
  const dummyState = {} as RouterStateSnapshot;

  beforeEach(() => {
    TestBed.configureTestingModule({
      providers: [provideRouter([]), provideHttpClient()]
    });
    router = TestBed.inject(Router);
    authService = TestBed.inject(AuthService);
    authService.clearSession();
  });

  afterEach(() => {
    authService.clearSession();
  });

  it('authGuard redirects unauthenticated users to /login', () => {
    const result = TestBed.runInInjectionContext(() => authGuard(dummyRoute, dummyState));
    expect(result instanceof UrlTree).toBe(true);
    expect(router.serializeUrl(result as UrlTree)).toBe('/login');
  });

  it('adminGuard redirects authenticated Employee users to /dashboard', () => {
    authService.setSessionForTesting({
      userId: 'user-1',
      userName: 'user1',
      role: 'Employee',
      expiresAtMs: Date.now() + 3600_000
    });

    expect(authService.isAuthenticated()).toBe(true);
    expect(authService.isAdmin()).toBe(false);

    const result = TestBed.runInInjectionContext(() => adminGuard(dummyRoute, dummyState));
    expect(result instanceof UrlTree).toBe(true);
    expect(router.serializeUrl(result as UrlTree)).toBe('/dashboard');
  });

  it('adminGuard allows Admin users', () => {
    authService.setSessionForTesting({
      userId: 'admin-1',
      userName: 'admin',
      role: 'Admin',
      expiresAtMs: Date.now() + 3600_000
    });

    const result = TestBed.runInInjectionContext(() => adminGuard(dummyRoute, dummyState));
    expect(result).toBe(true);
  });

  it('guards redirect users with mustChangePassword to /change-password', () => {
    authService.setSessionForTesting({
      userId: 'admin-1',
      userName: 'admin',
      role: 'Admin',
      mustChangePassword: true,
      expiresAtMs: Date.now() + 3600_000
    });

    const dashState = { url: '/dashboard' } as RouterStateSnapshot;
    const changePwState = { url: '/change-password' } as RouterStateSnapshot;

    const dashResult = TestBed.runInInjectionContext(() => authGuard(dummyRoute, dashState));
    expect(router.serializeUrl(dashResult as UrlTree)).toBe('/change-password');

    const adminResult = TestBed.runInInjectionContext(() => adminGuard(dummyRoute, dashState));
    expect(router.serializeUrl(adminResult as UrlTree)).toBe('/change-password');

    const allowedResult = TestBed.runInInjectionContext(() => authGuard(dummyRoute, changePwState));
    expect(allowedResult).toBe(true);
  });

  it('reviewGuard allows Admin and Manager while blocking Employee', () => {
    authService.setSessionForTesting({
      userId: 'emp-1',
      userName: 'emp1',
      role: 'Employee',
      expiresAtMs: Date.now() + 3600_000
    });
    const empResult = TestBed.runInInjectionContext(() => reviewGuard(dummyRoute, dummyState));
    expect(router.serializeUrl(empResult as UrlTree)).toBe('/dashboard');

    authService.setSessionForTesting({
      userId: 'mgr-1',
      userName: 'mgr1',
      role: 'Manager',
      expiresAtMs: Date.now() + 3600_000
    });
    expect(TestBed.runInInjectionContext(() => reviewGuard(dummyRoute, dummyState))).toBe(true);

    authService.setSessionForTesting({
      userId: 'adm-1',
      userName: 'adm1',
      role: 'Admin',
      expiresAtMs: Date.now() + 3600_000
    });
    expect(TestBed.runInInjectionContext(() => reviewGuard(dummyRoute, dummyState))).toBe(true);
  });
});
