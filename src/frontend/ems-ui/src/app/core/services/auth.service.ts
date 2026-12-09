import { Injectable, signal } from '@angular/core';
import { HttpClient } from '@angular/common/http';
import { catchError, map, Observable, of, tap } from 'rxjs';
import { environment } from '../../../environments/environment';

export interface AuthResponse {
  token?: string | null;
  userId?: string;
  userName: string;
  role: string;
  expiresAt?: string;
  mustChangePassword?: boolean;
}

export interface RegisterRequest {
  username: string;
  email: string;
  password: string;
  fullName: string;
  inviteCode?: string;
}

export interface AuthSession {
  userId: string;
  userName: string;
  role: string;
  expiresAtMs?: number;
  mustChangePassword?: boolean;
}

interface SessionStatusResponse {
  authenticated: boolean;
  userId?: string;
  userName?: string;
  role?: string;
  mustChangePassword?: boolean;
}

@Injectable({
  providedIn: 'root'
})
export class AuthService {
  private readonly sessionSignal = signal<AuthSession | null>(null);

  constructor(private http: HttpClient) {}

  initSession(): Observable<void> {
    return this.http
      .get<SessionStatusResponse>(`${environment.apiUrl}/api/Auth/session`, {
        withCredentials: true
      })
      .pipe(
        tap(res => {
          if (res.authenticated && res.userId && res.userName && res.role) {
            this.sessionSignal.set({
              userId: res.userId,
              userName: res.userName,
              role: res.role,
              mustChangePassword: res.mustChangePassword
            });
          } else {
            this.sessionSignal.set(null);
          }
        }),
        map(() => void 0),
        catchError(() => {
          this.sessionSignal.set(null);
          return of(void 0);
        })
      );
  }

  login(credentials: { username: string; password: string }): Observable<AuthResponse> {
    return this.http
      .post<AuthResponse>(`${environment.apiUrl}/api/Auth/login?useCookie=true`, credentials, {
        withCredentials: true
      })
      .pipe(
        tap(res => {
          const parsedExp = res.expiresAt ? Date.parse(res.expiresAt) : undefined;
          this.sessionSignal.set({
            userId: res.userId || '',
            userName: res.userName,
            role: res.role,
            expiresAtMs: parsedExp && !Number.isNaN(parsedExp) ? parsedExp : undefined,
            mustChangePassword: res.mustChangePassword
          });
        })
      );
  }

  register(userData: RegisterRequest): Observable<{ message: string; userId: string; userName: string; role: string }> {
    return this.http.post<{ message: string; userId: string; userName: string; role: string }>(
      `${environment.apiUrl}/api/Auth/register`,
      userData,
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

  isAdmin(): boolean {
    return this.getRole() === 'Admin';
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
}
