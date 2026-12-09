import { Injectable } from '@angular/core';
import { HttpClient, HttpParams } from '@angular/common/http';
import { Observable } from 'rxjs';
import { ApiService } from '../../core/services/api.service';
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
}
