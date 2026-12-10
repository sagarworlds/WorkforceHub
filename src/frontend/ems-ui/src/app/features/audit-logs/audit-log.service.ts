import { Injectable } from '@angular/core';
import { HttpClient, HttpParams } from '@angular/common/http';
import { Observable } from 'rxjs';
import { ApiService } from '../../core/services/api.service';
import { PagedResult } from '../../core/models/paged-result.model';
import { environment } from '../../../environments/environment';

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
  constructor(private api: ApiService, private http: HttpClient) {}

  getLogs(tableName = '', action = '', limit = 250): Observable<AuditLog[]> {
    let params = new HttpParams().set('limit', limit.toString());
    if (tableName) params = params.set('tableName', tableName);
    if (action) params = params.set('action', action);

    return this.api.get<AuditLog[]>('api/AuditLogs', params);
  }

  getLogsPaged(
    page: number,
    pageSize: number,
    tableName?: string,
    action?: string,
    search?: string
  ): Observable<PagedResult<AuditLog>> {
    let params = new HttpParams()
      .set('page', page.toString())
      .set('pageSize', pageSize.toString());
    if (tableName?.trim()) params = params.set('tableName', tableName.trim());
    if (action?.trim()) params = params.set('action', action.trim());
    if (search?.trim()) params = params.set('search', search.trim());

    return this.http.get<PagedResult<AuditLog>>(`${environment.apiUrl}/api/AuditLogs/paged`, { params });
  }
}
