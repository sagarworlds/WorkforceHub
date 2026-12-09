import { TestBed } from '@angular/core/testing';
import { provideRouter, Router, UrlTree } from '@angular/router';
import { ActivatedRouteSnapshot, RouterStateSnapshot } from '@angular/router';
import { provideHttpClient } from '@angular/common/http';
import { authGuard } from './auth.guard';
import { adminGuard } from './admin.guard';
import { AuthService } from '../services/auth.service';

describe('Route Guards', () => {
  let router: Router;
  let authService: AuthService;
  const dummyRoute = {} as ActivatedRouteSnapshot;
  const dummyState = {} as RouterStateSnapshot;

  beforeEach(() => {
    localStorage.clear();
    TestBed.configureTestingModule({
      providers: [provideRouter([]), provideHttpClient()]
    });
    router = TestBed.inject(Router);
    authService = TestBed.inject(AuthService);
  });

  afterEach(() => {
    localStorage.clear();
  });

  it('authGuard redirects unauthenticated users to /login', () => {
    const result = TestBed.runInInjectionContext(() => authGuard(dummyRoute, dummyState));
    expect(result instanceof UrlTree).toBe(true);
    expect(router.serializeUrl(result as UrlTree)).toBe('/login');
  });

  it('adminGuard redirects authenticated Employee users to /dashboard', () => {
    const header = btoa(JSON.stringify({ alg: 'HS256', typ: 'JWT' }));
    const payload = btoa(JSON.stringify({
      sub: 'user-1',
      role: 'Employee',
      exp: Math.floor(Date.now() / 1000) + 3600
    }));
    localStorage.setItem('ems_token', `${header}.${payload}.sig`);

    expect(authService.isAuthenticated()).toBe(true);
    expect(authService.isAdmin()).toBe(false);

    const result = TestBed.runInInjectionContext(() => adminGuard(dummyRoute, dummyState));
    expect(result instanceof UrlTree).toBe(true);
    expect(router.serializeUrl(result as UrlTree)).toBe('/dashboard');
  });

  it('adminGuard allows Admin users', () => {
    const header = btoa(JSON.stringify({ alg: 'HS256', typ: 'JWT' }));
    const payload = btoa(JSON.stringify({
      sub: 'admin-1',
      role: 'Admin',
      exp: Math.floor(Date.now() / 1000) + 3600
    }));
    localStorage.setItem('ems_token', `${header}.${payload}.sig`);

    const result = TestBed.runInInjectionContext(() => adminGuard(dummyRoute, dummyState));
    expect(result).toBe(true);
  });
});
