import { Component, OnInit, inject } from '@angular/core';
import { CommonModule } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { catchError, forkJoin, of } from 'rxjs';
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
  allCompanyRecords: LeaveRequest[] = [];
  employees: Employee[] = [];
  selfEmployee: Employee | null = null;
  balances: LeaveBalance[] = [];

  isAdmin = false;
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
    if (this.isAdmin) {
      this.loadAdminData();
    } else {
      this.loadSelfEmployee();
    }
  }

  get pendingQueueCount(): number {
    return this.allCompanyRecords.filter(r => r.status === 'Pending').length;
  }

  get filteredRecords(): LeaveRequest[] {
    let source = this.records;
    if (this.isAdmin && this.adminTab === 'queue') {
      source = this.allCompanyRecords.filter(r => r.status === 'Pending');
    } else if (this.isAdmin && this.adminTab === 'all') {
      source = this.selectedEmployeeId
        ? this.allCompanyRecords.filter(r => r.employeeId === this.selectedEmployeeId)
        : this.allCompanyRecords;
    }

    const query = this.searchTerm.trim().toLowerCase();
    return source.filter(rec => {
      const matchesStatus = !this.statusFilter || rec.status === this.statusFilter;
      const matchesQuery =
        !query ||
        rec.leaveType.toLowerCase().includes(query) ||
        rec.reason.toLowerCase().includes(query) ||
        (rec.employeeName?.toLowerCase().includes(query) ?? false);
      return matchesStatus && matchesQuery;
    });
  }

  get pagedRecords(): LeaveRequest[] {
    const start = (this.currentPage - 1) * this.pageSize;
    return this.filteredRecords.slice(start, start + this.pageSize);
  }

  loadAdminData(): void {
    this.isLoading = true;
    this.errorMessage = '';

    forkJoin({
      leaves: this.leaveService.getAll(),
      emps: this.employeeService.getEmployees(),
      self: this.employeeService.getMe().pipe(catchError(() => of(null)))
    }).subscribe({
      next: ({ leaves, emps, self }) => {
        this.allCompanyRecords = leaves;
        this.employees = emps;
        this.selfEmployee = self;
        if (this.adminTab === 'mine') {
          this.records = self ? leaves.filter(l => l.employeeId === self.id) : [];
          if (self) {
            this.loadBalances(self.id);
          } else {
            this.balances = [];
          }
        } else if (this.adminTab === 'all' && this.selectedEmployeeId) {
          this.loadBalances(this.selectedEmployeeId);
        } else {
          this.balances = [];
        }
        this.isLoading = false;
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
        this.loadLeaveRecords(emp.id);
        this.loadBalances(emp.id);
      },
      error: (err) => {
        console.error('Failed to load self profile', err);
        this.errorMessage = err?.error?.detail || 'Failed to fetch your profile information.';
        this.isLoading = false;
      }
    });
  }

  loadLeaveRecords(employeeId: string): void {
    this.isLoading = true;
    this.errorMessage = '';
    this.leaveService.getByEmployee(employeeId).subscribe({
      next: (data) => {
        this.records = data;
        this.isLoading = false;
      },
      error: (err) => {
        console.error('Failed to load leave history', err);
        this.errorMessage = err?.error?.detail || 'Failed to load leave records.';
        this.isLoading = false;
      }
    });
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
    if (tab === 'mine') {
      this.records = this.selfEmployee
        ? this.allCompanyRecords.filter(l => l.employeeId === this.selfEmployee!.id)
        : [];
      if (this.selfEmployee) {
        this.loadBalances(this.selfEmployee.id);
      } else {
        this.balances = [];
      }
    } else if (tab === 'all' && this.selectedEmployeeId) {
      this.loadBalances(this.selectedEmployeeId);
    } else {
      this.balances = [];
    }
  }

  onFilterChange(): void {
    this.currentPage = 1;
    if (this.isAdmin && this.adminTab === 'all') {
      if (this.selectedEmployeeId) {
        this.loadBalances(this.selectedEmployeeId);
      } else {
        this.balances = [];
      }
    }
  }

  exportCsv(): void {
    this.isExporting = true;
    const targetEmpId = this.isAdmin
      ? (this.adminTab === 'mine' ? this.selfEmployee?.id : (this.adminTab === 'all' ? this.selectedEmployeeId || undefined : undefined))
      : this.selfEmployee?.id;
    const status = this.isAdmin && this.adminTab === 'queue'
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
        this.loadAdminData();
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
        if (this.isAdmin) {
          this.loadAdminData();
        } else if (this.selfEmployee) {
          this.loadLeaveRecords(this.selfEmployee.id);
          this.loadBalances(this.selfEmployee.id);
        }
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
