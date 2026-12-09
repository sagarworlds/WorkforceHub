import { TestBed } from '@angular/core/testing';
import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { AuthService } from './auth.service';

function makeJwt(payloadObj: Record<string, unknown>): string {
  const encode = (obj: Record<string, unknown>) =>
    btoa(JSON.stringify(obj)).replace(/\+/g, '-').replace(/\//g, '_').replace(/=+$/, '');
  return `${encode({ alg: 'HS256', typ: 'JWT' })}.${encode(payloadObj)}.signature`;
}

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

  it('should store token and decode role/userId on login', () => {
    const futureExp = Math.floor(Date.now() / 1000) + 3600;
    const token = makeJwt({ sub: 'user-123', unique_name: 'admin', role: 'Admin', exp: futureExp });

    service.login({ username: 'admin', password: 'secret' }).subscribe();

    const req = httpMock.expectOne(r => r.url.endsWith('/api/Auth/login'));
    expect(req.request.method).toBe('POST');
    req.flush({ token, userName: 'admin', role: 'Admin' });

    expect(service.isAuthenticated()).toBe(true);
    expect(service.isAdmin()).toBe(true);
    expect(service.getUserId()).toBe('user-123');
    expect(service.getUserName()).toBe('admin');
  });

  it('should reject and clear expired tokens', () => {
    const pastExp = Math.floor(Date.now() / 1000) - 60;
    const expiredToken = makeJwt({ sub: 'user-123', role: 'Admin', exp: pastExp });
    localStorage.setItem('ems_token', expiredToken);

    expect(service.isAuthenticated()).toBe(false);
    expect(localStorage.getItem('ems_token')).toBeNull();
  });
});
