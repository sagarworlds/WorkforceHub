import { Injectable } from '@angular/core';
import { HttpClient, HttpParams } from '@angular/common/http';
import { ApiService } from '../../core/services/api.service';
import { Observable } from 'rxjs';
import { PagedResult } from '../../core/models/paged-result.model';
import { environment } from '../../../environments/environment';

export interface Employee {
  id: string;
  firstName: string;
  lastName: string;
  email: string;
  phone: string;
  dateOfBirth: string;
  gender: string;
  dateOfJoining: string;
  departmentId: string;
  designationId: string;
  applicationUserId?: string | null;
  linkedUserName?: string | null;
  hasPendingInvite?: boolean;
  salary: number;
  address: string | null;
  status: string;
  isActive: boolean;
  departmentName: string;
  designationName: string;
}

export interface CreateEmployee {
  firstName: string;
  lastName: string;
  email: string;
  phone: string;
  dateOfBirth: string;
  gender: string;
  dateOfJoining: string;
  departmentId: string;
  designationId: string;
  salary: number;
  address: string | null;
  applicationUserId?: string | null;
}

export interface UpdateEmployee {
  firstName: string;
  lastName: string;
  email: string;
  phone: string;
  dateOfBirth: string;
  gender: string;
  dateOfJoining: string;
  departmentId: string;
  designationId: string;
  salary: number;
  address: string | null;
  status: string;
  isActive: boolean;
}

export interface EmployeeInvite {
  employeeId: string;
  employeeName: string;
  email: string;
  inviteCode: string;
  expiresAt: string;
}

@Injectable({
  providedIn: 'root'
})
export class EmployeeService {
  private endpoint = 'api/Employees';

  constructor(private api: ApiService, private http: HttpClient) {}

  getEmployees(): Observable<Employee[]> {
    return this.api.getAll<Employee>(this.endpoint);
  }

  getEmployeesPaged(
    page: number,
    pageSize: number,
    search?: string,
    linked?: string
  ): Observable<PagedResult<Employee>> {
    let params = new HttpParams()
      .set('page', page.toString())
      .set('pageSize', pageSize.toString());
    if (search?.trim()) params = params.set('search', search.trim());
    if (linked?.trim()) params = params.set('linked', linked.trim());

    return this.http.get<PagedResult<Employee>>(`${environment.apiUrl}/${this.endpoint}/paged`, { params });
  }

  getEmployeeById(id: string): Observable<Employee> {
    return this.api.get<Employee>(`${this.endpoint}/${id}`);
  }

  createEmployee(employee: CreateEmployee): Observable<Employee> {
    return this.api.post<Employee>(this.endpoint, employee);
  }

  updateEmployee(id: string, employee: UpdateEmployee): Observable<void> {
    return this.api.put(`${this.endpoint}/${id}`, employee);
  }

  deleteEmployee(id: string): Observable<void> {
    return this.api.delete(`${this.endpoint}/${id}`);
  }

  getMe(): Observable<Employee> {
    return this.api.get<Employee>(`${this.endpoint}/me`);
  }

  generateInvite(id: string): Observable<EmployeeInvite> {
    return this.api.post<EmployeeInvite>(`${this.endpoint}/${id}/invite`, {});
  }
}
