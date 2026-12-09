import { Injectable } from '@angular/core';
import { HttpParams } from '@angular/common/http';
import { Observable } from 'rxjs';
import { ApiService } from '../../core/services/api.service';

export interface AuditLog {
  id: string;
  userId: string | null;
  userName: string;
  action: string;
  tableName: string;
  recordId: string | null;
  oldValue: string | null;
  newValue: string | null;
  timestamp: string;
  ipAddress: string | null;
}

@Injectable({
  providedIn: 'root'
})
export class AuditLogService {
  constructor(private api: ApiService) {}

  getLogs(tableName = '', action = '', limit = 250): Observable<AuditLog[]> {
    let params = new HttpParams().set('limit', limit.toString());
    if (tableName) params = params.set('tableName', tableName);
    if (action) params = params.set('action', action);

    return this.api.get<AuditLog[]>('api/AuditLogs', params);
  }
}
