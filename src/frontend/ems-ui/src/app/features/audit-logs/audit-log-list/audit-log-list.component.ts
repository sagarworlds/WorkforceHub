import { Component, OnInit, inject } from '@angular/core';
import { CommonModule } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { AuditLogService, AuditLog } from '../audit-log.service';
import { PaginationComponent } from '../../../shared/components/pagination/pagination.component';

@Component({
  selector: 'app-audit-log-list',
  standalone: true,
  imports: [CommonModule, FormsModule, PaginationComponent],
  templateUrl: './audit-log-list.component.html'
})
export class AuditLogListComponent implements OnInit {
  private auditLogService = inject(AuditLogService);

  logs: AuditLog[] = [];
  searchTerm = '';
  tableFilter = '';
  actionFilter = '';
  currentPage = 1;
  readonly pageSize = 15;

  isLoading = false;
  errorMessage = '';
  inspectedLog: AuditLog | null = null;

  readonly tableOptions = [
    'Employee',
    'Department',
    'Designation',
    'Attendance',
    'LeaveRequest',
    'ApplicationUser'
  ];

  ngOnInit(): void {
    this.loadLogs();
  }

  get filteredLogs(): AuditLog[] {
    const query = this.searchTerm.trim().toLowerCase();
    return this.logs.filter(log => {
      const matchesTable = !this.tableFilter || log.tableName === this.tableFilter;
      const matchesAction = !this.actionFilter || log.action === this.actionFilter;
      const matchesQuery =
        !query ||
        log.userName.toLowerCase().includes(query) ||
        log.tableName.toLowerCase().includes(query) ||
        (log.recordId?.toLowerCase().includes(query) ?? false) ||
        (log.newValue?.toLowerCase().includes(query) ?? false) ||
        (log.oldValue?.toLowerCase().includes(query) ?? false) ||
        (log.ipAddress?.toLowerCase().includes(query) ?? false);
      return matchesTable && matchesAction && matchesQuery;
    });
  }

  get pagedLogs(): AuditLog[] {
    const start = (this.currentPage - 1) * this.pageSize;
    return this.filteredLogs.slice(start, start + this.pageSize);
  }

  loadLogs(): void {
    this.isLoading = true;
    this.errorMessage = '';
    this.auditLogService.getLogs().subscribe({
      next: (data) => {
        this.logs = data;
        this.isLoading = false;
      },
      error: (err) => {
        console.error('Failed to load audit logs', err);
        this.errorMessage = err?.error?.detail || 'Failed to load audit trail.';
        this.isLoading = false;
      }
    });
  }

  onFilterChange(): void {
    this.currentPage = 1;
  }

  inspect(log: AuditLog): void {
    this.inspectedLog = log;
  }

  closeInspect(): void {
    this.inspectedLog = null;
  }

  formatJson(raw: string | null): string {
    if (!raw) return '—';
    try {
      return JSON.stringify(JSON.parse(raw), null, 2);
    } catch {
      return raw;
    }
  }

  formatTimestamp(ts: string): string {
    return new Date(ts).toLocaleString([], {
      year: 'numeric',
      month: 'short',
      day: 'numeric',
      hour: '2-digit',
      minute: '2-digit',
      second: '2-digit'
    });
  }

  getActionClass(action: string): string {
    switch (action) {
      case 'Added': return 'badge-success';
      case 'Modified': return 'badge-info';
      case 'Deleted': return 'badge-danger';
      default: return 'badge-warning';
    }
  }
}
