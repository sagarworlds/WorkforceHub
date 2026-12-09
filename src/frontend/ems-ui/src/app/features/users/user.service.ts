import { Injectable } from '@angular/core';
import { Observable } from 'rxjs';
import { ApiService } from '../../core/services/api.service';

export interface UserSummary {
  id: string;
  userName: string;
  email: string;
  fullName: string;
  role: string;
  isActive: boolean;
  createdDate: string;
  linkedEmployeeId: string | null;
  linkedEmployeeName: string | null;
}

export interface AdminCreateUserRequest {
  username: string;
  email: string;
  password: string;
  fullName: string;
  roleName: 'Admin' | 'Employee';
}

export interface ChangePasswordRequest {
  currentPassword: string;
  newPassword: string;
}

@Injectable({
  providedIn: 'root'
})
export class UserService {
  constructor(private api: ApiService) {}

  getUsers(): Observable<UserSummary[]> {
    return this.api.getAll<UserSummary>('api/Auth/users');
  }

  createUser(payload: AdminCreateUserRequest): Observable<{ message: string; userId: string; userName: string; role: string }> {
    return this.api.post('api/Auth/users', payload);
  }

  updateUserStatus(id: string, isActive: boolean): Observable<void> {
    return this.api.put(`api/Auth/users/${id}/status`, { isActive });
  }

  changePassword(payload: ChangePasswordRequest): Observable<{ message: string }> {
    return this.api.post('api/Auth/change-password', payload);
  }
}
