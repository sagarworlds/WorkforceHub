import { Component, OnInit, inject } from '@angular/core';
import { CommonModule } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { catchError, forkJoin, of, Subscription } from 'rxjs';
import { LeaveService, LeaveRequest, LeaveBalance, UpdateLeaveStatus } from '../leave.service';
import { EmployeeService, Employee } from '../../employees/employee.service';
import { AuthService } from '../../../core/services/auth.service';
import { ToastService } from '../../../core/services/toast.service';
import { triggerBlobDownload } from '../../../core/utils/download.util';
import { ConfirmDialogComponent } from '../../../shared/components/confirm-dialog/confirm-dialog.component';
import { PaginationComponent } from '../../../shared/components/pagination/pagination.component';

@Component({
  selector: 'app-leave-list',
  standalone: true,
  imports: [CommonModule, FormsModule, RouterLink, ConfirmDialogComponent, PaginationComponent],
  templateUrl: './leave-list.component.html',
  styleUrls: ['./leave-list.component.scss']
})
export class LeaveListComponent implements OnInit {
  private leaveService = inject(LeaveService);
  private employeeService = inject(EmployeeService);
  private authService = inject(AuthService);
  private toastService = inject(ToastService);

  records: LeaveRequest[] = [];
  totalItems = 0;
  pendingQueueCount = 0;
  employees: Employee[] = [];
  selfEmployee: Employee | null = null;
  balances: LeaveBalance[] = [];
  private loadSub?: Subscription;

  isAdmin = false;
  canReviewTeam = false;
  adminTab: 'queue' | 'all' | 'mine' = 'queue';
  selectedEmployeeId = '';
  statusFilter = '';
  searchTerm = '';
  currentPage = 1;
  readonly pageSize = 10;

  isLoading = false;
  isActionLoading = false;
  isExporting = false;
  errorMessage = '';

  pendingCancelLeave: LeaveRequest | null = null;

  ngOnInit(): void {
    this.isAdmin = this.authService.isAdmin();
    this.canReviewTeam = typeof this.authService.canReviewTeam === 'function'
      ? this.authService.canReviewTeam()
      : this.isAdmin;
    if (this.canReviewTeam) {
      this.loadAdminData();
    } else {
      this.loadSelfEmployee();
    }
  }

  loadAdminData(): void {
    this.isLoading = true;
    this.errorMessage = '';

    forkJoin({
      emps: this.employeeService.getEmployees(),
      self: this.employeeService.getMe().pipe(catchError(() => of(null))),
      pending: this.leaveService.getPendingCount().pipe(catchError(() => of({ count: 0 })))
    }).subscribe({
      next: ({ emps, self, pending }) => {
        this.employees = emps;
        this.selfEmployee = self;
        this.pendingQueueCount = pending.count;
        this.syncBalancesForCurrentView();
        this.loadLeavesPage();
      },
      error: (err) => {
        console.error('Failed to load leave directory', err);
        this.errorMessage = err?.error?.detail || 'Failed to load leave requests.';
        this.isLoading = false;
      }
    });
  }

  loadSelfEmployee(): void {
    this.isLoading = true;
    this.errorMessage = '';
    this.employeeService.getMe().subscribe({
      next: (emp) => {
        this.selfEmployee = emp;
        this.loadBalances(emp.id);
        this.loadLeavesPage();
      },
      error: (err) => {
        console.error('Failed to load self profile', err);
        this.errorMessage = err?.error?.detail || 'Failed to fetch your profile information.';
        this.isLoading = false;
      }
    });
  }

  loadLeavesPage(): void {
    if (this.canReviewTeam && this.adminTab === 'mine' && !this.selfEmployee) {
      this.records = [];
      this.totalItems = 0;
      this.isLoading = false;
      return;
    }

    if (!this.canReviewTeam && !this.selfEmployee) {
      this.records = [];
      this.totalItems = 0;
      this.isLoading = false;
      return;
    }

    this.loadSub?.unsubscribe();
    this.isLoading = true;
    this.errorMessage = '';

    const targetEmployeeId = this.canReviewTeam
      ? (this.adminTab === 'mine'
          ? this.selfEmployee?.id
          : (this.adminTab === 'all' ? this.selectedEmployeeId || undefined : undefined))
      : this.selfEmployee?.id;

    const effectiveStatus = this.canReviewTeam && this.adminTab === 'queue'
      ? 'Pending'
      : (this.statusFilter || undefined);

    this.loadSub = this.leaveService
      .getPaged(this.currentPage, this.pageSize, targetEmployeeId, effectiveStatus, this.searchTerm)
      .subscribe({
        next: (res) => {
          this.records = res.items;
          this.totalItems = res.totalCount;
          if (this.canReviewTeam && this.adminTab === 'queue' && !this.searchTerm.trim()) {
            this.pendingQueueCount = res.totalCount;
          }
          this.isLoading = false;
        },
        error: (err) => {
          console.error('Failed to load leave records', err);
          this.errorMessage = err?.error?.detail || 'Failed to load leave records.';
          this.isLoading = false;
        }
      });
  }

  private refreshPendingCount(): void {
    if (!this.canReviewTeam) return;
    this.leaveService.getPendingCount().pipe(catchError(() => of({ count: this.pendingQueueCount }))).subscribe({
      next: (res) => {
        this.pendingQueueCount = res.count;
      }
    });
  }

  private syncBalancesForCurrentView(): void {
    if (this.canReviewTeam && this.adminTab === 'mine') {
      if (this.selfEmployee) {
        this.loadBalances(this.selfEmployee.id);
      } else {
        this.balances = [];
      }
    } else if (this.canReviewTeam && this.adminTab === 'all' && this.selectedEmployeeId) {
      this.loadBalances(this.selectedEmployeeId);
    } else if (!this.canReviewTeam && this.selfEmployee) {
      this.loadBalances(this.selfEmployee.id);
    } else {
      this.balances = [];
    }
  }

  loadBalances(employeeId: string): void {
    if (typeof this.leaveService.getBalances !== 'function') {
      this.balances = [];
      return;
    }
    this.leaveService.getBalances(employeeId).pipe(catchError(() => of([]))).subscribe({
      next: (data) => {
        this.balances = data;
      }
    });
  }

  switchAdminTab(tab: 'queue' | 'all' | 'mine'): void {
    this.adminTab = tab;
    this.currentPage = 1;
    this.statusFilter = '';
    this.syncBalancesForCurrentView();
    this.loadLeavesPage();
  }

  onFilterChange(): void {
    this.currentPage = 1;
    if (this.canReviewTeam && this.adminTab === 'all') {
      this.syncBalancesForCurrentView();
    }
    this.loadLeavesPage();
  }

  onPageChange(page: number): void {
    this.currentPage = page;
    this.loadLeavesPage();
  }

  exportCsv(): void {
    this.isExporting = true;
    const targetEmpId = this.canReviewTeam
      ? (this.adminTab === 'mine' ? this.selfEmployee?.id : (this.adminTab === 'all' ? this.selectedEmployeeId || undefined : undefined))
      : this.selfEmployee?.id;
    const status = this.canReviewTeam && this.adminTab === 'queue'
      ? 'Pending'
      : (this.statusFilter || undefined);

    this.leaveService.exportCsv(targetEmpId, status).subscribe({
      next: (blob) => {
        this.isExporting = false;
        triggerBlobDownload(blob, `leave-requests-${new Date().toISOString().slice(0, 10)}.csv`);
        this.toastService.showSuccess('Leave report exported.');
      },
      error: (err) => {
        this.isExporting = false;
        this.toastService.showError(err?.error?.detail || 'Failed to export leave report.');
      }
    });
  }

  downloadIcs(rec: LeaveRequest): void {
    this.leaveService.exportIcs(rec.id).subscribe({
      next: (blob) => {
        triggerBlobDownload(blob, `leave-${rec.startDate.slice(0, 10)}.ics`);
        this.toastService.showSuccess('Calendar event (.ics) downloaded.');
      },
      error: (err) => {
        this.toastService.showError(err?.error?.detail || 'Failed to download calendar event.');
      }
    });
  }

  canReviewRow(rec: LeaveRequest): boolean {
    if (!this.canReviewTeam || this.adminTab === 'mine') return false;
    return this.isAdmin || rec.employeeId !== this.selfEmployee?.id;
  }

  approveLeave(id: string): void {
    this.updateStatus(id, 'Approved');
  }

  rejectLeave(id: string): void {
    this.updateStatus(id, 'Rejected');
  }

  private updateStatus(id: string, status: 'Approved' | 'Rejected'): void {
    this.isActionLoading = true;
    const payload: UpdateLeaveStatus = { status };

    this.leaveService.updateLeaveStatus(id, payload).subscribe({
      next: () => {
        this.isActionLoading = false;
        this.toastService.showSuccess(`Leave request ${status.toLowerCase()}.`);
        this.refreshPendingCount();
        this.loadLeavesPage();
      },
      error: (err) => {
        this.isActionLoading = false;
        this.toastService.showError(err?.error?.detail || 'Failed to update leave status.');
      }
    });
  }

  requestCancelLeave(rec: LeaveRequest): void {
    this.pendingCancelLeave = rec;
  }

  dismissCancelDialog(): void {
    this.pendingCancelLeave = null;
  }

  confirmCancelLeave(): void {
    if (!this.pendingCancelLeave) return;
    const targetId = this.pendingCancelLeave.id;
    this.isActionLoading = true;

    this.leaveService.deleteLeave(targetId).subscribe({
      next: () => {
        this.isActionLoading = false;
        this.pendingCancelLeave = null;
        this.toastService.showSuccess('Leave request cancelled.');
        this.refreshPendingCount();
        this.syncBalancesForCurrentView();
        this.loadLeavesPage();
      },
      error: (err) => {
        this.isActionLoading = false;
        this.pendingCancelLeave = null;
        this.toastService.showError(err?.error?.detail || 'Failed to cancel leave request.');
      }
    });
  }

  canCancel(rec: LeaveRequest): boolean {
    if (rec.status !== 'Pending') return false;
    if (!this.isAdmin) return true;
    return !!this.selfEmployee && rec.employeeId === this.selfEmployee.id;
  }

  formatDate(dateStr: string): string {
    return new Date(dateStr).toLocaleDateString([], { year: 'numeric', month: 'short', day: 'numeric' });
  }

  getStatusClass(status: string): string {
    switch (status) {
      case 'Approved': return 'badge-success';
      case 'Rejected': return 'badge-danger';
      case 'Pending': return 'badge-warning';
      default: return 'badge-info';
    }
  }
}
