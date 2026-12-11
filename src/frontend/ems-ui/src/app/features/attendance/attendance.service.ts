import { Injectable } from '@angular/core';
import { HttpClient, HttpParams } from '@angular/common/http';
import { Observable } from 'rxjs';
import { ApiService } from '../../core/services/api.service';
import { PagedResult } from '../../core/models/paged-result.model';
import { environment } from '../../../environments/environment';

export interface Attendance {
  id: string;
  employeeId: string;
  date: string;
  checkInTime: string;
  checkOutTime: string | null;
  status: string; // Present, Absent, Late, HalfDay
  remarks: string | null;
  employeeName?: string;
}

export interface CreateAttendance {
  employeeId: string;
  date: string;
  checkInTime: string;
  status: string;
  remarks: string | null;
}

export interface UpdateAttendance {
  checkOutTime: string | null;
  status: string;
  remarks: string | null;
}

@Injectable({
  providedIn: 'root'
})
export class AttendanceService {
  private endpoint = 'api/Attendance';

  constructor(private api: ApiService, private http: HttpClient) {}

  getByEmployee(employeeId: string): Observable<Attendance[]> {
    return this.api.get<Attendance[]>(`${this.endpoint}/employee/${employeeId}`);
  }

  getPaged(
    page: number,
    pageSize: number,
    employeeId?: string,
    status?: string
  ): Observable<PagedResult<Attendance>> {
    let params = new HttpParams()
      .set('page', page.toString())
      .set('pageSize', pageSize.toString());
    if (employeeId) params = params.set('employeeId', employeeId);
    if (status?.trim()) params = params.set('status', status.trim());

    return this.http.get<PagedResult<Attendance>>(`${environment.apiUrl}/${this.endpoint}/paged`, { params });
  }

  getToday(employeeId: string): Observable<Attendance | null> {
    return this.api.get<Attendance | null>(`${this.endpoint}/today/${employeeId}`);
  }

  recordAttendance(attendance: CreateAttendance): Observable<Attendance> {
    return this.api.post<Attendance>(this.endpoint, attendance);
  }

  updateAttendance(id: string, attendance: UpdateAttendance): Observable<void> {
    return this.api.put(`${this.endpoint}/${id}`, attendance);
  }

  exportCsv(employeeId?: string): Observable<Blob> {
    let params = new HttpParams();
    if (employeeId) params = params.set('employeeId', employeeId);
    return this.http.get(`${environment.apiUrl}/${this.endpoint}/export`, {
      params,
      responseType: 'blob'
    });
  }

  exportTimesheetCsv(year: number, month: number, departmentId?: string): Observable<Blob> {
    let params = new HttpParams()
      .set('year', String(year))
      .set('month', String(month));
    if (departmentId) params = params.set('departmentId', departmentId);
    return this.http.get(`${environment.apiUrl}/${this.endpoint}/timesheet-export`, {
      params,
      responseType: 'blob'
    });
  }
}
