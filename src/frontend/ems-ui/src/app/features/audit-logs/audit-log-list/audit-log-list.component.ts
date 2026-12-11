import { Component, OnInit, inject } from '@angular/core';
import { CommonModule } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { Subscription } from 'rxjs';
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
  totalItems = 0;
  searchTerm = '';
  tableFilter = '';
  actionFilter = '';
  currentPage = 1;
  readonly pageSize = 15;
  private loadSub?: Subscription;

  isLoading = false;
  errorMessage = '';
  inspectedLog: AuditLog | null = null;

  readonly tableOptions = [
    'Employee',
    'Department',
    'Designation',
    'Attendance',
    'LeaveRequest',
    'ApplicationUser',
    'Authentication',
    'Authorization'
  ];

  readonly actionOptions = [
    'Added',
    'Modified',
    'Deleted',
    'LoginSuccess',
    'LoginFailed',
    'AccountLocked',
    'AccessDenied',
    'PasswordChanged',
    'PasswordResetRequested',
    'PasswordResetCompleted',
    'InviteGenerated',
    'CsvExported',
    'TwoFactorEnabled',
    'TwoFactorDisabled',
    'TwoFactorRecoveryCodesRegenerated',
    'UserRoleChanged',
    'Logout'
  ];

  ngOnInit(): void {
    this.loadLogs();
  }

  loadLogs(): void {
    this.loadSub?.unsubscribe();
    this.isLoading = true;
    this.errorMessage = '';
    this.loadSub = this.auditLogService
      .getLogsPaged(this.currentPage, this.pageSize, this.tableFilter, this.actionFilter, this.searchTerm)
      .subscribe({
        next: (res) => {
          this.logs = res.items;
          this.totalItems = res.totalCount;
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
    this.loadLogs();
  }

  onPageChange(page: number): void {
    this.currentPage = page;
    this.loadLogs();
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
