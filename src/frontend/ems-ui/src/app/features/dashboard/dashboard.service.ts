import { Injectable } from '@angular/core';
import { Observable } from 'rxjs';
import { ApiService } from '../../core/services/api.service';

export interface DashboardSummary {
  employeeCount: number | null;
  departmentCount: number;
  pendingLeavesCount: number;
  hasLinkedProfile: boolean;
  todayAttendanceStatus: string | null;
}

@Injectable({
  providedIn: 'root'
})
export class DashboardService {
  constructor(private api: ApiService) {}

  getSummary(): Observable<DashboardSummary> {
    return this.api.get<DashboardSummary>('api/Dashboard/summary');
  }
}
