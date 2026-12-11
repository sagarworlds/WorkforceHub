import { Injectable } from '@angular/core';
import { HttpClient, HttpParams } from '@angular/common/http';
import { Observable } from 'rxjs';
import { ApiService } from '../../core/services/api.service';
import { PagedResult } from '../../core/models/paged-result.model';
import { environment } from '../../../environments/environment';

export interface UserSummary {
  id: string;
  userName: string;
  email: string;
  fullName: string;
  role: string;
  isActive: boolean;
  isLockedOut?: boolean;
  twoFactorEnabled?: boolean;
  lockoutEndUtc?: string | null;
  createdDate: string;
  linkedEmployeeId: string | null;
  linkedEmployeeName: string | null;
}

export interface AdminCreateUserRequest {
  username: string;
  email: string;
  password: string;
  fullName: string;
  roleName: 'Admin' | 'Manager' | 'Employee';
}

export interface ChangePasswordRequest {
  currentPassword: string;
  newPassword: string;
}

@Injectable({
  providedIn: 'root'
})
export class UserService {
  constructor(private api: ApiService, private http: HttpClient) {}

  getUsers(): Observable<UserSummary[]> {
    return this.api.getAll<UserSummary>('api/Auth/users');
  }

  getUsersPaged(
    page: number,
    pageSize: number,
    search?: string,
    role?: string
  ): Observable<PagedResult<UserSummary>> {
    let params = new HttpParams()
      .set('page', page.toString())
      .set('pageSize', pageSize.toString());
    if (search?.trim()) params = params.set('search', search.trim());
    if (role?.trim()) params = params.set('role', role.trim());

    return this.http.get<PagedResult<UserSummary>>(`${environment.apiUrl}/api/Auth/users/paged`, { params });
  }

  createUser(payload: AdminCreateUserRequest): Observable<{ message: string; userId: string; userName: string; role: string }> {
    return this.api.post('api/Auth/users', payload);
  }

  updateUserStatus(id: string, isActive: boolean): Observable<void> {
    return this.api.put(`api/Auth/users/${id}/status`, { isActive });
  }

  updateUserRole(id: string, roleName: 'Admin' | 'Manager' | 'Employee'): Observable<void> {
    return this.api.put(`api/Auth/users/${id}/role`, { roleName });
  }

  resetUserTwoFactor(id: string): Observable<void> {
    return this.api.post<void>(`api/Auth/users/${id}/reset-2fa`, {});
  }

  changePassword(payload: ChangePasswordRequest): Observable<{ message: string }> {
    return this.api.post('api/Auth/change-password', payload);
  }
}
