import { Injectable } from '@angular/core';
import { HttpClient } from '@angular/common/http';
import { Observable, tap } from 'rxjs';
import { environment } from '../../../environments/environment';

export interface AuthResponse {
  token: string;
  userName: string;
  role: string;
  expiresAt?: string;
}

export interface RegisterRequest {
  username: string;
  email: string;
  password: string;
  fullName: string;
}

interface JwtPayload {
  sub?: string;
  unique_name?: string;
  role?: string | string[];
  exp?: number;
}

@Injectable({
  providedIn: 'root'
})
export class AuthService {
  private readonly tokenKey = 'ems_token';
  private readonly userKey = 'ems_username';
  private readonly roleKey = 'ems_role';

  constructor(private http: HttpClient) {}

  login(credentials: { username: string; password: string }): Observable<AuthResponse> {
    return this.http.post<AuthResponse>(`${environment.apiUrl}/api/Auth/login`, credentials)
      .pipe(
        tap(res => {
          this.setStorageItem(this.tokenKey, res.token);
          this.setStorageItem(this.userKey, res.userName);
          this.setStorageItem(this.roleKey, res.role);
        })
      );
  }

  register(userData: RegisterRequest): Observable<{ message: string; userId: string; userName: string; role: string }> {
    return this.http.post<{ message: string; userId: string; userName: string; role: string }>(
      `${environment.apiUrl}/api/Auth/register`,
      userData
    );
  }

  logout(): void {
    this.removeStorageItem(this.tokenKey);
    this.removeStorageItem(this.userKey);
    this.removeStorageItem(this.roleKey);
  }

  getToken(): string | null {
    return this.getStorageItem(this.tokenKey);
  }

  getUserName(): string | null {
    return this.getStorageItem(this.userKey) || this.decodePayload()?.unique_name || null;
  }

  getUserId(): string | null {
    return this.decodePayload()?.sub || null;
  }

  getRole(): string | null {
    const claimRole = this.decodePayload()?.role;
    if (Array.isArray(claimRole)) {
      return claimRole[0] || null;
    }
    return claimRole || this.getStorageItem(this.roleKey);
  }

  isAdmin(): boolean {
    return this.getRole() === 'Admin';
  }

  isAuthenticated(): boolean {
    const token = this.getToken();
    if (!token) return false;

    const payload = this.decodePayload(token);
    if (!payload) {
      this.logout();
      return false;
    }

    if (typeof payload.exp === 'number' && payload.exp * 1000 <= Date.now()) {
      this.logout();
      return false;
    }

    return true;
  }

  private decodePayload(tokenOverride?: string): JwtPayload | null {
    const token = tokenOverride ?? this.getToken();
    if (!token) return null;

    const parts = token.split('.');
    if (parts.length !== 3) return null;

    try {
      const base64Url = parts[1].replace(/-/g, '+').replace(/_/g, '/');
      const padded = base64Url.padEnd(base64Url.length + ((4 - (base64Url.length % 4)) % 4), '=');
      return JSON.parse(atob(padded)) as JwtPayload;
    } catch {
      return null;
    }
  }

  private getStorageItem(key: string): string | null {
    return typeof localStorage !== 'undefined' ? localStorage.getItem(key) : null;
  }

  private setStorageItem(key: string, value: string): void {
    if (typeof localStorage !== 'undefined') {
      localStorage.setItem(key, value);
    }
  }

  private removeStorageItem(key: string): void {
    if (typeof localStorage !== 'undefined') {
      localStorage.removeItem(key);
    }
  }
}
