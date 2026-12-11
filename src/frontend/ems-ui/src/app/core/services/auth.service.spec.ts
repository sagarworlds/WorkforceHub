import { TestBed } from '@angular/core/testing';
import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { AuthService } from './auth.service';

describe('AuthService', () => {
  let service: AuthService;
  let httpMock: HttpTestingController;

  beforeEach(() => {
    localStorage.clear();
    TestBed.configureTestingModule({
      providers: [provideHttpClient(), provideHttpClientTesting()]
    });
    service = TestBed.inject(AuthService);
    httpMock = TestBed.inject(HttpTestingController);
  });

  afterEach(() => {
    httpMock.verify();
    localStorage.clear();
  });

  it('should authenticate via cookie mode without storing tokens in localStorage', () => {
    const futureIso = new Date(Date.now() + 3600_000).toISOString();

    service.login({ username: 'admin', password: 'secret' }).subscribe();

    const req = httpMock.expectOne(r => r.url.endsWith('/api/Auth/login?useCookie=true'));
    expect(req.request.method).toBe('POST');
    expect(req.request.withCredentials).toBe(true);
    req.flush({
      token: null,
      userId: 'user-123',
      userName: 'admin',
      role: 'Admin',
      expiresAt: futureIso
    });

    expect(service.isAuthenticated()).toBe(true);
    expect(service.isAdmin()).toBe(true);
    expect(service.getUserId()).toBe('user-123');
    expect(service.getUserName()).toBe('admin');
    expect(localStorage.length).toBe(0);
  });

  it('should hydrate session on startup and reject expired sessions', () => {
    service.initSession().subscribe();
    const sessionReq = httpMock.expectOne(r => r.url.endsWith('/api/Auth/session'));
    expect(sessionReq.request.withCredentials).toBe(true);
    sessionReq.flush({
      authenticated: true,
      userId: 'emp-1',
      userName: 'user1',
      role: 'Employee'
    });

    expect(service.isAuthenticated()).toBe(true);
    expect(service.isAdmin()).toBe(false);

    service.setSessionForTesting({
      userId: 'emp-1',
      userName: 'user1',
      role: 'Employee',
      expiresAtMs: Date.now() - 60_000
    });

    expect(service.isAuthenticated()).toBe(false);
    expect(service.getUserName()).toBeNull();
  });

  it('should clear session and notify backend on logout', () => {
    service.setSessionForTesting({
      userId: 'user-123',
      userName: 'admin',
      role: 'Admin'
    });

    service.logout();
    expect(service.isAuthenticated()).toBe(false);

    const logoutReq = httpMock.expectOne(r => r.url.endsWith('/api/Auth/logout'));
    expect(logoutReq.request.method).toBe('POST');
    expect(logoutReq.request.withCredentials).toBe(true);
    logoutReq.flush(null);
  });

  it('should silently refresh session during initSession when canRefresh is true', () => {
    service.initSession().subscribe();

    const sessionReq = httpMock.expectOne(r => r.url.endsWith('/api/Auth/session'));
    sessionReq.flush({ authenticated: false, canRefresh: true });

    const refreshReq = httpMock.expectOne(r => r.url.endsWith('/api/Auth/refresh?useCookie=true'));
    expect(refreshReq.request.method).toBe('POST');
    expect(refreshReq.request.withCredentials).toBe(true);
    refreshReq.flush({
      token: null,
      refreshToken: null,
      userId: 'user-123',
      userName: 'admin',
      role: 'Admin'
    });

    expect(service.isAuthenticated()).toBe(true);
    expect(service.getUserName()).toBe('admin');
  });

  it('should register an organization workspace and store organization session metadata', () => {
    service
      .registerOrganization({
        organizationName: 'Acme Corp',
        organizationSlug: 'acme',
        adminUsername: 'acmeadmin',
        adminEmail: 'admin@acme.com',
        password: 'StrongPassword#2026!',
        fullName: 'Acme Admin',
      })
      .subscribe();

    const req = httpMock.expectOne((r) =>
      r.url.endsWith('/api/Auth/register-organization?useCookie=true'),
    );
    expect(req.request.method).toBe('POST');
    expect(req.request.withCredentials).toBe(true);
    req.flush({
      token: null,
      userId: 'u-acme-1',
      userName: 'acmeadmin',
      role: 'Admin',
      organizationId: '00000000-0000-0000-0000-000000000099',
      organizationName: 'Acme Corp',
      organizationSlug: 'acme',
    });

    expect(service.isAuthenticated()).toBe(true);
    expect(service.isAdmin()).toBe(true);
    expect(service.getOrganizationName()).toBe('Acme Corp');
    expect(service.getOrganizationSlug()).toBe('acme');
  });

  it('should fetch OIDC SSO config without requiring credentials failure', () => {
    let enabled = true;
    service.getSsoConfig().subscribe((cfg) => {
      enabled = cfg.enabled;
    });

    const req = httpMock.expectOne((r) => r.url.endsWith('/api/Auth/sso/config'));
    expect(req.request.method).toBe('GET');
    req.flush({ enabled: false, providerName: 'Okta' });
    expect(enabled).toBe(false);
  });
});
