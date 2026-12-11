import { Injectable } from '@angular/core';
import { HttpClient, HttpParams } from '@angular/common/http';
import { Observable } from 'rxjs';
import { ApiService } from '../../core/services/api.service';
import { PagedResult } from '../../core/models/paged-result.model';
import { environment } from '../../../environments/environment';

export interface LeaveRequest {
  id: string;
  employeeId: string;
  leaveType: string; // Sick, Casual, Earned, etc.
  startDate: string;
  endDate: string;
  totalDays: number;
  reason: string;
  status: string; // Pending, Approved, Rejected
  approvedByUserId: string | null;
  approvalDate: string | null;
  employeeName?: string;
}

export interface CreateLeaveRequest {
  employeeId: string;
  leaveType: string;
  startDate: string;
  endDate: string;
  totalDays: number;
  reason: string;
}

export interface UpdateLeaveStatus {
  status: string; // Approved, Rejected
}

export interface LeaveBalance {
  leaveType: string;
  year: number;
  annualAllowance: number | null;
  usedDays: number;
  pendingDays: number;
  remainingDays: number | null;
}

export interface TeamLeaveCalendarItem {
  id: string;
  employeeId: string;
  employeeName: string;
  departmentId: string | null;
  departmentName: string;
  leaveType: string;
  startDate: string;
  endDate: string;
  totalDays: number;
}

@Injectable({
  providedIn: 'root'
})
export class LeaveService {
  private endpoint = 'api/LeaveRequests';

  constructor(private api: ApiService, private http: HttpClient) {}

  getAll(): Observable<LeaveRequest[]> {
    return this.api.getAll<LeaveRequest>(this.endpoint);
  }

  getPaged(
    page: number,
    pageSize: number,
    employeeId?: string,
    status?: string,
    search?: string
  ): Observable<PagedResult<LeaveRequest>> {
    let params = new HttpParams()
      .set('page', page.toString())
      .set('pageSize', pageSize.toString());
    if (employeeId) params = params.set('employeeId', employeeId);
    if (status?.trim()) params = params.set('status', status.trim());
    if (search?.trim()) params = params.set('search', search.trim());

    return this.http.get<PagedResult<LeaveRequest>>(`${environment.apiUrl}/${this.endpoint}/paged`, { params });
  }

  getPendingCount(): Observable<{ count: number }> {
    return this.api.get<{ count: number }>(`${this.endpoint}/pending-count`);
  }

  getByEmployee(employeeId: string): Observable<LeaveRequest[]> {
    return this.api.get<LeaveRequest[]>(`${this.endpoint}/employee/${employeeId}`);
  }

  getBalances(employeeId: string, year?: number): Observable<LeaveBalance[]> {
    let params = new HttpParams();
    if (year) params = params.set('year', year.toString());
    return this.api.get<LeaveBalance[]>(`${this.endpoint}/balances/${employeeId}`, params);
  }

  getMyBalances(year?: number): Observable<LeaveBalance[]> {
    let params = new HttpParams();
    if (year) params = params.set('year', year.toString());
    return this.api.get<LeaveBalance[]>(`${this.endpoint}/balances/me`, params);
  }

  exportCsv(employeeId?: string, status?: string): Observable<Blob> {
    let params = new HttpParams();
    if (employeeId) params = params.set('employeeId', employeeId);
    if (status) params = params.set('status', status);
    return this.http.get(`${environment.apiUrl}/${this.endpoint}/export`, {
      params,
      responseType: 'blob'
    });
  }

  exportIcs(id: string): Observable<Blob> {
    return this.http.get(`${environment.apiUrl}/${this.endpoint}/${id}/ics`, {
      responseType: 'blob'
    });
  }

  getCalendar(year: number, month: number, departmentId?: string): Observable<TeamLeaveCalendarItem[]> {
    let params = new HttpParams()
      .set('year', year.toString())
      .set('month', month.toString());
    if (departmentId) params = params.set('departmentId', departmentId);

    return this.http.get<TeamLeaveCalendarItem[]>(`${environment.apiUrl}/${this.endpoint}/calendar`, { params });
  }

  applyLeave(leave: CreateLeaveRequest): Observable<LeaveRequest> {
    return this.api.post<LeaveRequest>(this.endpoint, leave);
  }

  updateLeaveStatus(id: string, payload: UpdateLeaveStatus): Observable<void> {
    return this.api.put(`${this.endpoint}/${id}/status`, payload);
  }

  deleteLeave(id: string): Observable<void> {
    return this.api.delete(`${this.endpoint}/${id}`);
  }
}
