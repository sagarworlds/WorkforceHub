import { Injectable, signal } from '@angular/core';
import { HttpClient } from '@angular/common/http';
import { catchError, finalize, map, Observable, of, shareReplay, switchMap, tap } from 'rxjs';
import { environment } from '../../../environments/environment';

export interface AuthResponse {
  token?: string | null;
  refreshToken?: string | null;
  userId?: string;
  userName: string;
  role: string;
  organizationId?: string;
  organizationName?: string | null;
  organizationSlug?: string | null;
  expiresAt?: string;
  mustChangePassword?: boolean;
  requiresTwoFactor?: boolean;
  twoFactorChallengeToken?: string | null;
}

export interface TwoFactorSetupResponse {
  secret: string;
  otpAuthUri: string;
  issuer: string;
  account: string;
}

export interface TwoFactorStatusResponse {
  enabled: boolean;
  remainingRecoveryCodes: number;
}

export interface RegisterRequest {
  username: string;
  email: string;
  password: string;
  fullName: string;
  inviteCode?: string;
  organizationSlug?: string;
}

export interface RegisterOrganizationRequest {
  organizationName: string;
  organizationSlug: string;
  adminUsername: string;
  adminEmail: string;
  password: string;
  fullName: string;
}

export interface SsoConfigResponse {
  enabled: boolean;
  providerName: string;
}

export interface ResetPasswordRequest {
  email: string;
  token: string;
  newPassword: string;
}

export interface AuthSession {
  userId: string;
  userName: string;
  role: string;
  organizationId?: string;
  organizationName?: string | null;
  organizationSlug?: string | null;
  expiresAtMs?: number;
  mustChangePassword?: boolean;
}

interface SessionStatusResponse {
  authenticated: boolean;
  canRefresh?: boolean;
  userId?: string;
  userName?: string;
  role?: string;
  organizationId?: string;
  organizationName?: string | null;
  organizationSlug?: string | null;
  mustChangePassword?: boolean;
}

@Injectable({
  providedIn: 'root'
})
export class AuthService {
  private readonly sessionSignal = signal<AuthSession | null>(null);
  private refreshInFlight$: Observable<boolean> | null = null;

  constructor(private http: HttpClient) {}

  initSession(): Observable<void> {
    return this.http
      .get<SessionStatusResponse>(`${environment.apiUrl}/api/Auth/session`, {
        withCredentials: true
      })
      .pipe(
        switchMap(res => {
          if (res.authenticated && res.userId && res.userName && res.role) {
            this.sessionSignal.set({
              userId: res.userId,
              userName: res.userName,
              role: res.role,
              organizationId: res.organizationId,
              organizationName: res.organizationName,
              organizationSlug: res.organizationSlug,
              mustChangePassword: res.mustChangePassword
            });
            return of(void 0);
          }

          if (res.canRefresh) {
            return this.refreshSession().pipe(map(() => void 0));
          }

          this.sessionSignal.set(null);
          return of(void 0);
        }),
        catchError(() => {
          this.sessionSignal.set(null);
          return of(void 0);
        })
      );
  }

  login(credentials: { username: string; password: string; organizationSlug?: string }): Observable<AuthResponse> {
    return this.http
      .post<AuthResponse>(`${environment.apiUrl}/api/Auth/login?useCookie=true`, credentials, {
        withCredentials: true
      })
      .pipe(
        tap(res => {
          if (!res.requiresTwoFactor) {
            this.setSessionFromResponse(res);
          }
        })
      );
  }

  verifyTwoFactor(payload: {
    challengeToken: string;
    code: string;
    isRecoveryCode: boolean;
  }): Observable<AuthResponse> {
    return this.http
      .post<AuthResponse>(`${environment.apiUrl}/api/Auth/verify-2fa?useCookie=true`, payload, {
        withCredentials: true
      })
      .pipe(tap(res => this.setSessionFromResponse(res)));
  }

  getTwoFactorStatus(): Observable<TwoFactorStatusResponse> {
    return this.http.get<TwoFactorStatusResponse>(`${environment.apiUrl}/api/Auth/2fa/status`, {
      withCredentials: true
    });
  }

  setupTwoFactor(): Observable<TwoFactorSetupResponse> {
    return this.http.post<TwoFactorSetupResponse>(
      `${environment.apiUrl}/api/Auth/2fa/setup`,
      {},
      { withCredentials: true }
    );
  }

  enableTwoFactor(code: string): Observable<{ message: string; recoveryCodes: string[] }> {
    return this.http.post<{ message: string; recoveryCodes: string[] }>(
      `${environment.apiUrl}/api/Auth/2fa/enable`,
      { code },
      { withCredentials: true }
    );
  }

  disableTwoFactor(currentPassword: string, code: string): Observable<{ message: string }> {
    return this.http.post<{ message: string }>(
      `${environment.apiUrl}/api/Auth/2fa/disable`,
      { currentPassword, code },
      { withCredentials: true }
    );
  }

  regenerateRecoveryCodes(currentPassword: string, code: string): Observable<{ message: string; recoveryCodes: string[] }> {
    return this.http.post<{ message: string; recoveryCodes: string[] }>(
      `${environment.apiUrl}/api/Auth/2fa/recovery-codes/regenerate`,
      { currentPassword, code },
      { withCredentials: true }
    );
  }

  refreshSession(): Observable<boolean> {
    if (this.refreshInFlight$) {
      return this.refreshInFlight$;
    }

    this.refreshInFlight$ = this.http
      .post<AuthResponse>(`${environment.apiUrl}/api/Auth/refresh?useCookie=true`, {}, {
        withCredentials: true
      })
      .pipe(
        tap(res => this.setSessionFromResponse(res)),
        map(() => true),
        catchError(() => {
          this.clearSession();
          return of(false);
        }),
        finalize(() => {
          this.refreshInFlight$ = null;
        }),
        shareReplay(1)
      );

    return this.refreshInFlight$;
  }

  register(userData: RegisterRequest): Observable<{ message: string; userId: string; userName: string; role: string }> {
    return this.http.post<{ message: string; userId: string; userName: string; role: string }>(
      `${environment.apiUrl}/api/Auth/register`,
      userData,
      { withCredentials: true }
    );
  }

  registerOrganization(payload: RegisterOrganizationRequest): Observable<AuthResponse> {
    return this.http
      .post<AuthResponse>(`${environment.apiUrl}/api/Auth/register-organization?useCookie=true`, payload, {
        withCredentials: true
      })
      .pipe(tap(res => this.setSessionFromResponse(res)));
  }

  getSsoConfig(): Observable<SsoConfigResponse> {
    return this.http.get<SsoConfigResponse>(`${environment.apiUrl}/api/Auth/sso/config`, {
      withCredentials: true
    });
  }

  forgotPassword(email: string, organizationSlug?: string): Observable<{ message: string }> {
    return this.http.post<{ message: string }>(
      `${environment.apiUrl}/api/Auth/forgot-password`,
      { email, organizationSlug: organizationSlug?.trim() || undefined },
      { withCredentials: true }
    );
  }

  resetPassword(payload: ResetPasswordRequest): Observable<{ message: string }> {
    return this.http.post<{ message: string }>(
      `${environment.apiUrl}/api/Auth/reset-password`,
      payload,
      { withCredentials: true }
    );
  }

  logout(): void {
    this.clearSession();
    this.http
      .post<void>(`${environment.apiUrl}/api/Auth/logout`, {}, { withCredentials: true })
      .pipe(catchError(() => of(void 0)))
      .subscribe();
  }

  clearSession(): void {
    this.sessionSignal.set(null);
  }

  setSessionForTesting(session: AuthSession | null): void {
    this.sessionSignal.set(session);
  }

  getUserName(): string | null {
    return this.sessionSignal()?.userName ?? null;
  }

  getUserId(): string | null {
    return this.sessionSignal()?.userId || null;
  }

  getRole(): string | null {
    return this.sessionSignal()?.role ?? null;
  }

  getOrganizationName(): string | null {
    return this.sessionSignal()?.organizationName ?? null;
  }

  getOrganizationSlug(): string | null {
    return this.sessionSignal()?.organizationSlug ?? null;
  }

  isAdmin(): boolean {
    return this.getRole() === 'Admin';
  }

  isManager(): boolean {
    return this.getRole() === 'Manager';
  }

  canReviewTeam(): boolean {
    return this.isAdmin() || this.isManager();
  }

  mustChangePassword(): boolean {
    return !!this.sessionSignal()?.mustChangePassword;
  }

  isAuthenticated(): boolean {
    const current = this.sessionSignal();
    if (!current) return false;

    if (typeof current.expiresAtMs === 'number' && current.expiresAtMs <= Date.now()) {
      this.clearSession();
      return false;
    }

    return true;
  }

  private setSessionFromResponse(res: AuthResponse): void {
    const parsedExp = res.expiresAt ? Date.parse(res.expiresAt) : undefined;
    this.sessionSignal.set({
      userId: res.userId || '',
      userName: res.userName,
      role: res.role,
      organizationId: res.organizationId,
      organizationName: res.organizationName,
      organizationSlug: res.organizationSlug,
      expiresAtMs: parsedExp && !Number.isNaN(parsedExp) ? parsedExp : undefined,
      mustChangePassword: res.mustChangePassword
    });
  }
}
